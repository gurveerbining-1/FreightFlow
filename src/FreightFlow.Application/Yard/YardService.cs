using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Common;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Yard;
using Microsoft.Extensions.Logging;

namespace FreightFlow.Application.Yard;

public sealed record CheckInCommand(int TrailerId, int? YardLocationId, string? Notes);

public sealed record YardSlot(YardLocation Location, Trailer? Occupant);

public sealed record YardBoard(IReadOnlyList<YardSlot> Slots, IReadOnlyList<Trailer> UnassignedTrailers);

public interface IYardService
{
    Task<YardVisit> CheckInAsync(CheckInCommand command, CancellationToken ct = default);
    Task AssignLocationAsync(int trailerId, int yardLocationId, CancellationToken ct = default);
    Task CheckOutAsync(int trailerId, CancellationToken ct = default);
    Task<YardBoard> GetYardBoardAsync(CancellationToken ct = default);
    Task<IReadOnlyList<YardLocation>> ListFreeLocationsAsync(CancellationToken ct = default);
}

public sealed class YardService(
    ITrailerRepository trailers,
    IYardLocationRepository locations,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    ICurrentUser currentUser,
    ILogger<YardService> logger) : IYardService
{
    public async Task<YardVisit> CheckInAsync(CheckInCommand command, CancellationToken ct = default)
    {
        var trailer = await LoadTrailerAsync(command.TrailerId, ct);
        var location = command.YardLocationId is int locationId
            ? await LoadFreeLocationAsync(locationId, trailer, ct)
            : null;

        var visit = trailer.CheckIn(time.GetUtcNow(), currentUser.Name, location, command.Notes);
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation("Trailer {TrailerNumber} checked in to {Location} by {User}",
            trailer.TrailerNumber, location?.Code ?? "(no location yet)", currentUser.Name);
        return visit;
    }

    public async Task AssignLocationAsync(int trailerId, int yardLocationId, CancellationToken ct = default)
    {
        var trailer = await LoadTrailerAsync(trailerId, ct);
        var location = await LoadFreeLocationAsync(yardLocationId, trailer, ct);

        trailer.AssignLocation(location);
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation("Trailer {TrailerNumber} moved to {Location}", trailer.TrailerNumber, location.Code);
    }

    public async Task CheckOutAsync(int trailerId, CancellationToken ct = default)
    {
        var trailer = await LoadTrailerAsync(trailerId, ct);

        trailer.CheckOut(time.GetUtcNow(), currentUser.Name); // throws if out of service
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation("Trailer {TrailerNumber} checked out by {User}", trailer.TrailerNumber, currentUser.Name);
    }

    public async Task<YardBoard> GetYardBoardAsync(CancellationToken ct = default)
    {
        var allLocations = await locations.ListAsync(includeClosed: false, ct);
        var inYard = await trailers.SearchAsync(new TrailerSearchCriteria(Availability: TrailerAvailability.InYard), ct);

        var byLocation = inYard
            .Where(t => t.CurrentVisit?.YardLocationId is not null)
            .ToDictionary(t => t.CurrentVisit!.YardLocationId!.Value);

        var slots = allLocations
            .OrderBy(l => l.Type).ThenBy(l => l.Code)
            .Select(l => new YardSlot(l, byLocation.GetValueOrDefault(l.Id)))
            .ToList();

        var unassigned = inYard.Where(t => t.CurrentVisit!.YardLocationId is null).ToList();
        return new YardBoard(slots, unassigned);
    }

    public async Task<IReadOnlyList<YardLocation>> ListFreeLocationsAsync(CancellationToken ct = default)
    {
        var board = await GetYardBoardAsync(ct);
        return board.Slots.Where(s => s.Occupant is null).Select(s => s.Location).ToList();
    }

    private async Task<Trailer> LoadTrailerAsync(int id, CancellationToken ct) =>
        await trailers.GetByIdAsync(id, ct) ?? throw new NotFoundException(nameof(Trailer), id);

    /// <summary>Rule: one trailer per location. Needs a query, so it lives in the service rather than the entity.</summary>
    private async Task<YardLocation> LoadFreeLocationAsync(int locationId, Trailer trailer, CancellationToken ct)
    {
        var location = await locations.GetByIdAsync(locationId, ct)
            ?? throw new NotFoundException(nameof(YardLocation), locationId);

        var occupant = await trailers.GetOccupantAsync(locationId, ct);
        if (occupant is not null && occupant.Id != trailer.Id)
        {
            throw new DomainException($"Location {location.Code} is occupied by trailer {occupant.TrailerNumber}.");
        }

        return location;
    }
}
