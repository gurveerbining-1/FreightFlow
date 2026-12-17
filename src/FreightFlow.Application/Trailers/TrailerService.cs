using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Common;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Yard;
using Microsoft.Extensions.Logging;

namespace FreightFlow.Application.Trailers;

public sealed record RegisterTrailerCommand(string TrailerNumber, string LicensePlate, TrailerType Type, string Carrier);

public interface ITrailerService
{
    Task<Trailer> RegisterAsync(RegisterTrailerCommand command, CancellationToken ct = default);
    Task<Trailer> GetAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<Trailer>> SearchAsync(TrailerSearchCriteria criteria, CancellationToken ct = default);
}

// A "primary constructor" (C# 12): the parameters are the class's dependencies,
// supplied by the DI container when a page asks for an ITrailerService.
public sealed class TrailerService(
    ITrailerRepository trailers,
    IUnitOfWork unitOfWork,
    ILogger<TrailerService> logger) : ITrailerService
{
    public async Task<Trailer> RegisterAsync(RegisterTrailerCommand command, CancellationToken ct = default)
    {
        // Rule: trailer numbers are unique. Checked here for a friendly message,
        // and ALSO enforced by a unique index in PostgreSQL in case two users race.
        if (await trailers.TrailerNumberExistsAsync(command.TrailerNumber.Trim().ToUpperInvariant(), ct))
        {
            throw new DomainException($"A trailer with number {command.TrailerNumber.ToUpperInvariant()} is already registered.");
        }

        var trailer = new Trailer(command.TrailerNumber, command.LicensePlate, command.Type, command.Carrier);
        trailers.Add(trailer);
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation("Registered trailer {TrailerNumber} ({TrailerType}) for {Carrier}",
            trailer.TrailerNumber, trailer.Type, trailer.Carrier);
        return trailer;
    }

    public async Task<Trailer> GetAsync(int id, CancellationToken ct = default) =>
        await trailers.GetByIdAsync(id, ct) ?? throw new NotFoundException(nameof(Trailer), id);

    public Task<IReadOnlyList<Trailer>> SearchAsync(TrailerSearchCriteria criteria, CancellationToken ct = default) =>
        trailers.SearchAsync(criteria, ct);
}
