using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Common;
using FreightFlow.Application.Workshop;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using Microsoft.Extensions.Logging;

namespace FreightFlow.Application.Inspections;

public sealed record InspectionItemInput(TrailerComponent Component, bool Passed, string? Notes);

public sealed record RecordInspectionCommand(
    int TrailerId,
    InspectionType Type,
    IReadOnlyList<InspectionItemInput> Items,
    string? Notes);

public sealed record InspectionOutcome(
    Inspection Inspection,
    IReadOnlyList<WorkOrder> WorkOrdersCreated,
    bool TrailerTakenOutOfService);

public interface IInspectionService
{
    Task<InspectionOutcome> RecordAsync(RecordInspectionCommand command, CancellationToken ct = default);
}

/// <summary>
/// This is where the two modules meet:
/// a failed yard inspection automatically opens workshop work orders, which may take the trailer out of service.
/// </summary>
public sealed class InspectionService(
    ITrailerRepository trailers,
    WorkOrderIssuer issuer,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    ICurrentUser currentUser,
    ILogger<InspectionService> logger) : IInspectionService
{
    public async Task<InspectionOutcome> RecordAsync(RecordInspectionCommand command, CancellationToken ct = default)
    {
        var trailer = await trailers.GetByIdAsync(command.TrailerId, ct)
            ?? throw new NotFoundException(nameof(Trailer), command.TrailerId);

        var wasInService = trailer.ServiceStatus == ServiceStatus.InService;

        var items = command.Items.Select(i => new InspectionItem(i.Component, i.Passed, i.Notes));
        var inspection = trailer.RecordInspection(command.Type, time.GetUtcNow(), currentUser.Name, items, command.Notes);

        var created = new List<WorkOrder>();
        foreach (var defect in inspection.FailedItems)
        {
            var workOrder = await issuer.IssueAsync(
                trailer,
                MaintenancePolicy.WorkTypeForDefect(defect.Component),
                MaintenancePolicy.PriorityForDefect(defect.Component),
                $"{defect.Component} defect found during {command.Type} inspection",
                defect.Notes,
                inspection,
                ct);
            created.Add(workOrder);
        }

        // One SaveChanges = one transaction: inspection + work orders + trailer status, all or nothing.
        await unitOfWork.SaveChangesAsync(ct);

        var takenOutOfService = wasInService && trailer.ServiceStatus == ServiceStatus.OutOfService;
        if (created.Count > 0)
        {
            logger.LogWarning("Inspection of {TrailerNumber} failed {Count} item(s); opened {WorkOrders}. Out of service: {OutOfService}",
                trailer.TrailerNumber, created.Count, string.Join(", ", created.Select(w => w.Number)), takenOutOfService);
        }
        else
        {
            logger.LogInformation("Inspection of {TrailerNumber} passed", trailer.TrailerNumber);
        }

        return new InspectionOutcome(inspection, created, takenOutOfService);
    }
}
