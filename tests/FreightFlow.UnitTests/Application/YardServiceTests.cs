using FreightFlow.Application.Common;
using FreightFlow.Application.Trailers;
using FreightFlow.Application.Workshop;
using FreightFlow.Application.Yard;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using FreightFlow.UnitTests.Fakes;

namespace FreightFlow.UnitTests.Application;

// Service tests: the real services, wired to in-memory fakes. Pattern: Arrange / Act / Assert.
public class YardServiceTests
{
    private readonly TestHarness _app = new();

    [Fact]
    public async Task CheckIn_AssignsLocation_RecordsWhoAndWhen_AndSaves()
    {
        var trailer = _app.AddTrailer();
        var spot = _app.AddLocation("P-07");
        var savesBefore = _app.Store.SaveCount;

        var visit = await _app.Yard.CheckInAsync(new CheckInCommand(trailer.Id, spot.Id, "seal 4471"));

        Assert.True(trailer.IsInYard);
        Assert.Equal(spot.Id, visit.YardLocationId);
        Assert.Equal(TestHarness.Start, visit.ArrivedAt);
        Assert.Equal(_app.User.Name, visit.CheckedInBy);
        Assert.Equal(savesBefore + 1, _app.Store.SaveCount);
    }

    [Fact]
    public async Task CheckIn_ToOccupiedLocation_IsRejected_AndNothingIsSaved()
    {
        var spot = _app.AddLocation("P-01");
        var first = _app.AddTrailer("TRL-0001");
        var second = _app.AddTrailer("TRL-0002");
        await _app.Yard.CheckInAsync(new CheckInCommand(first.Id, spot.Id, null));
        var savesBefore = _app.Store.SaveCount;

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            _app.Yard.CheckInAsync(new CheckInCommand(second.Id, spot.Id, null)));

        Assert.Contains("occupied by trailer TRL-0001", ex.Message);
        Assert.False(second.IsInYard);
        Assert.Equal(savesBefore, _app.Store.SaveCount);
    }

    [Fact]
    public async Task CheckIn_SameTrailerTwice_IsRejected()
    {
        var trailer = _app.AddTrailer();
        await _app.Yard.CheckInAsync(new CheckInCommand(trailer.Id, null, null));

        await Assert.ThrowsAsync<DomainException>(() => _app.Yard.CheckInAsync(new CheckInCommand(trailer.Id, null, null)));
    }

    [Fact]
    public async Task CheckIn_UnknownTrailer_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Yard.CheckInAsync(new CheckInCommand(999, null, null)));
    }

    [Fact]
    public async Task AssignLocation_MovesTrailer_AndFreesTheOldSpot()
    {
        var trailer = _app.AddTrailer();
        var from = _app.AddLocation("P-01");
        var to = _app.AddLocation("D-01", YardLocationType.DockDoor);
        await _app.Yard.CheckInAsync(new CheckInCommand(trailer.Id, from.Id, null));

        await _app.Yard.AssignLocationAsync(trailer.Id, to.Id);

        var free = await _app.Yard.ListFreeLocationsAsync();
        Assert.Contains(free, l => l.Code == "P-01");
        Assert.DoesNotContain(free, l => l.Code == "D-01");
    }

    [Fact]
    public async Task YardBoard_ShowsOccupants_AndTrailersWaitingForASpot()
    {
        var parked = _app.AddTrailer("TRL-0001");
        var waiting = _app.AddTrailer("TRL-0002");
        var spot = _app.AddLocation("P-01");
        _app.AddLocation("P-02");
        await _app.Yard.CheckInAsync(new CheckInCommand(parked.Id, spot.Id, null));
        await _app.Yard.CheckInAsync(new CheckInCommand(waiting.Id, null, null));

        var board = await _app.Yard.GetYardBoardAsync();

        Assert.Equal(2, board.Slots.Count);
        Assert.Equal("TRL-0001", board.Slots.Single(s => s.Location.Code == "P-01").Occupant?.TrailerNumber);
        Assert.Null(board.Slots.Single(s => s.Location.Code == "P-02").Occupant);
        Assert.Equal("TRL-0002", Assert.Single(board.UnassignedTrailers).TrailerNumber);
    }

    [Fact]
    public async Task CheckOut_TrailerWithCriticalWorkOrder_IsRejected()
    {
        var trailer = _app.AddTrailer();
        await _app.Yard.CheckInAsync(new CheckInCommand(trailer.Id, null, null));
        await _app.Workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(
            trailer.Id, WorkOrderType.Repair, WorkOrderPriority.Critical, "Air leak", null));

        await Assert.ThrowsAsync<DomainException>(() => _app.Yard.CheckOutAsync(trailer.Id));
        Assert.True(trailer.IsInYard);
    }

    [Fact]
    public async Task RegisterTrailer_WithDuplicateNumber_IsRejected()
    {
        _app.AddTrailer("TRL-0042");

        await Assert.ThrowsAsync<DomainException>(() => _app.Trailers.RegisterAsync(
            new RegisterTrailerCommand("trl-0042", "ON-X", TrailerType.Flatbed, "Other")));
    }
}
