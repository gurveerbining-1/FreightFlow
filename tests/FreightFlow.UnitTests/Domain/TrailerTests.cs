using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;

namespace FreightFlow.UnitTests.Domain;

// Pure domain tests: just objects and rules, no services, no fakes.
// Naming convention: Method_Scenario_ExpectedResult.
public class TrailerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);

    private static Trailer NewTrailer() => new("trl-100", "on-1234", TrailerType.DryVan, "Acme");

    [Fact]
    public void Constructor_NormalizesNumbers_AndStartsInServiceOffSite()
    {
        var trailer = NewTrailer();

        Assert.Equal("TRL-100", trailer.TrailerNumber);
        Assert.Equal("ON-1234", trailer.LicensePlate);
        Assert.Equal(ServiceStatus.InService, trailer.ServiceStatus);
        Assert.False(trailer.IsInYard);
    }

    [Fact]
    public void Constructor_WithoutTrailerNumber_Throws()
    {
        Assert.Throws<DomainException>(() => new Trailer(" ", "ON-1", TrailerType.DryVan, "Acme"));
    }

    [Fact]
    public void CheckIn_WhenAlreadyInYard_IsRejected()
    {
        var trailer = NewTrailer();
        trailer.CheckIn(Now, "gate");

        var ex = Assert.Throws<DomainException>(() => trailer.CheckIn(Now.AddHours(1), "gate"));

        Assert.Contains("already checked in", ex.Message);
        Assert.Single(trailer.Visits);
    }

    [Fact]
    public void CheckIn_ToRepairBay_WhenTrailerIsInService_IsRejected()
    {
        var trailer = NewTrailer();
        var bay = new YardLocation("R-01", YardLocationType.RepairBay);

        Assert.Throws<DomainException>(() => trailer.CheckIn(Now, "gate", bay));
        Assert.False(trailer.IsInYard);
    }

    [Fact]
    public void CheckIn_ToClosedLocation_IsRejected()
    {
        var trailer = NewTrailer();
        var spot = new YardLocation("P-01", YardLocationType.ParkingSpot);
        spot.Close();

        Assert.Throws<DomainException>(() => trailer.CheckIn(Now, "gate", spot));
    }

    [Fact]
    public void CheckOut_WhenOutOfService_IsRejected()
    {
        var trailer = NewTrailer();
        trailer.CheckIn(Now, "gate");
        trailer.MarkOutOfService("WO-1: brakes");

        var ex = Assert.Throws<DomainException>(() => trailer.CheckOut(Now.AddHours(2), "gate"));

        Assert.Contains("out of service", ex.Message);
        Assert.True(trailer.IsInYard);
    }

    [Fact]
    public void CheckOut_WhenInService_ClosesTheVisit()
    {
        var trailer = NewTrailer();
        trailer.CheckIn(Now, "gate");

        trailer.CheckOut(Now.AddHours(3), "gate-out");

        Assert.False(trailer.IsInYard);
        var visit = Assert.Single(trailer.Visits);
        Assert.Equal(Now.AddHours(3), visit.DepartedAt);
        Assert.Equal(TimeSpan.FromHours(3), visit.DwellTime(Now.AddDays(5)));
    }

    [Fact]
    public void CheckOut_BeforeArrivalTime_IsRejected()
    {
        var trailer = NewTrailer();
        trailer.CheckIn(Now, "gate");

        Assert.Throws<DomainException>(() => trailer.CheckOut(Now.AddMinutes(-5), "gate"));
    }

    [Fact]
    public void CheckOut_WhenNotInYard_IsRejected()
    {
        Assert.Throws<DomainException>(() => NewTrailer().CheckOut(Now, "gate"));
    }

    [Fact]
    public void RecordInspection_WhenNotInYard_IsRejected()
    {
        var trailer = NewTrailer();

        Assert.Throws<DomainException>(() => trailer.RecordInspection(InspectionType.YardCheck, Now, "inspector",
            [new InspectionItem(TrailerComponent.Tires, passed: true)]));
    }

    [Fact]
    public void RecordInspection_WithDuplicateComponent_IsRejected()
    {
        var trailer = NewTrailer();
        trailer.CheckIn(Now, "gate");

        Assert.Throws<DomainException>(() => trailer.RecordInspection(InspectionType.YardCheck, Now, "inspector",
        [
            new InspectionItem(TrailerComponent.Tires, passed: true),
            new InspectionItem(TrailerComponent.Tires, passed: false, "flat")
        ]));
    }

    [Fact]
    public void RecordInspection_WithNoItems_IsRejected()
    {
        var trailer = NewTrailer();
        trailer.CheckIn(Now, "gate");

        Assert.Throws<DomainException>(() => trailer.RecordInspection(InspectionType.YardCheck, Now, "inspector", []));
    }

    [Fact]
    public void InspectionItem_FailedWithoutDescription_IsRejected()
    {
        Assert.Throws<DomainException>(() => new InspectionItem(TrailerComponent.Brakes, passed: false, notes: "  "));
    }

    [Fact]
    public void RecordInspection_ReportsFailedItems()
    {
        var trailer = NewTrailer();
        trailer.CheckIn(Now, "gate");

        var inspection = trailer.RecordInspection(InspectionType.Arrival, Now, "inspector",
        [
            new InspectionItem(TrailerComponent.Tires, passed: false, "bulge"),
            new InspectionItem(TrailerComponent.Lights, passed: true)
        ]);

        Assert.False(inspection.Passed);
        Assert.Equal(TrailerComponent.Tires, Assert.Single(inspection.FailedItems).Component);
    }

    [Theory]
    [InlineData(null, true)]   // never serviced
    [InlineData(10, false)]
    [InlineData(89, false)]
    [InlineData(90, true)]     // exactly at the interval
    [InlineData(200, true)]
    public void IsPreventiveMaintenanceDue_FollowsThe90DayPolicy(int? daysSinceLastPm, bool expectedDue)
    {
        var trailer = NewTrailer();
        if (daysSinceLastPm is int days)
        {
            trailer.RecordPreventiveMaintenance(Now.AddDays(-days));
        }

        Assert.Equal(expectedDue, trailer.IsPreventiveMaintenanceDue(Now));
    }

    [Fact]
    public void MarkOutOfService_Twice_KeepsTheOriginalReason()
    {
        var trailer = NewTrailer();
        trailer.MarkOutOfService("WO-1: brakes");
        trailer.MarkOutOfService("WO-2: lights");

        Assert.Equal("WO-1: brakes", trailer.OutOfServiceReason);

        trailer.ReturnToService();
        Assert.Equal(ServiceStatus.InService, trailer.ServiceStatus);
        Assert.Null(trailer.OutOfServiceReason);
    }
}
