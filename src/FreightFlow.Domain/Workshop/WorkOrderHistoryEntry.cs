using FreightFlow.Domain.Common;

namespace FreightFlow.Domain.Workshop;

/// <summary>An append-only audit record: who changed a work order, when, and from what status to what status.</summary>
public class WorkOrderHistoryEntry : Entity
{
    private WorkOrderHistoryEntry() { }

    internal WorkOrderHistoryEntry(
        WorkOrder workOrder,
        DateTimeOffset occurredAt,
        string performedBy,
        WorkOrderStatus? fromStatus,
        WorkOrderStatus toStatus,
        string details)
    {
        WorkOrder = workOrder;
        OccurredAt = occurredAt;
        PerformedBy = performedBy;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        Details = details;
    }

    public int WorkOrderId { get; private set; }
    public WorkOrder WorkOrder { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }
    public string PerformedBy { get; private set; } = null!;
    public WorkOrderStatus? FromStatus { get; private set; }
    public WorkOrderStatus ToStatus { get; private set; }
    public string Details { get; private set; } = null!;
}
