using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;

namespace FreightFlow.UnitTests.Domain;

public class WorkOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);

    private static WorkOrder NewWorkOrder(WorkOrderPriority priority = WorkOrderPriority.Medium) =>
        new("WO-1001", new Trailer("TRL-1", "ON-1", TrailerType.DryVan, "Acme"),
            WorkOrderType.Repair, priority, "Fix door", null, Now, "supervisor");

    private static Mechanic NewMechanic(string name = "Pat") => new(name, "EMP-" + name);

    [Fact]
    public void NewWorkOrder_IsOpen_AndRecordsCreationInHistory()
    {
        var workOrder = NewWorkOrder();

        Assert.Equal(WorkOrderStatus.Open, workOrder.Status);
        Assert.True(workOrder.IsOpen);
        var entry = Assert.Single(workOrder.History);
        Assert.Null(entry.FromStatus);
        Assert.Equal(WorkOrderStatus.Open, entry.ToStatus);
    }

    [Fact]
    public void FullLifecycle_RecordsEveryTransitionInOrder()
    {
        var workOrder = NewWorkOrder();

        workOrder.AssignTo(NewMechanic(), Now.AddMinutes(5), "supervisor");
        workOrder.Start(Now.AddMinutes(30), "pat");
        workOrder.Complete(Now.AddHours(2), "pat", "Replaced hinge", 1.5m);

        Assert.Equal(WorkOrderStatus.Completed, workOrder.Status);
        Assert.False(workOrder.IsOpen);
        Assert.Equal(1.5m, workOrder.LaborHours);
        Assert.Equal(Now.AddHours(2), workOrder.ClosedAt);
        Assert.Equal(
            new[] { WorkOrderStatus.Open, WorkOrderStatus.Assigned, WorkOrderStatus.InProgress, WorkOrderStatus.Completed },
            workOrder.History.Select(h => h.ToStatus).ToArray());
    }

    [Fact]
    public void Start_WithoutAMechanic_IsRejected()
    {
        var ex = Assert.Throws<DomainException>(() => NewWorkOrder().Start(Now, "someone"));
        Assert.Contains("cannot go from Open to InProgress", ex.Message);
    }

    [Fact]
    public void Complete_BeforeWorkHasStarted_IsRejected()
    {
        var workOrder = NewWorkOrder();
        workOrder.AssignTo(NewMechanic(), Now, "supervisor");

        Assert.Throws<DomainException>(() => workOrder.Complete(Now, "pat", "done", 1));
    }

    [Fact]
    public void Complete_WithoutResolutionNotes_IsRejected()
    {
        var workOrder = StartedWorkOrder();

        Assert.Throws<DomainException>(() => workOrder.Complete(Now, "pat", "", 1));
        Assert.Equal(WorkOrderStatus.InProgress, workOrder.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(200.5)]
    public void Complete_WithImpossibleLaborHours_IsRejected(double hours)
    {
        var workOrder = StartedWorkOrder();

        Assert.Throws<DomainException>(() => workOrder.Complete(Now, "pat", "done", (decimal)hours));
    }

    [Fact]
    public void CompletedWorkOrder_CannotBeCancelled()
    {
        var workOrder = StartedWorkOrder();
        workOrder.Complete(Now, "pat", "done", 1);

        Assert.Throws<DomainException>(() => workOrder.Cancel(Now, "supervisor", "changed my mind"));
    }

    [Fact]
    public void Cancel_RequiresAReason()
    {
        Assert.Throws<DomainException>(() => NewWorkOrder().Cancel(Now, "supervisor", " "));
    }

    [Fact]
    public void AssignTo_InactiveMechanic_IsRejected()
    {
        var mechanic = NewMechanic();
        mechanic.Deactivate();

        Assert.Throws<DomainException>(() => NewWorkOrder().AssignTo(mechanic, Now, "supervisor"));
    }

    [Fact]
    public void Reassigning_RecordsWhoItMovedFromAndTo()
    {
        var workOrder = NewWorkOrder();
        workOrder.AssignTo(NewMechanic("Ana"), Now, "supervisor");
        workOrder.AssignTo(NewMechanic("Ben"), Now.AddMinutes(1), "supervisor");

        Assert.Equal("Reassigned from Ana to Ben", workOrder.History.Last().Details);
        Assert.Equal("Ben", workOrder.AssignedMechanic!.FullName);
    }

    [Theory]
    [InlineData(WorkOrderPriority.Low, false)]
    [InlineData(WorkOrderPriority.Medium, false)]
    [InlineData(WorkOrderPriority.High, true)]
    [InlineData(WorkOrderPriority.Critical, true)]
    public void OnlyHighAndCriticalWork_TakesTheTrailerOutOfService(WorkOrderPriority priority, bool expected)
    {
        Assert.Equal(expected, NewWorkOrder(priority).TakesTrailerOutOfService);
    }

    [Theory]
    [InlineData(TrailerComponent.Brakes, WorkOrderPriority.Critical)]
    [InlineData(TrailerComponent.Tires, WorkOrderPriority.Critical)]
    [InlineData(TrailerComponent.Lights, WorkOrderPriority.High)]
    [InlineData(TrailerComponent.Doors, WorkOrderPriority.Medium)]
    [InlineData(TrailerComponent.MudFlaps, WorkOrderPriority.Low)]
    public void MaintenancePolicy_RanksDefectsBySafetyImpact(TrailerComponent component, WorkOrderPriority expected)
    {
        Assert.Equal(expected, MaintenancePolicy.PriorityForDefect(component));
    }

    private static WorkOrder StartedWorkOrder()
    {
        var workOrder = NewWorkOrder();
        workOrder.AssignTo(NewMechanic(), Now, "supervisor");
        workOrder.Start(Now, "pat");
        return workOrder;
    }
}
