using FreightFlow.Application.Abstractions;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;

namespace FreightFlow.Application.Workshop;

/// <summary>
/// The single place where work orders are opened — whether a person creates one by hand,
/// an inspection fails, or preventive maintenance comes due.
/// It does NOT save; the calling service saves once, so everything happens in one transaction.
/// </summary>
public sealed class WorkOrderIssuer(IWorkOrderRepository workOrders, TimeProvider time, ICurrentUser currentUser)
{
    public async Task<WorkOrder> IssueAsync(
        Trailer trailer,
        WorkOrderType type,
        WorkOrderPriority priority,
        string title,
        string? description,
        Inspection? sourceInspection = null,
        CancellationToken ct = default)
    {
        var number = await workOrders.NextNumberAsync(ct);
        var workOrder = new WorkOrder(number, trailer, type, priority, title, description,
            time.GetUtcNow(), currentUser.Name, sourceInspection);

        workOrders.Add(workOrder);

        // Cross-module rule: safety-critical work takes the trailer out of service immediately.
        if (workOrder.TakesTrailerOutOfService)
        {
            trailer.MarkOutOfService($"{workOrder.Number}: {workOrder.Title}");
        }

        return workOrder;
    }
}
