using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;

namespace FreightFlow.Domain.Yard;

/// <summary>
/// A trailer is the central "aggregate" of the yard module: its yard visits and inspections
/// are only ever changed through methods on this class, so the rules live in one place.
///
/// Notice there are no public setters. You cannot write `trailer.ServiceStatus = ...`
/// from a web page; you have to call a method like <see cref="CheckOut"/>, which checks the rules first.
/// </summary>
public class Trailer : Entity
{
    private readonly List<YardVisit> _visits = [];
    private readonly List<Inspection> _inspections = [];

    // EF Core needs a parameterless constructor to materialize rows. Private = nobody else can use it.
    private Trailer() { }

    public Trailer(string trailerNumber, string licensePlate, TrailerType type, string carrier)
    {
        TrailerNumber = Required(trailerNumber, "Trailer number").ToUpperInvariant();
        LicensePlate = Required(licensePlate, "License plate").ToUpperInvariant();
        Carrier = Required(carrier, "Carrier");
        Type = type;
        ServiceStatus = ServiceStatus.InService;
    }

    public string TrailerNumber { get; private set; } = null!;
    public string LicensePlate { get; private set; } = null!;
    public TrailerType Type { get; private set; }
    public string Carrier { get; private set; } = null!;
    public ServiceStatus ServiceStatus { get; private set; }
    public string? OutOfServiceReason { get; private set; }
    public DateTimeOffset? LastPreventiveMaintenanceAt { get; private set; }

    public IReadOnlyCollection<YardVisit> Visits => _visits;
    public IReadOnlyCollection<Inspection> Inspections => _inspections;

    // ----- Derived state (not stored in the database) -----

    public YardVisit? CurrentVisit => _visits.SingleOrDefault(v => v.IsActive);
    public bool IsInYard => CurrentVisit is not null;

    /// <summary>"Available" = physically in the yard AND allowed to be dispatched.</summary>
    public bool IsAvailable => IsInYard && ServiceStatus == ServiceStatus.InService;

    public bool IsPreventiveMaintenanceDue(DateTimeOffset now) =>
        LastPreventiveMaintenanceAt is null ||
        now - LastPreventiveMaintenanceAt.Value >= MaintenancePolicy.PreventiveMaintenanceInterval;

    // ----- Behaviour (the business rules) -----

    /// <summary>Gate check-in. Rule: a trailer can only have one open yard visit.</summary>
    public YardVisit CheckIn(DateTimeOffset arrivedAt, string checkedInBy, YardLocation? location = null, string? notes = null)
    {
        if (IsInYard)
        {
            throw new DomainException(
                $"Trailer {TrailerNumber} is already checked in (arrived {CurrentVisit!.ArrivedAt:yyyy-MM-dd HH:mm}).");
        }

        location?.EnsureCanAccept(this);

        var visit = new YardVisit(this, arrivedAt, Required(checkedInBy, "Checked in by"), location, notes);
        _visits.Add(visit);
        return visit;
    }

    /// <summary>Park the trailer somewhere (or move it). Occupancy is checked by the service, which can query other trailers.</summary>
    public void AssignLocation(YardLocation location)
    {
        var visit = CurrentVisit
            ?? throw new DomainException($"Trailer {TrailerNumber} is not in the yard, so it cannot be assigned a location.");

        if (visit.YardLocationId == location.Id)
        {
            throw new DomainException($"Trailer {TrailerNumber} is already at {location.Code}.");
        }

        location.EnsureCanAccept(this);
        visit.MoveTo(location);
    }

    /// <summary>Gate check-out (the trailer is dispatched). Rule: out-of-service trailers cannot leave.</summary>
    public void CheckOut(DateTimeOffset departedAt, string checkedOutBy)
    {
        var visit = CurrentVisit
            ?? throw new DomainException($"Trailer {TrailerNumber} is not in the yard.");

        if (ServiceStatus == ServiceStatus.OutOfService)
        {
            throw new DomainException(
                $"Trailer {TrailerNumber} is out of service ({OutOfServiceReason}) and cannot be dispatched until its repairs are completed.");
        }

        visit.Close(departedAt, Required(checkedOutBy, "Checked out by"));
    }

    /// <summary>Record a yard inspection. Rule: inspections happen in the yard and every failed item needs a description.</summary>
    public Inspection RecordInspection(
        InspectionType type,
        DateTimeOffset inspectedAt,
        string inspectorName,
        IEnumerable<InspectionItem> items,
        string? notes = null)
    {
        if (!IsInYard)
        {
            throw new DomainException($"Trailer {TrailerNumber} must be checked in before it can be inspected.");
        }

        var itemList = items.ToList();
        if (itemList.Count == 0)
        {
            throw new DomainException("An inspection must check at least one component.");
        }

        var duplicate = itemList.GroupBy(i => i.Component).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new DomainException($"{duplicate.Key} appears more than once in the inspection.");
        }

        var inspection = new Inspection(this, CurrentVisit, type, inspectedAt, Required(inspectorName, "Inspector"), notes, itemList);
        _inspections.Add(inspection);
        return inspection;
    }

    /// <summary>Called by the workshop when a safety-critical work order is opened.</summary>
    public void MarkOutOfService(string reason)
    {
        if (ServiceStatus == ServiceStatus.OutOfService)
        {
            return; // already out of service; keep the original reason
        }

        ServiceStatus = ServiceStatus.OutOfService;
        OutOfServiceReason = Required(reason, "Reason");
    }

    /// <summary>Called by the workshop when the last safety-critical work order is closed.</summary>
    public void ReturnToService()
    {
        ServiceStatus = ServiceStatus.InService;
        OutOfServiceReason = null;
    }

    public void RecordPreventiveMaintenance(DateTimeOffset performedAt)
    {
        LastPreventiveMaintenanceAt = performedAt;
    }

    private static string Required(string? value, string field) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new DomainException($"{field} is required.")
            : value.Trim();
}
