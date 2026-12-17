using FreightFlow.Domain.Workshop;

namespace FreightFlow.Application.Abstractions;

/// <summary>
/// Read-only reporting queries. These return small "read models" (records) instead of entities,
/// because the dashboard only needs numbers — there is no reason to load whole objects to count them.
/// (Separating reads from writes like this is a light version of the CQRS pattern.)
/// </summary>
public interface IDashboardQueries
{
    Task<DashboardSummary> GetSummaryAsync(DateTimeOffset now, CancellationToken ct = default);
}

public sealed record DashboardSummary(
    int TotalTrailers,
    int TrailersInYard,
    int AvailableTrailers,
    int OutOfServiceTrailers,
    int YardLocations,
    int OccupiedLocations,
    int OpenWorkOrders,
    int UnassignedWorkOrders,
    int CriticalWorkOrders,
    int PreventiveMaintenanceDue,
    int CompletedLast7Days,
    double? AverageRepairHoursLast30Days,
    IReadOnlyList<YardMovement> RecentMovements,
    IReadOnlyList<UrgentWorkOrder> UrgentWorkOrders)
{
    public int OccupancyPercent => YardLocations == 0 ? 0 : (int)Math.Round(100.0 * OccupiedLocations / YardLocations);
}

public sealed record YardMovement(int TrailerId, string TrailerNumber, bool IsArrival, DateTimeOffset At, string? LocationCode);

public sealed record UrgentWorkOrder(
    int Id,
    string Number,
    string Title,
    string TrailerNumber,
    WorkOrderPriority Priority,
    WorkOrderStatus Status,
    string? MechanicName,
    DateTimeOffset CreatedAt);
