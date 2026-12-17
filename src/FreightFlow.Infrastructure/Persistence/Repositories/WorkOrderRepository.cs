using FreightFlow.Application.Abstractions;
using FreightFlow.Domain.Workshop;
using Microsoft.EntityFrameworkCore;

namespace FreightFlow.Infrastructure.Persistence.Repositories;

internal sealed class WorkOrderRepository(FreightFlowDbContext db) : IWorkOrderRepository
{
    public Task<WorkOrder?> GetByIdAsync(int id, CancellationToken ct = default) =>
        db.WorkOrders
            .Include(w => w.Trailer)
            .Include(w => w.AssignedMechanic)
            .Include(w => w.SourceInspection)
            .Include(w => w.History)
            .AsSplitQuery()
            .SingleOrDefaultAsync(w => w.Id == id, ct);

    public async Task<IReadOnlyList<WorkOrder>> SearchAsync(WorkOrderSearchCriteria criteria, CancellationToken ct = default)
    {
        IQueryable<WorkOrder> query = db.WorkOrders
            .Include(w => w.Trailer)
            .Include(w => w.AssignedMechanic);

        if (criteria.OpenOnly)
        {
            query = query.Where(w => w.Status != WorkOrderStatus.Completed && w.Status != WorkOrderStatus.Cancelled);
        }

        if (criteria.Status is { } status)
        {
            query = query.Where(w => w.Status == status);
        }

        if (criteria.Priority is { } priority)
        {
            query = query.Where(w => w.Priority == priority);
        }

        if (criteria.MechanicId is { } mechanicId)
        {
            query = query.Where(w => w.AssignedMechanicId == mechanicId);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Text))
        {
            var pattern = $"%{criteria.Text.Trim()}%";
            query = query.Where(w =>
                EF.Functions.ILike(w.Number, pattern) ||
                EF.Functions.ILike(w.Title, pattern) ||
                EF.Functions.ILike(w.Trailer.TrailerNumber, pattern));
        }

        // Open work first, then most urgent, then oldest. Priority is an int column, so this sorts correctly.
        return await query
            .OrderBy(w => w.Status == WorkOrderStatus.Completed || w.Status == WorkOrderStatus.Cancelled)
            .ThenByDescending(w => w.Priority)
            .ThenBy(w => w.CreatedAt)
            .Take(200)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WorkOrder>> ListForTrailerAsync(int trailerId, CancellationToken ct = default) =>
        await db.WorkOrders
            .Include(w => w.AssignedMechanic)
            .Where(w => w.TrailerId == trailerId)
            .OrderByDescending(w => w.CreatedAt)
            .ToListAsync(ct);

    public Task<int> CountOpenOutOfServiceWorkOrdersAsync(int trailerId, int? excludingWorkOrderId = null, CancellationToken ct = default) =>
        db.WorkOrders.CountAsync(w =>
            w.TrailerId == trailerId &&
            (excludingWorkOrderId == null || w.Id != excludingWorkOrderId) &&
            w.Status != WorkOrderStatus.Completed &&
            w.Status != WorkOrderStatus.Cancelled &&
            w.Priority >= MaintenancePolicy.OutOfServiceThreshold, ct);

    public Task<bool> HasOpenWorkOrderOfTypeAsync(int trailerId, WorkOrderType type, CancellationToken ct = default) =>
        db.WorkOrders.AnyAsync(w =>
            w.TrailerId == trailerId &&
            w.Type == type &&
            w.Status != WorkOrderStatus.Completed &&
            w.Status != WorkOrderStatus.Cancelled, ct);

    public async Task<IReadOnlyDictionary<int, int>> CountOpenByMechanicAsync(CancellationToken ct = default) =>
        // SELECT assigned_mechanic_id, COUNT(*) ... GROUP BY assigned_mechanic_id
        await db.WorkOrders
            .Where(w => w.AssignedMechanicId != null &&
                        w.Status != WorkOrderStatus.Completed &&
                        w.Status != WorkOrderStatus.Cancelled)
            .GroupBy(w => w.AssignedMechanicId!.Value)
            .Select(g => new { MechanicId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.MechanicId, x => x.Count, ct);

    public async Task<string> NextNumberAsync(CancellationToken ct = default)
    {
        // Raw SQL for something LINQ can't express. EF requires the scalar column to be named "Value".
        var next = await db.Database
            .SqlQuery<long>($"SELECT nextval('work_order_number_seq') AS \"Value\"")
            .SingleAsync(ct);
        return $"WO-{next}";
    }

    public void Add(WorkOrder workOrder) => db.WorkOrders.Add(workOrder);
}
