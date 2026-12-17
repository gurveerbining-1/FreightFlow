using FreightFlow.Application.Abstractions;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using Microsoft.EntityFrameworkCore;

namespace FreightFlow.Infrastructure.Persistence;

/// <summary>
/// Reporting queries. Every CountAsync becomes a SELECT COUNT(*) in PostgreSQL — no entities are loaded.
/// AsNoTracking() on the list queries: read-only data doesn't need change tracking (faster, less memory).
/// </summary>
internal sealed class DashboardQueries(FreightFlowDbContext db) : IDashboardQueries
{
    public async Task<DashboardSummary> GetSummaryAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var totalTrailers = await db.Trailers.CountAsync(ct);
        var inYard = await db.YardVisits.CountAsync(v => v.DepartedAt == null, ct);
        var available = await db.Trailers.CountAsync(t =>
            t.ServiceStatus == ServiceStatus.InService && t.Visits.Any(v => v.DepartedAt == null), ct);
        var outOfService = await db.Trailers.CountAsync(t => t.ServiceStatus == ServiceStatus.OutOfService, ct);

        var locations = await db.YardLocations.CountAsync(l => l.IsActive, ct);
        var occupied = await db.YardVisits.CountAsync(v => v.DepartedAt == null && v.YardLocationId != null, ct);

        var open = db.WorkOrders.Where(w => w.Status != WorkOrderStatus.Completed && w.Status != WorkOrderStatus.Cancelled);
        var openCount = await open.CountAsync(ct);
        var unassigned = await open.CountAsync(w => w.AssignedMechanicId == null, ct);
        var critical = await open.CountAsync(w => w.Priority == WorkOrderPriority.Critical, ct);

        var pmCutoff = now - MaintenancePolicy.PreventiveMaintenanceInterval;
        var pmDue = await db.Trailers.CountAsync(t =>
            t.LastPreventiveMaintenanceAt == null || t.LastPreventiveMaintenanceAt <= pmCutoff, ct);

        var weekAgo = now.AddDays(-7);
        var completedLastWeek = await db.WorkOrders.CountAsync(w =>
            w.Status == WorkOrderStatus.Completed && w.ClosedAt >= weekAgo, ct);

        // Average turnaround (created -> completed) over 30 days. Pulled into memory: it's a handful of rows.
        var monthAgo = now.AddDays(-30);
        var turnarounds = await db.WorkOrders.AsNoTracking()
            .Where(w => w.Status == WorkOrderStatus.Completed && w.ClosedAt >= monthAgo)
            .Select(w => new { w.CreatedAt, w.ClosedAt })
            .ToListAsync(ct);
        double? averageHours = turnarounds.Count == 0
            ? null
            : turnarounds.Average(x => (x.ClosedAt!.Value - x.CreatedAt).TotalHours);

        var arrivals = await db.YardVisits.AsNoTracking()
            .OrderByDescending(v => v.ArrivedAt)
            .Take(8)
            .Select(v => new YardMovement(v.TrailerId, v.Trailer.TrailerNumber, true, v.ArrivedAt,
                v.YardLocation != null ? v.YardLocation.Code : null))
            .ToListAsync(ct);

        var departures = await db.YardVisits.AsNoTracking()
            .Where(v => v.DepartedAt != null)
            .OrderByDescending(v => v.DepartedAt)
            .Take(8)
            .Select(v => new YardMovement(v.TrailerId, v.Trailer.TrailerNumber, false, v.DepartedAt!.Value,
                v.YardLocation != null ? v.YardLocation.Code : null))
            .ToListAsync(ct);

        var recentMovements = arrivals.Concat(departures).OrderByDescending(m => m.At).Take(8).ToList();

        var urgent = await open.AsNoTracking()
            .OrderByDescending(w => w.Priority)
            .ThenBy(w => w.CreatedAt)
            .Take(6)
            .Select(w => new UrgentWorkOrder(w.Id, w.Number, w.Title, w.Trailer.TrailerNumber, w.Priority, w.Status,
                w.AssignedMechanic != null ? w.AssignedMechanic.FullName : null, w.CreatedAt))
            .ToListAsync(ct);

        return new DashboardSummary(totalTrailers, inYard, available, outOfService, locations, occupied,
            openCount, unassigned, critical, pmDue, completedLastWeek, averageHours, recentMovements, urgent);
    }
}
