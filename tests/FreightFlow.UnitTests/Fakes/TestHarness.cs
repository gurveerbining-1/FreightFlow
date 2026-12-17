using FreightFlow.Application.Inspections;
using FreightFlow.Application.Trailers;
using FreightFlow.Application.Workshop;
using FreightFlow.Application.Yard;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using Microsoft.Extensions.Logging.Abstractions;

namespace FreightFlow.UnitTests.Fakes;

/// <summary>
/// Builds the real application services wired to in-memory fakes — the same thing the DI container
/// does in Program.cs, just by hand. Each test creates a fresh harness, so tests never share state.
/// </summary>
public sealed class TestHarness
{
    public static readonly DateTimeOffset Start = new(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);

    public InMemoryStore Store { get; } = new();
    public FixedTimeProvider Time { get; } = new(Start);
    public TestCurrentUser User { get; } = new();

    public InMemoryTrailerRepository TrailerRepository => new(Store);
    public InMemoryWorkOrderRepository WorkOrderRepository => new(Store);
    private InMemoryUnitOfWork UnitOfWork => new(Store);
    private WorkOrderIssuer Issuer => new(WorkOrderRepository, Time, User);

    public TrailerService Trailers => new(TrailerRepository, UnitOfWork, NullLogger<TrailerService>.Instance);

    public YardService Yard => new(TrailerRepository, new InMemoryYardLocationRepository(Store), UnitOfWork, Time, User,
        NullLogger<YardService>.Instance);

    public InspectionService Inspections => new(TrailerRepository, Issuer, UnitOfWork, Time, User,
        NullLogger<InspectionService>.Instance);

    public WorkshopService Workshop => new(WorkOrderRepository, TrailerRepository, new InMemoryMechanicRepository(Store),
        Issuer, UnitOfWork, Time, User, NullLogger<WorkshopService>.Instance);

    // ----- Arrange helpers -----

    public Trailer AddTrailer(string number = "TRL-0001", TrailerType type = TrailerType.DryVan, DateTimeOffset? lastPm = null)
    {
        var trailer = new Trailer(number, "ON-TEST" + Store.Trailers.Count, type, "Test Carrier");
        trailer.RecordPreventiveMaintenance(lastPm ?? Start.AddDays(-10));
        Store.Trailers.Add(trailer);
        Store.Save();
        return trailer;
    }

    public YardLocation AddLocation(string code = "P-01", YardLocationType type = YardLocationType.ParkingSpot)
    {
        var location = new YardLocation(code, type);
        Store.Locations.Add(location);
        Store.Save();
        return location;
    }

    public Mechanic AddMechanic(string name = "Pat Mechanic", string employeeNumber = "EMP-1")
    {
        var mechanic = new Mechanic(name, employeeNumber);
        Store.Mechanics.Add(mechanic);
        Store.Save();
        return mechanic;
    }

    public static IReadOnlyList<InspectionItemInput> Checklist(params (TrailerComponent Component, bool Passed, string? Notes)[] items) =>
        items.Select(i => new InspectionItemInput(i.Component, i.Passed, i.Notes)).ToList();
}
