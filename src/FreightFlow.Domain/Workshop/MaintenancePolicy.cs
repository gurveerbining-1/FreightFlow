using FreightFlow.Domain.Yard;

namespace FreightFlow.Domain.Workshop;

/// <summary>
/// The company's maintenance rules, written down in one place.
/// If the business changes a rule ("PM every 60 days"), this is the only file that changes.
/// </summary>
public static class MaintenancePolicy
{
    public static readonly TimeSpan PreventiveMaintenanceInterval = TimeSpan.FromDays(90);

    /// <summary>Rule: a trailer with an open work order at or above this priority is not safe to dispatch.</summary>
    public const WorkOrderPriority OutOfServiceThreshold = WorkOrderPriority.High;

    public static bool RequiresTrailerOutOfService(WorkOrderPriority priority) =>
        priority >= OutOfServiceThreshold;

    /// <summary>How urgent a defect found during inspection is, by component.</summary>
    public static WorkOrderPriority PriorityForDefect(TrailerComponent component) => component switch
    {
        TrailerComponent.Brakes or TrailerComponent.Tires => WorkOrderPriority.Critical,
        TrailerComponent.Lights or TrailerComponent.Suspension or
            TrailerComponent.LandingGear or TrailerComponent.ReeferUnit => WorkOrderPriority.High,
        TrailerComponent.Doors or TrailerComponent.Floor or TrailerComponent.Roof => WorkOrderPriority.Medium,
        _ => WorkOrderPriority.Low
    };

    public static WorkOrderType WorkTypeForDefect(TrailerComponent component) =>
        component == TrailerComponent.Tires ? WorkOrderType.TireService : WorkOrderType.Repair;
}
