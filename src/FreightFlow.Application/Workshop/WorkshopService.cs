using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Common;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using Microsoft.Extensions.Logging;

namespace FreightFlow.Application.Workshop;

public sealed record CreateWorkOrderCommand(
    int TrailerId,
    WorkOrderType Type,
    WorkOrderPriority Priority,
    string Title,
    string? Description);

public sealed record RegisterMechanicCommand(string FullName, string EmployeeNumber, string? Specialty);

public sealed record MechanicWorkload(Mechanic Mechanic, int OpenWorkOrders);

public interface IWorkshopService
{
    Task<WorkOrder> CreateWorkOrderAsync(CreateWorkOrderCommand command, CancellationToken ct = default);
    Task<WorkOrder> GetAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<WorkOrder>> SearchAsync(WorkOrderSearchCriteria criteria, CancellationToken ct = default);
    Task<IReadOnlyList<WorkOrder>> ListForTrailerAsync(int trailerId, CancellationToken ct = default);

    Task AssignAsync(int workOrderId, int mechanicId, CancellationToken ct = default);
    Task StartAsync(int workOrderId, CancellationToken ct = default);
    Task CompleteAsync(int workOrderId, string resolutionNotes, decimal laborHours, CancellationToken ct = default);
    Task CancelAsync(int workOrderId, string reason, CancellationToken ct = default);

    /// <summary>Opens a preventive-maintenance work order for every trailer that is due and doesn't already have one.</summary>
    Task<int> GenerateDuePreventiveMaintenanceAsync(CancellationToken ct = default);

    Task<Mechanic> RegisterMechanicAsync(RegisterMechanicCommand command, CancellationToken ct = default);
    Task<IReadOnlyList<MechanicWorkload>> ListMechanicsAsync(CancellationToken ct = default);
}

public sealed class WorkshopService(
    IWorkOrderRepository workOrders,
    ITrailerRepository trailers,
    IMechanicRepository mechanics,
    WorkOrderIssuer issuer,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    ICurrentUser currentUser,
    ILogger<WorkshopService> logger) : IWorkshopService
{
    public async Task<WorkOrder> CreateWorkOrderAsync(CreateWorkOrderCommand command, CancellationToken ct = default)
    {
        var trailer = await trailers.GetByIdAsync(command.TrailerId, ct)
            ?? throw new NotFoundException(nameof(Trailer), command.TrailerId);

        var workOrder = await issuer.IssueAsync(trailer, command.Type, command.Priority, command.Title, command.Description, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation("Work order {Number} ({Priority}) opened for trailer {TrailerNumber}",
            workOrder.Number, workOrder.Priority, trailer.TrailerNumber);
        return workOrder;
    }

    public async Task<WorkOrder> GetAsync(int id, CancellationToken ct = default) =>
        await workOrders.GetByIdAsync(id, ct) ?? throw new NotFoundException(nameof(WorkOrder), id);

    public Task<IReadOnlyList<WorkOrder>> SearchAsync(WorkOrderSearchCriteria criteria, CancellationToken ct = default) =>
        workOrders.SearchAsync(criteria, ct);

    public Task<IReadOnlyList<WorkOrder>> ListForTrailerAsync(int trailerId, CancellationToken ct = default) =>
        workOrders.ListForTrailerAsync(trailerId, ct);

    public async Task AssignAsync(int workOrderId, int mechanicId, CancellationToken ct = default)
    {
        var workOrder = await GetAsync(workOrderId, ct);
        var mechanic = await mechanics.GetByIdAsync(mechanicId, ct)
            ?? throw new NotFoundException(nameof(Mechanic), mechanicId);

        workOrder.AssignTo(mechanic, time.GetUtcNow(), currentUser.Name);
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation("Work order {Number} assigned to {Mechanic}", workOrder.Number, mechanic.FullName);
    }

    public async Task StartAsync(int workOrderId, CancellationToken ct = default)
    {
        var workOrder = await GetAsync(workOrderId, ct);
        workOrder.Start(time.GetUtcNow(), currentUser.Name);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task CompleteAsync(int workOrderId, string resolutionNotes, decimal laborHours, CancellationToken ct = default)
    {
        var workOrder = await GetAsync(workOrderId, ct);
        var now = time.GetUtcNow();

        workOrder.Complete(now, currentUser.Name, resolutionNotes, laborHours);

        if (workOrder.Type == WorkOrderType.PreventiveMaintenance)
        {
            workOrder.Trailer.RecordPreventiveMaintenance(now);
        }

        await ReturnTrailerToServiceIfClearAsync(workOrder, ct);
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation("Work order {Number} completed; trailer {TrailerNumber} is {ServiceStatus}",
            workOrder.Number, workOrder.Trailer.TrailerNumber, workOrder.Trailer.ServiceStatus);
    }

    public async Task CancelAsync(int workOrderId, string reason, CancellationToken ct = default)
    {
        var workOrder = await GetAsync(workOrderId, ct);
        workOrder.Cancel(time.GetUtcNow(), currentUser.Name, reason);

        await ReturnTrailerToServiceIfClearAsync(workOrder, ct);
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation("Work order {Number} cancelled: {Reason}", workOrder.Number, reason);
    }

    public async Task<int> GenerateDuePreventiveMaintenanceAsync(CancellationToken ct = default)
    {
        var now = time.GetUtcNow();
        var allTrailers = await trailers.SearchAsync(new TrailerSearchCriteria(), ct);
        var created = 0;

        foreach (var trailer in allTrailers.Where(t => t.IsPreventiveMaintenanceDue(now)))
        {
            // Rule: never open a duplicate PM work order.
            if (await workOrders.HasOpenWorkOrderOfTypeAsync(trailer.Id, WorkOrderType.PreventiveMaintenance, ct))
            {
                continue;
            }

            await issuer.IssueAsync(trailer, WorkOrderType.PreventiveMaintenance, WorkOrderPriority.Medium,
                $"{MaintenancePolicy.PreventiveMaintenanceInterval.TotalDays:0}-day preventive maintenance",
                "Scheduled service: brakes, tires, lights, suspension, landing gear, lubrication.", ct: ct);
            created++;
        }

        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Generated {Count} preventive maintenance work orders", created);
        return created;
    }

    public async Task<Mechanic> RegisterMechanicAsync(RegisterMechanicCommand command, CancellationToken ct = default)
    {
        if (await mechanics.EmployeeNumberExistsAsync(command.EmployeeNumber.Trim().ToUpperInvariant(), ct))
        {
            throw new DomainException($"Employee number {command.EmployeeNumber.ToUpperInvariant()} is already in use.");
        }

        var mechanic = new Mechanic(command.FullName, command.EmployeeNumber, command.Specialty);
        mechanics.Add(mechanic);
        await unitOfWork.SaveChangesAsync(ct);
        return mechanic;
    }

    public async Task<IReadOnlyList<MechanicWorkload>> ListMechanicsAsync(CancellationToken ct = default)
    {
        var all = await mechanics.ListAsync(activeOnly: false, ct);
        var workload = await workOrders.CountOpenByMechanicAsync(ct);
        return all.Select(m => new MechanicWorkload(m, workload.GetValueOrDefault(m.Id))).ToList();
    }

    /// <summary>
    /// Rule: when the last open High/Critical work order on a trailer is closed, the trailer is available again.
    /// The work order being closed is excluded by id, because the database still sees it as open until we save.
    /// </summary>
    private async Task ReturnTrailerToServiceIfClearAsync(WorkOrder workOrder, CancellationToken ct)
    {
        var trailer = workOrder.Trailer;
        if (!workOrder.TakesTrailerOutOfService || trailer.ServiceStatus == ServiceStatus.InService)
        {
            return;
        }

        var stillBlocking = await workOrders.CountOpenOutOfServiceWorkOrdersAsync(trailer.Id, workOrder.Id, ct);
        if (stillBlocking == 0)
        {
            trailer.ReturnToService();
            logger.LogInformation("Trailer {TrailerNumber} returned to service", trailer.TrailerNumber);
        }
    }
}
