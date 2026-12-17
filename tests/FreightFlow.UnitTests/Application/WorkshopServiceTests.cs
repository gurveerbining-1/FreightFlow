using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Common;
using FreightFlow.Application.Workshop;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.UnitTests.Fakes;

namespace FreightFlow.UnitTests.Application;

public class WorkshopServiceTests
{
    private readonly TestHarness _app = new();

    [Fact]
    public async Task GenerateDuePreventiveMaintenance_OpensOnePerOverdueTrailer_AndNeverDuplicates()
    {
        _app.AddTrailer("TRL-0001", lastPm: TestHarness.Start.AddDays(-120)); // overdue
        _app.AddTrailer("TRL-0002", lastPm: TestHarness.Start.AddDays(-30));  // fine
        _app.AddTrailer("TRL-0003", lastPm: TestHarness.Start.AddDays(-95));  // overdue

        var firstRun = await _app.Workshop.GenerateDuePreventiveMaintenanceAsync();
        var secondRun = await _app.Workshop.GenerateDuePreventiveMaintenanceAsync();

        Assert.Equal(2, firstRun);
        Assert.Equal(0, secondRun);
        Assert.All(_app.Store.WorkOrders, w => Assert.Equal(WorkOrderType.PreventiveMaintenance, w.Type));
        Assert.Equal(new[] { "TRL-0001", "TRL-0003" }, _app.Store.WorkOrders.Select(w => w.Trailer.TrailerNumber).Order().ToArray());
    }

    [Fact]
    public async Task CompletingPreventiveMaintenance_ResetsTheTrailersPmClock()
    {
        var trailer = _app.AddTrailer(lastPm: TestHarness.Start.AddDays(-100));
        var mechanic = _app.AddMechanic();
        await _app.Workshop.GenerateDuePreventiveMaintenanceAsync();
        var pm = Assert.Single(_app.Store.WorkOrders);

        await _app.Workshop.AssignAsync(pm.Id, mechanic.Id);
        await _app.Workshop.StartAsync(pm.Id);
        _app.Time.Advance(TimeSpan.FromHours(3));
        await _app.Workshop.CompleteAsync(pm.Id, "Full service", 2.5m);

        Assert.Equal(_app.Time.GetUtcNow(), trailer.LastPreventiveMaintenanceAt);
        Assert.False(trailer.IsPreventiveMaintenanceDue(_app.Time.GetUtcNow()));
    }

    [Fact]
    public async Task CreateWorkOrder_HighPriority_TakesTrailerOutOfService_WithReason()
    {
        var trailer = _app.AddTrailer();

        var workOrder = await _app.Workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(
            trailer.Id, WorkOrderType.SafetyCheck, WorkOrderPriority.High, "Landing gear bent", null));

        Assert.Equal("WO-1001", workOrder.Number);
        Assert.Contains("WO-1001", trailer.OutOfServiceReason);
    }

    [Fact]
    public async Task Assign_UnknownMechanic_ThrowsNotFound()
    {
        var trailer = _app.AddTrailer();
        var workOrder = await _app.Workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(
            trailer.Id, WorkOrderType.Repair, WorkOrderPriority.Low, "Mud flap", null));

        await Assert.ThrowsAsync<NotFoundException>(() => _app.Workshop.AssignAsync(workOrder.Id, mechanicId: 404));
    }

    [Fact]
    public async Task RegisterMechanic_WithDuplicateEmployeeNumber_IsRejected()
    {
        _app.AddMechanic("Ana", "EMP-7");

        await Assert.ThrowsAsync<DomainException>(() =>
            _app.Workshop.RegisterMechanicAsync(new RegisterMechanicCommand("Ben", "emp-7", null)));
    }

    [Fact]
    public async Task ListMechanics_ReportsOpenWorkload()
    {
        var trailer = _app.AddTrailer();
        var busy = _app.AddMechanic("Ana", "EMP-1");
        _app.AddMechanic("Ben", "EMP-2");
        for (var i = 0; i < 2; i++)
        {
            var w = await _app.Workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(
                trailer.Id, WorkOrderType.Repair, WorkOrderPriority.Low, $"Job {i}", null));
            await _app.Workshop.AssignAsync(w.Id, busy.Id);
        }

        var workload = await _app.Workshop.ListMechanicsAsync();

        Assert.Equal(2, workload.Single(m => m.Mechanic.FullName == "Ana").OpenWorkOrders);
        Assert.Equal(0, workload.Single(m => m.Mechanic.FullName == "Ben").OpenWorkOrders);
    }

    [Fact]
    public async Task Search_OpenOnly_SortsMostUrgentFirst()
    {
        var trailer = _app.AddTrailer();
        foreach (var priority in new[] { WorkOrderPriority.Low, WorkOrderPriority.Critical, WorkOrderPriority.Medium })
        {
            await _app.Workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(trailer.Id, WorkOrderType.Repair, priority, "x", null));
        }

        var results = await _app.Workshop.SearchAsync(new WorkOrderSearchCriteria(OpenOnly: true));

        Assert.Equal(new[] { WorkOrderPriority.Critical, WorkOrderPriority.Medium, WorkOrderPriority.Low },
            results.Select(w => w.Priority).ToArray());
    }
}
