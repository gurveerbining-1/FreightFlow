using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;

namespace FreightFlow.Application.Abstractions;

// These interfaces are the "ports" the application needs from the outside world.
// The Application layer only knows these contracts; Infrastructure provides the EF Core implementations,
// and the unit tests provide simple in-memory fakes. That is the Dependency Inversion Principle in practice.

public interface ITrailerRepository
{
    /// <summary>Loads the full aggregate: visits (with locations) and inspections (with items).</summary>
    Task<Trailer?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<bool> TrailerNumberExistsAsync(string trailerNumber, CancellationToken ct = default);

    Task<IReadOnlyList<Trailer>> SearchAsync(TrailerSearchCriteria criteria, CancellationToken ct = default);

    /// <summary>The trailer currently parked at a location, if any.</summary>
    Task<Trailer?> GetOccupantAsync(int yardLocationId, CancellationToken ct = default);

    void Add(Trailer trailer);
}

public interface IYardLocationRepository
{
    Task<YardLocation?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<YardLocation>> ListAsync(bool includeClosed = false, CancellationToken ct = default);
    void Add(YardLocation location);
}

public interface IWorkOrderRepository
{
    /// <summary>Loads the work order with its trailer, mechanic and history.</summary>
    Task<WorkOrder?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<WorkOrder>> SearchAsync(WorkOrderSearchCriteria criteria, CancellationToken ct = default);

    Task<IReadOnlyList<WorkOrder>> ListForTrailerAsync(int trailerId, CancellationToken ct = default);

    /// <summary>Open High/Critical work orders on a trailer, optionally ignoring one (the one being closed).</summary>
    Task<int> CountOpenOutOfServiceWorkOrdersAsync(int trailerId, int? excludingWorkOrderId = null, CancellationToken ct = default);

    Task<bool> HasOpenWorkOrderOfTypeAsync(int trailerId, WorkOrderType type, CancellationToken ct = default);

    /// <summary>Open work orders per mechanic id — used to show workload.</summary>
    Task<IReadOnlyDictionary<int, int>> CountOpenByMechanicAsync(CancellationToken ct = default);

    /// <summary>Next human-friendly number such as "WO-1042" (backed by a database sequence).</summary>
    Task<string> NextNumberAsync(CancellationToken ct = default);

    void Add(WorkOrder workOrder);
}

public interface IMechanicRepository
{
    Task<Mechanic?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<Mechanic>> ListAsync(bool activeOnly = false, CancellationToken ct = default);
    Task<bool> EmployeeNumberExistsAsync(string employeeNumber, CancellationToken ct = default);
    void Add(Mechanic mechanic);
}

/// <summary>
/// Commits everything changed during one request as a single database transaction.
/// Example: recording a failed inspection adds the inspection, creates two work orders and marks
/// the trailer out of service. Either all of that is saved, or none of it.
/// </summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Who is performing the action. In a real system this comes from the signed-in user.</summary>
public interface ICurrentUser
{
    string Name { get; }
}

// ----- Search criteria -----

public enum TrailerAvailability
{
    Available,
    OutOfService,
    InYard,
    OffSite
}

public sealed record TrailerSearchCriteria(
    string? Text = null,
    TrailerType? Type = null,
    TrailerAvailability? Availability = null);

public sealed record WorkOrderSearchCriteria(
    WorkOrderStatus? Status = null,
    WorkOrderPriority? Priority = null,
    int? MechanicId = null,
    bool OpenOnly = false,
    string? Text = null);
