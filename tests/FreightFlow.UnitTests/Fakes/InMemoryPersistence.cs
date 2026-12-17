using FreightFlow.Application.Abstractions;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;

namespace FreightFlow.UnitTests.Fakes;

/// <summary>
/// A tiny in-memory "database" for unit tests. Because the services depend on interfaces
/// (ITrailerRepository...), tests can swap PostgreSQL for plain lists — no Docker, runs in milliseconds.
/// </summary>
public sealed class InMemoryStore
{
    private int _nextId = 1;
    private long _nextWorkOrderNumber = 1001;

    public List<Trailer> Trailers { get; } = [];
    public List<YardLocation> Locations { get; } = [];
    public List<Mechanic> Mechanics { get; } = [];
    public List<WorkOrder> WorkOrders { get; } = [];
    public int SaveCount { get; private set; }

    public string NextWorkOrderNumber() => $"WO-{_nextWorkOrderNumber++}";

    /// <summary>Mimics what EF Core does on SaveChanges: gives every new entity an id.</summary>
    public void Save()
    {
        SaveCount++;
        IEnumerable<Entity> all = Trailers.Cast<Entity>()
            .Concat(Trailers.SelectMany(t => t.Visits))
            .Concat(Trailers.SelectMany(t => t.Inspections))
            .Concat(Trailers.SelectMany(t => t.Inspections).SelectMany(i => i.Items))
            .Concat(Locations)
            .Concat(Mechanics)
            .Concat(WorkOrders)
            .Concat(WorkOrders.SelectMany(w => w.History));

        foreach (var entity in all.Where(e => e.Id == 0))
        {
            typeof(Entity).GetProperty(nameof(Entity.Id))!.SetValue(entity, _nextId++);
        }
    }
}

public sealed class InMemoryUnitOfWork(InMemoryStore store) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        store.Save();
        return Task.CompletedTask;
    }
}

public sealed class InMemoryTrailerRepository(InMemoryStore store) : ITrailerRepository
{
    public Task<Trailer?> GetByIdAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(store.Trailers.SingleOrDefault(t => t.Id == id));

    public Task<bool> TrailerNumberExistsAsync(string trailerNumber, CancellationToken ct = default) =>
        Task.FromResult(store.Trailers.Any(t => t.TrailerNumber == trailerNumber));

    public Task<IReadOnlyList<Trailer>> SearchAsync(TrailerSearchCriteria criteria, CancellationToken ct = default)
    {
        IEnumerable<Trailer> query = store.Trailers;

        if (!string.IsNullOrWhiteSpace(criteria.Text))
        {
            var text = criteria.Text.Trim();
            query = query.Where(t =>
                t.TrailerNumber.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                t.LicensePlate.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                t.Carrier.Contains(text, StringComparison.OrdinalIgnoreCase));
        }

        if (criteria.Type is { } type)
        {
            query = query.Where(t => t.Type == type);
        }

        query = criteria.Availability switch
        {
            TrailerAvailability.InYard => query.Where(t => t.IsInYard),
            TrailerAvailability.OffSite => query.Where(t => !t.IsInYard),
            TrailerAvailability.Available => query.Where(t => t.IsAvailable),
            TrailerAvailability.OutOfService => query.Where(t => t.ServiceStatus == ServiceStatus.OutOfService),
            _ => query
        };

        return Task.FromResult<IReadOnlyList<Trailer>>(query.OrderBy(t => t.TrailerNumber).ToList());
    }

    public Task<Trailer?> GetOccupantAsync(int yardLocationId, CancellationToken ct = default) =>
        Task.FromResult(store.Trailers.FirstOrDefault(t => t.CurrentVisit?.YardLocationId == yardLocationId));

    public void Add(Trailer trailer) => store.Trailers.Add(trailer);
}

public sealed class InMemoryYardLocationRepository(InMemoryStore store) : IYardLocationRepository
{
    public Task<YardLocation?> GetByIdAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(store.Locations.SingleOrDefault(l => l.Id == id));

    public Task<IReadOnlyList<YardLocation>> ListAsync(bool includeClosed = false, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<YardLocation>>(store.Locations.Where(l => includeClosed || l.IsActive).OrderBy(l => l.Code).ToList());

    public void Add(YardLocation location) => store.Locations.Add(location);
}

public sealed class InMemoryMechanicRepository(InMemoryStore store) : IMechanicRepository
{
    public Task<Mechanic?> GetByIdAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(store.Mechanics.SingleOrDefault(m => m.Id == id));

    public Task<IReadOnlyList<Mechanic>> ListAsync(bool activeOnly = false, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Mechanic>>(store.Mechanics.Where(m => !activeOnly || m.IsActive).OrderBy(m => m.FullName).ToList());

    public Task<bool> EmployeeNumberExistsAsync(string employeeNumber, CancellationToken ct = default) =>
        Task.FromResult(store.Mechanics.Any(m => m.EmployeeNumber == employeeNumber));

    public void Add(Mechanic mechanic) => store.Mechanics.Add(mechanic);
}

public sealed class InMemoryWorkOrderRepository(InMemoryStore store) : IWorkOrderRepository
{
    public Task<WorkOrder?> GetByIdAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(store.WorkOrders.SingleOrDefault(w => w.Id == id));

    public Task<IReadOnlyList<WorkOrder>> SearchAsync(WorkOrderSearchCriteria criteria, CancellationToken ct = default)
    {
        IEnumerable<WorkOrder> query = store.WorkOrders;
        if (criteria.OpenOnly) query = query.Where(w => w.IsOpen);
        if (criteria.Status is { } status) query = query.Where(w => w.Status == status);
        if (criteria.Priority is { } priority) query = query.Where(w => w.Priority == priority);
        if (criteria.MechanicId is { } mechanicId) query = query.Where(w => w.AssignedMechanicId == mechanicId);
        if (!string.IsNullOrWhiteSpace(criteria.Text))
        {
            var text = criteria.Text.Trim();
            query = query.Where(w =>
                w.Number.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                w.Title.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                w.Trailer.TrailerNumber.Contains(text, StringComparison.OrdinalIgnoreCase));
        }

        return Task.FromResult<IReadOnlyList<WorkOrder>>(query
            .OrderBy(w => !w.IsOpen).ThenByDescending(w => w.Priority).ThenBy(w => w.CreatedAt).ToList());
    }

    public Task<IReadOnlyList<WorkOrder>> ListForTrailerAsync(int trailerId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<WorkOrder>>(store.WorkOrders.Where(w => w.TrailerId == trailerId).OrderByDescending(w => w.CreatedAt).ToList());

    public Task<int> CountOpenOutOfServiceWorkOrdersAsync(int trailerId, int? excludingWorkOrderId = null, CancellationToken ct = default) =>
        Task.FromResult(store.WorkOrders.Count(w =>
            w.TrailerId == trailerId &&
            w.Id != excludingWorkOrderId &&
            w.IsOpen &&
            w.Priority >= MaintenancePolicy.OutOfServiceThreshold));

    public Task<bool> HasOpenWorkOrderOfTypeAsync(int trailerId, WorkOrderType type, CancellationToken ct = default) =>
        Task.FromResult(store.WorkOrders.Any(w => w.TrailerId == trailerId && w.Type == type && w.IsOpen));

    public Task<IReadOnlyDictionary<int, int>> CountOpenByMechanicAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<int, int>>(store.WorkOrders
            .Where(w => w.IsOpen && w.AssignedMechanicId is not null)
            .GroupBy(w => w.AssignedMechanicId!.Value)
            .ToDictionary(g => g.Key, g => g.Count()));

    public Task<string> NextNumberAsync(CancellationToken ct = default) => Task.FromResult(store.NextWorkOrderNumber());

    public void Add(WorkOrder workOrder) => store.WorkOrders.Add(workOrder);
}

/// <summary>A clock you control. Real code asks TimeProvider for the time, so tests can freeze or advance it.</summary>
public sealed class FixedTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}

public sealed class TestCurrentUser(string name = "test.user") : ICurrentUser
{
    public string Name { get; } = name;
}
