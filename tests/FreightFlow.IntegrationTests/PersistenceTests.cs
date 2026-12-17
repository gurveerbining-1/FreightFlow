using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Inspections;
using FreightFlow.Application.SampleData;
using FreightFlow.Application.Trailers;
using FreightFlow.Application.Workshop;
using FreightFlow.Application.Yard;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using FreightFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FreightFlow.IntegrationTests;

/// <summary>
/// These tests answer questions unit tests can't: do the EF Core mappings work, do the LINQ queries
/// translate to valid PostgreSQL, and do the database constraints really stop bad data?
/// </summary>
[Collection(PostgresCollection.Name)]
public class PersistenceTests(PostgresFixture postgres)
{
    [Fact]
    public async Task FailedInspection_IsPersistedWithItsWorkOrder_HistoryAndTrailerStatus()
    {
        await using var app = await postgres.CreateAppAsync();
        int trailerId;

        // Act in one scope (= one HTTP request)...
        await using (var scope = app.CreateAsyncScope())
        {
            var trailer = await scope.ServiceProvider.GetRequiredService<ITrailerService>()
                .RegisterAsync(new RegisterTrailerCommand("TRL-9001", "ON-9001", TrailerType.Reefer, "Test"));
            trailerId = trailer.Id;

            await scope.ServiceProvider.GetRequiredService<IYardService>()
                .CheckInAsync(new CheckInCommand(trailerId, null, null));

            await scope.ServiceProvider.GetRequiredService<IInspectionService>().RecordAsync(new RecordInspectionCommand(
                trailerId, InspectionType.Arrival,
                [new InspectionItemInput(TrailerComponent.Brakes, false, "Pads at 2mm"),
                 new InspectionItemInput(TrailerComponent.Lights, true, null)],
                null));
        }

        // ...then read it back through a NEW DbContext, so nothing comes from EF's in-memory cache.
        await using (var scope = app.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FreightFlowDbContext>();

            var trailer = await db.Trailers
                .Include(t => t.Inspections).ThenInclude(i => i.Items)
                .SingleAsync(t => t.Id == trailerId);
            Assert.Equal(ServiceStatus.OutOfService, trailer.ServiceStatus);
            Assert.Equal(2, Assert.Single(trailer.Inspections).Items.Count);

            var workOrder = await db.WorkOrders.Include(w => w.History).SingleAsync(w => w.TrailerId == trailerId);
            Assert.Equal(WorkOrderPriority.Critical, workOrder.Priority);
            Assert.Equal(trailer.Inspections.Single().Id, workOrder.SourceInspectionId);
            Assert.StartsWith("WO-", workOrder.Number);
            Assert.Single(workOrder.History);
        }
    }

    [Fact]
    public async Task ConcurrentCheckIns_OfTheSameTrailer_AreStoppedByThePartialUniqueIndex()
    {
        await using var app = await postgres.CreateAppAsync();
        var trailerId = await RegisterAsync(app, "TRL-9002");

        // Two clerks open the same trailer at the same moment. Each one's C# check passes,
        // because neither has saved yet — only the database can catch this race.
        await using var clerkA = app.CreateAsyncScope();
        await using var clerkB = app.CreateAsyncScope();
        var trailerA = (await clerkA.ServiceProvider.GetRequiredService<ITrailerRepository>().GetByIdAsync(trailerId))!;
        var trailerB = (await clerkB.ServiceProvider.GetRequiredService<ITrailerRepository>().GetByIdAsync(trailerId))!;

        trailerA.CheckIn(DateTimeOffset.UtcNow, "clerk A");
        trailerB.CheckIn(DateTimeOffset.UtcNow, "clerk B");

        await clerkA.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            clerkB.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync());

        Assert.Contains("just checked in by someone else", ex.Message);
    }

    [Fact]
    public async Task ConcurrentParking_InTheSameSpot_IsStoppedByThePartialUniqueIndex()
    {
        await using var app = await postgres.CreateAppAsync();
        var first = await RegisterAsync(app, "TRL-9003");
        var second = await RegisterAsync(app, "TRL-9004");
        int spotId;
        await using (var scope = app.CreateAsyncScope())
        {
            var spot = new YardLocation("P-99", YardLocationType.ParkingSpot);
            scope.ServiceProvider.GetRequiredService<IYardLocationRepository>().Add(spot);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
            spotId = spot.Id;
        }

        await using var clerkA = app.CreateAsyncScope();
        await using var clerkB = app.CreateAsyncScope();
        await Park(clerkA, first);
        await Park(clerkB, second);

        await clerkA.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            clerkB.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync());
        Assert.Contains("location was just taken", ex.Message);

        async Task Park(AsyncServiceScope scope, int trailerId)
        {
            var trailer = (await scope.ServiceProvider.GetRequiredService<ITrailerRepository>().GetByIdAsync(trailerId))!;
            var spot = (await scope.ServiceProvider.GetRequiredService<IYardLocationRepository>().GetByIdAsync(spotId))!;
            trailer.CheckIn(DateTimeOffset.UtcNow, "clerk", spot);
        }
    }

    [Fact]
    public async Task WorkOrderNumbers_ComeFromTheDatabaseSequence()
    {
        await using var app = await postgres.CreateAppAsync();
        await using var scope = app.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IWorkOrderRepository>();

        var first = await repository.NextNumberAsync();
        var second = await repository.NextNumberAsync();

        Assert.Equal("WO-1001", first);
        Assert.Equal("WO-1002", second);
    }

    [Fact]
    public async Task SampleData_SeedsThroughEfCore_AndEveryReportingQueryTranslatesToSql()
    {
        await using var app = await postgres.CreateAppAsync();
        await using (var scope = app.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<SampleDataSeeder>().SeedAsync();
        }

        await using (var scope = app.CreateAsyncScope())
        {
            var summary = await scope.ServiceProvider.GetRequiredService<IDashboardQueries>()
                .GetSummaryAsync(DateTimeOffset.UtcNow);

            Assert.Equal(14, summary.TotalTrailers);
            Assert.Equal(9, summary.TrailersInYard);
            Assert.Equal(2, summary.OutOfServiceTrailers); // TRL-1004 (tires) and TRL-1006 (brakes)
            Assert.Equal(4, summary.OpenWorkOrders);  // WO-1001 (lights) was completed in the sample history
            Assert.NotEmpty(summary.UrgentWorkOrders);
            Assert.Equal(WorkOrderPriority.Critical, summary.UrgentWorkOrders[0].Priority);
            Assert.NotEmpty(summary.RecentMovements);
        }

        await using (var scope = app.CreateAsyncScope())
        {
            var trailers = scope.ServiceProvider.GetRequiredService<ITrailerService>();
            Assert.Equal(9, (await trailers.SearchAsync(new(Availability: TrailerAvailability.InYard))).Count);
            Assert.Equal(5, (await trailers.SearchAsync(new(Availability: TrailerAvailability.OffSite))).Count);
            Assert.Equal(2, (await trailers.SearchAsync(new(Availability: TrailerAvailability.OutOfService))).Count);
            Assert.Single(await trailers.SearchAsync(new(Text: "trl-1004")));       // ILIKE is case-insensitive
            Assert.Equal(3, (await trailers.SearchAsync(new(Text: "prairie"))).Count); // matches carrier

            var board = await scope.ServiceProvider.GetRequiredService<IYardService>().GetYardBoardAsync();
            Assert.Equal(25, board.Slots.Count);
            Assert.Single(board.UnassignedTrailers);

            var workshop = scope.ServiceProvider.GetRequiredService<IWorkshopService>();
            var open = await workshop.SearchAsync(new WorkOrderSearchCriteria(OpenOnly: true));
            Assert.Equal(WorkOrderPriority.Critical, open[0].Priority); // integer priority sorts correctly
            Assert.Contains((await workshop.ListMechanicsAsync()), m => m.OpenWorkOrders > 0);
        }
    }

    private static async Task<int> RegisterAsync(ServiceProvider app, string number)
    {
        await using var scope = app.CreateAsyncScope();
        var trailer = await scope.ServiceProvider.GetRequiredService<ITrailerService>()
            .RegisterAsync(new RegisterTrailerCommand(number, "ON-" + number, TrailerType.DryVan, "Test"));
        return trailer.Id;
    }
}
