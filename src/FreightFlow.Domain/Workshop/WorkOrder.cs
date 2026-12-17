using FreightFlow.Domain.Common;
using FreightFlow.Domain.Yard;

namespace FreightFlow.Domain.Workshop;

/// <summary>
/// A maintenance job on a trailer. Its status follows a strict state machine
/// (see <see cref="AllowedTransitions"/>) and every change is written to <see cref="History"/>.
/// </summary>
public class WorkOrder : Entity
{
    /// <summary>
    /// The state machine as data. Reading this table answers "what can happen next?"
    /// without digging through if-statements.
    /// </summary>
    private static readonly IReadOnlyDictionary<WorkOrderStatus, WorkOrderStatus[]> AllowedTransitions =
        new Dictionary<WorkOrderStatus, WorkOrderStatus[]>
        {
            [WorkOrderStatus.Open] = [WorkOrderStatus.Assigned, WorkOrderStatus.Cancelled],
            [WorkOrderStatus.Assigned] = [WorkOrderStatus.Assigned, WorkOrderStatus.InProgress, WorkOrderStatus.Cancelled],
            [WorkOrderStatus.InProgress] = [WorkOrderStatus.Completed, WorkOrderStatus.Cancelled],
            [WorkOrderStatus.Completed] = [],
            [WorkOrderStatus.Cancelled] = []
        };

    private readonly List<WorkOrderHistoryEntry> _history = [];

    private WorkOrder() { }

    public WorkOrder(
        string number,
        Trailer trailer,
        WorkOrderType type,
        WorkOrderPriority priority,
        string title,
        string? description,
        DateTimeOffset createdAt,
        string createdBy,
        Inspection? sourceInspection = null)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new DomainException("Work order title is required.");
        if (!Enum.IsDefined(priority)) throw new DomainException("Unknown priority.");

        Number = number;
        Trailer = trailer;
        TrailerId = trailer.Id;
        Type = type;
        Priority = priority;
        Title = title.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        CreatedAt = createdAt;
        CreatedBy = createdBy;
        SourceInspection = sourceInspection;
        SourceInspectionId = sourceInspection is { Id: > 0 } ? sourceInspection.Id : null;
        Status = WorkOrderStatus.Open;

        _history.Add(new WorkOrderHistoryEntry(this, createdAt, createdBy, null, WorkOrderStatus.Open,
            $"Created with {priority} priority"));
    }

    public string Number { get; private set; } = null!;
    public int TrailerId { get; private set; }
    public Trailer Trailer { get; private set; } = null!;
    public int? SourceInspectionId { get; private set; }
    public Inspection? SourceInspection { get; private set; }

    public WorkOrderType Type { get; private set; }
    public WorkOrderPriority Priority { get; private set; }
    public string Title { get; private set; } = null!;
    public string? Description { get; private set; }
    public WorkOrderStatus Status { get; private set; }

    public int? AssignedMechanicId { get; private set; }
    public Mechanic? AssignedMechanic { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public string CreatedBy { get; private set; } = null!;
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public string? ResolutionNotes { get; private set; }
    public decimal? LaborHours { get; private set; }

    public IReadOnlyCollection<WorkOrderHistoryEntry> History => _history;

    public bool IsOpen => Status is not (WorkOrderStatus.Completed or WorkOrderStatus.Cancelled);
    public bool TakesTrailerOutOfService => MaintenancePolicy.RequiresTrailerOutOfService(Priority);

    public bool CanTransitionTo(WorkOrderStatus next) => AllowedTransitions[Status].Contains(next);

    public void AssignTo(Mechanic mechanic, DateTimeOffset at, string performedBy)
    {
        if (!mechanic.IsActive)
        {
            throw new DomainException($"{mechanic.FullName} is no longer active and cannot be assigned work.");
        }

        // Compare by reference OR by a real (saved) id — two unsaved objects both have Id 0.
        var sameMechanic = ReferenceEquals(AssignedMechanic, mechanic) ||
                           (mechanic.Id != 0 && AssignedMechanicId == mechanic.Id);
        if (sameMechanic && Status == WorkOrderStatus.Assigned)
        {
            throw new DomainException($"{Number} is already assigned to {mechanic.FullName}.");
        }

        var details = AssignedMechanic is null
            ? $"Assigned to {mechanic.FullName}"
            : $"Reassigned from {AssignedMechanic.FullName} to {mechanic.FullName}";

        TransitionTo(WorkOrderStatus.Assigned, at, performedBy, details);
        AssignedMechanic = mechanic;
        AssignedMechanicId = mechanic.Id;
    }

    public void Start(DateTimeOffset at, string performedBy)
    {
        TransitionTo(WorkOrderStatus.InProgress, at, performedBy, $"Work started by {AssignedMechanic?.FullName ?? "mechanic"}");
        StartedAt = at;
    }

    public void Complete(DateTimeOffset at, string performedBy, string resolutionNotes, decimal laborHours)
    {
        if (string.IsNullOrWhiteSpace(resolutionNotes))
        {
            throw new DomainException("Describe the work performed before completing the work order.");
        }

        if (laborHours is <= 0 or > 200)
        {
            throw new DomainException("Labor hours must be between 0 and 200.");
        }

        TransitionTo(WorkOrderStatus.Completed, at, performedBy, $"Completed ({laborHours:0.##} h): {resolutionNotes.Trim()}");
        ResolutionNotes = resolutionNotes.Trim();
        LaborHours = laborHours;
        ClosedAt = at;
    }

    public void Cancel(DateTimeOffset at, string performedBy, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("A reason is required to cancel a work order.");
        }

        TransitionTo(WorkOrderStatus.Cancelled, at, performedBy, $"Cancelled: {reason.Trim()}");
        ResolutionNotes = reason.Trim();
        ClosedAt = at;
    }

    private void TransitionTo(WorkOrderStatus next, DateTimeOffset at, string performedBy, string details)
    {
        if (!CanTransitionTo(next))
        {
            throw new DomainException($"Work order {Number} cannot go from {Status} to {next}.");
        }

        _history.Add(new WorkOrderHistoryEntry(this, at, performedBy, Status, next, details));
        Status = next;
    }
}
