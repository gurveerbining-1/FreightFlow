using FreightFlow.Domain.Common;

namespace FreightFlow.Domain.Yard;

/// <summary>A walk-around inspection of a trailer: a checklist of components, each passed or failed.</summary>
public class Inspection : Entity
{
    private readonly List<InspectionItem> _items = [];

    private Inspection() { }

    internal Inspection(
        Trailer trailer,
        YardVisit? visit,
        InspectionType type,
        DateTimeOffset inspectedAt,
        string inspectorName,
        string? notes,
        IEnumerable<InspectionItem> items)
    {
        Trailer = trailer;
        TrailerId = trailer.Id;
        YardVisit = visit;
        // Only copy the id if the visit is already saved; for a new visit EF Core fills the FK from the navigation.
        YardVisitId = visit is { Id: > 0 } ? visit.Id : null;
        Type = type;
        InspectedAt = inspectedAt;
        InspectorName = inspectorName;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        _items.AddRange(items);
    }

    public int TrailerId { get; private set; }
    public Trailer Trailer { get; private set; } = null!;
    public int? YardVisitId { get; private set; }
    public YardVisit? YardVisit { get; private set; }

    public InspectionType Type { get; private set; }
    public DateTimeOffset InspectedAt { get; private set; }
    public string InspectorName { get; private set; } = null!;
    public string? Notes { get; private set; }

    public IReadOnlyCollection<InspectionItem> Items => _items;

    public bool Passed => _items.All(i => i.Passed);
    public IEnumerable<InspectionItem> FailedItems => _items.Where(i => !i.Passed);
}

/// <summary>One line of the inspection checklist.</summary>
public class InspectionItem : Entity
{
    private InspectionItem() { }

    public InspectionItem(TrailerComponent component, bool passed, string? notes = null)
    {
        if (!passed && string.IsNullOrWhiteSpace(notes))
        {
            throw new DomainException($"Describe the defect found on {component}.");
        }

        Component = component;
        Passed = passed;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public int InspectionId { get; private set; }
    public TrailerComponent Component { get; private set; }
    public bool Passed { get; private set; }
    public string? Notes { get; private set; }
}
