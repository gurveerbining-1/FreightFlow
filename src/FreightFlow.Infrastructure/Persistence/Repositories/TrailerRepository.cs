using FreightFlow.Application.Abstractions;
using FreightFlow.Domain.Yard;
using Microsoft.EntityFrameworkCore;

namespace FreightFlow.Infrastructure.Persistence.Repositories;

internal sealed class TrailerRepository(FreightFlowDbContext db) : ITrailerRepository
{
    public Task<Trailer?> GetByIdAsync(int id, CancellationToken ct = default) =>
        db.Trailers
            .Include(t => t.Visits).ThenInclude(v => v.YardLocation)
            .Include(t => t.Inspections).ThenInclude(i => i.Items)
            .AsSplitQuery() // two collections: avoid one huge JOIN that multiplies rows
            .SingleOrDefaultAsync(t => t.Id == id, ct);

    public Task<bool> TrailerNumberExistsAsync(string trailerNumber, CancellationToken ct = default) =>
        db.Trailers.AnyAsync(t => t.TrailerNumber == trailerNumber, ct);

    public async Task<IReadOnlyList<Trailer>> SearchAsync(TrailerSearchCriteria criteria, CancellationToken ct = default)
    {
        // Filtered Include: only load the ACTIVE visit (and its location), not years of history.
        IQueryable<Trailer> query = db.Trailers
            .Include(t => t.Visits.Where(v => v.DepartedAt == null))
            .ThenInclude(v => v.YardLocation);

        if (!string.IsNullOrWhiteSpace(criteria.Text))
        {
            var pattern = $"%{criteria.Text.Trim()}%";
            // ILIKE = case-insensitive LIKE (PostgreSQL-specific, exposed by the Npgsql provider).
            query = query.Where(t =>
                EF.Functions.ILike(t.TrailerNumber, pattern) ||
                EF.Functions.ILike(t.LicensePlate, pattern) ||
                EF.Functions.ILike(t.Carrier, pattern));
        }

        if (criteria.Type is { } type)
        {
            query = query.Where(t => t.Type == type);
        }

        // Each branch becomes an EXISTS (...) sub-query on yard_visits.
        query = criteria.Availability switch
        {
            TrailerAvailability.InYard => query.Where(t => t.Visits.Any(v => v.DepartedAt == null)),
            TrailerAvailability.OffSite => query.Where(t => !t.Visits.Any(v => v.DepartedAt == null)),
            TrailerAvailability.Available => query.Where(t =>
                t.ServiceStatus == ServiceStatus.InService && t.Visits.Any(v => v.DepartedAt == null)),
            TrailerAvailability.OutOfService => query.Where(t => t.ServiceStatus == ServiceStatus.OutOfService),
            _ => query
        };

        return await query.OrderBy(t => t.TrailerNumber).ToListAsync(ct);
    }

    public Task<Trailer?> GetOccupantAsync(int yardLocationId, CancellationToken ct = default) =>
        db.Trailers
            .Include(t => t.Visits.Where(v => v.DepartedAt == null))
            .FirstOrDefaultAsync(t => t.Visits.Any(v => v.DepartedAt == null && v.YardLocationId == yardLocationId), ct);

    public void Add(Trailer trailer) => db.Trailers.Add(trailer);
}
