namespace FreightFlow.Domain.Workshop;

public enum WorkOrderType
{
    Repair,
    PreventiveMaintenance,
    SafetyCheck,
    TireService
}

/// <summary>
/// Explicit numbers because priority is ORDINAL: Critical > High > Medium > Low.
/// It is stored as an integer so SQL can sort and compare it correctly
/// (stored as text, "Critical" &lt; "High" &lt; "Low" &lt; "Medium" alphabetically — wrong).
/// </summary>
public enum WorkOrderPriority
{
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4
}

public enum WorkOrderStatus
{
    Open,
    Assigned,
    InProgress,
    Completed,
    Cancelled
}
