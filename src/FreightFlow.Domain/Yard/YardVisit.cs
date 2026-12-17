using FreightFlow.Domain.Common;

namespace FreightFlow.Domain.Yard;

/// <summary>
/// One stay in the yard: from gate check-in to gate check-out.
/// A visit with no DepartedAt is "active" — the trailer is in the yard right now.
/// Keeping every visit (instead of a single "IsInYard" flag) gives us a full movement history.
/// </summary>
public class YardVisit : Entity
{
    private YardVisit() { }

    internal YardVisit(Trailer trailer, DateTimeOffset arrivedAt, string checkedInBy, YardLocation? location, string? notes)
    {
        Trailer = trailer;
        TrailerId = trailer.Id;
        ArrivedAt = arrivedAt;
        CheckedInBy = checkedInBy;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (location is not null)
        {
            MoveTo(location);
        }
    }

    public int TrailerId { get; private set; }
    public Trailer Trailer { get; private set; } = null!;

    public int? YardLocationId { get; private set; }
    public YardLocation? YardLocation { get; private set; }

    public DateTimeOffset ArrivedAt { get; private set; }
    public string CheckedInBy { get; private set; } = null!;
    public DateTimeOffset? DepartedAt { get; private set; }
    public string? CheckedOutBy { get; private set; }
    public string? Notes { get; private set; }

    public bool IsActive => DepartedAt is null;

    public TimeSpan DwellTime(DateTimeOffset now) => (DepartedAt ?? now) - ArrivedAt;

    internal void MoveTo(YardLocation location)
    {
        YardLocation = location;
        YardLocationId = location.Id;
    }

    internal void Close(DateTimeOffset departedAt, string checkedOutBy)
    {
        if (departedAt < ArrivedAt)
        {
            throw new DomainException("Departure time cannot be before arrival time.");
        }

        DepartedAt = departedAt;
        CheckedOutBy = checkedOutBy;
    }
}
