using FreightFlow.Application.Inspections;
using FreightFlow.Application.Workshop;
using FreightFlow.Application.Yard;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using FreightFlow.UnitTests.Fakes;

namespace FreightFlow.UnitTests.Application;

/// <summary>
/// The cross-module business logic: yard inspections drive workshop work orders,
/// and workshop work orders decide whether the yard may dispatch a trailer.
/// </summary>
public class InspectionToRepairWorkflowTests
{
    private readonly TestHarness _app = new();

    [Fact]
    public async Task TheCompleteDemoScenario_ArriveInspectRepairDispatch()
    {
        // 1-3. A trailer arrives, is checked in, and parked.
        var trailer = _app.AddTrailer("TRL-2001");
        var spot = _app.AddLocation("P-04");
        var bay = _app.AddLocation("R-01", YardLocationType.RepairBay);
        var mechanic = _app.AddMechanic("Priya Singh");
        await _app.Yard.CheckInAsync(new CheckInCommand(trailer.Id, spot.Id, null));
        Assert.True(trailer.IsAvailable);

        // 4-6. Inspection finds a damaged tire -> work order opened -> trailer unavailable.
        _app.Time.Advance(TimeSpan.FromMinutes(20));
        var outcome = await _app.Inspections.RecordAsync(new RecordInspectionCommand(trailer.Id, InspectionType.Arrival,
            TestHarness.Checklist(
                (TrailerComponent.Tires, false, "Sidewall bulge, axle 2"),
                (TrailerComponent.Brakes, true, null)),
            null));

        var workOrder = Assert.Single(outcome.WorkOrdersCreated);
        Assert.Equal(WorkOrderPriority.Critical, workOrder.Priority);
        Assert.Equal(WorkOrderType.TireService, workOrder.Type);
        Assert.Same(outcome.Inspection, workOrder.SourceInspection);
        Assert.True(outcome.TrailerTakenOutOfService);
        Assert.False(trailer.IsAvailable);

        // The yard refuses to dispatch it, but it can now go into a repair bay.
        await Assert.ThrowsAsync<DomainException>(() => _app.Yard.CheckOutAsync(trailer.Id));
        await _app.Yard.AssignLocationAsync(trailer.Id, bay.Id);

        // 7. A mechanic completes the repair.
        await _app.Workshop.AssignAsync(workOrder.Id, mechanic.Id);
        await _app.Workshop.StartAsync(workOrder.Id);
        _app.Time.Advance(TimeSpan.FromHours(2));
        await _app.Workshop.CompleteAsync(workOrder.Id, "Replaced tire, torqued to spec", 1.25m);

        // 8. The trailer is available again and can be dispatched.
        Assert.Equal(ServiceStatus.InService, trailer.ServiceStatus);
        Assert.True(trailer.IsAvailable);
        await _app.Yard.CheckOutAsync(trailer.Id);
        Assert.False(trailer.IsInYard);
    }

    [Fact]
    public async Task PassedInspection_OpensNoWorkOrders()
    {
        var trailer = await TrailerInYardAsync();

        var outcome = await _app.Inspections.RecordAsync(new RecordInspectionCommand(trailer.Id, InspectionType.YardCheck,
            TestHarness.Checklist((TrailerComponent.Tires, true, null), (TrailerComponent.Lights, true, null)), null));

        Assert.True(outcome.Inspection.Passed);
        Assert.Empty(outcome.WorkOrdersCreated);
        Assert.Empty(_app.Store.WorkOrders);
        Assert.Equal(ServiceStatus.InService, trailer.ServiceStatus);
    }

    [Fact]
    public async Task MinorDefect_OpensWorkOrder_ButTrailerStaysInService()
    {
        var trailer = await TrailerInYardAsync();

        var outcome = await _app.Inspections.RecordAsync(new RecordInspectionCommand(trailer.Id, InspectionType.YardCheck,
            TestHarness.Checklist((TrailerComponent.Doors, false, "Torn seal")), null));

        Assert.Equal(WorkOrderPriority.Medium, Assert.Single(outcome.WorkOrdersCreated).Priority);
        Assert.False(outcome.TrailerTakenOutOfService);
        Assert.True(trailer.IsAvailable);
    }

    [Fact]
    public async Task SeveralDefects_OpenOneWorkOrderEach_InASingleSave()
    {
        var trailer = await TrailerInYardAsync();
        var savesBefore = _app.Store.SaveCount;

        var outcome = await _app.Inspections.RecordAsync(new RecordInspectionCommand(trailer.Id, InspectionType.Arrival,
            TestHarness.Checklist(
                (TrailerComponent.Brakes, false, "Pads worn"),
                (TrailerComponent.Lights, false, "Marker out"),
                (TrailerComponent.MudFlaps, false, "Missing")),
            null));

        Assert.Equal(3, outcome.WorkOrdersCreated.Count);
        Assert.Equal(savesBefore + 1, _app.Store.SaveCount); // one transaction for everything
        Assert.Equal(3, outcome.WorkOrdersCreated.Select(w => w.Number).Distinct().Count());
    }

    [Fact]
    public async Task TrailerReturnsToService_OnlyWhenTheLastBlockingWorkOrderIsClosed()
    {
        var trailer = await TrailerInYardAsync();
        var mechanic = _app.AddMechanic();
        var outcome = await _app.Inspections.RecordAsync(new RecordInspectionCommand(trailer.Id, InspectionType.Arrival,
            TestHarness.Checklist((TrailerComponent.Brakes, false, "Pads worn"), (TrailerComponent.Lights, false, "Out")), null));
        var brakes = outcome.WorkOrdersCreated[0];
        var lights = outcome.WorkOrdersCreated[1];

        await CompleteAsync(brakes.Id, mechanic.Id);
        Assert.Equal(ServiceStatus.OutOfService, trailer.ServiceStatus); // lights still open

        await CompleteAsync(lights.Id, mechanic.Id);
        Assert.Equal(ServiceStatus.InService, trailer.ServiceStatus);
    }

    [Fact]
    public async Task CancellingTheBlockingWorkOrder_AlsoReturnsTrailerToService()
    {
        var trailer = await TrailerInYardAsync();
        var workOrder = await _app.Workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(
            trailer.Id, WorkOrderType.Repair, WorkOrderPriority.High, "Suspected air leak", null));
        Assert.Equal(ServiceStatus.OutOfService, trailer.ServiceStatus);

        await _app.Workshop.CancelAsync(workOrder.Id, "False alarm, no leak found");

        Assert.Equal(ServiceStatus.InService, trailer.ServiceStatus);
        Assert.Equal(WorkOrderStatus.Cancelled, workOrder.Status);
    }

    [Fact]
    public async Task ClosingAMinorWorkOrder_DoesNotReleaseATrailerBlockedByAnotherOne()
    {
        var trailer = await TrailerInYardAsync();
        var mechanic = _app.AddMechanic();
        await _app.Workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(
            trailer.Id, WorkOrderType.Repair, WorkOrderPriority.Critical, "Brakes", null));
        var minor = await _app.Workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(
            trailer.Id, WorkOrderType.Repair, WorkOrderPriority.Low, "Mud flap", null));

        await CompleteAsync(minor.Id, mechanic.Id);

        Assert.Equal(ServiceStatus.OutOfService, trailer.ServiceStatus);
    }

    private async Task<Trailer> TrailerInYardAsync()
    {
        var trailer = _app.AddTrailer();
        await _app.Yard.CheckInAsync(new CheckInCommand(trailer.Id, null, null));
        return trailer;
    }

    private async Task CompleteAsync(int workOrderId, int mechanicId)
    {
        await _app.Workshop.AssignAsync(workOrderId, mechanicId);
        await _app.Workshop.StartAsync(workOrderId);
        await _app.Workshop.CompleteAsync(workOrderId, "Fixed", 1);
    }
}
