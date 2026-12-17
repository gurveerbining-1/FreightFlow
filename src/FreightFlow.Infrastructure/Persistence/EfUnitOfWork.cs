using FreightFlow.Application.Abstractions;
using FreightFlow.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FreightFlow.Infrastructure.Persistence;

/// <summary>
/// Saves all pending changes in one transaction, and translates database constraint violations
/// into friendly business errors. This is the safety net for race conditions: the C# checks run first,
/// but if two requests slip past them at the same time, the unique index in PostgreSQL still wins.
/// </summary>
internal sealed class EfUnitOfWork(FreightFlowDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            throw new DomainException(pg.ConstraintName switch
            {
                "ux_yard_visits_one_active_per_trailer" => "This trailer was just checked in by someone else.",
                "ux_yard_visits_one_trailer_per_location" => "That yard location was just taken by another trailer.",
                "ux_trailers_trailer_number" => "A trailer with that number is already registered.",
                "ux_mechanics_employee_number" => "That employee number is already in use.",
                _ => "The change conflicts with existing data. Refresh the page and try again."
            });
        }
    }
}
