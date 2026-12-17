using FreightFlow.Application.Abstractions;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using Microsoft.EntityFrameworkCore;

namespace FreightFlow.Infrastructure.Persistence.Repositories;

internal sealed class YardLocationRepository(FreightFlowDbContext db) : IYardLocationRepository
{
    public async Task<YardLocation?> GetByIdAsync(int id, CancellationToken ct = default) =>
        await db.YardLocations.FindAsync([id], ct); // FindAsync checks the change tracker before querying

    public async Task<IReadOnlyList<YardLocation>> ListAsync(bool includeClosed = false, CancellationToken ct = default) =>
        await db.YardLocations
            .Where(l => includeClosed || l.IsActive)
            .OrderBy(l => l.Code)
            .ToListAsync(ct);

    public void Add(YardLocation location) => db.YardLocations.Add(location);
}

internal sealed class MechanicRepository(FreightFlowDbContext db) : IMechanicRepository
{
    public async Task<Mechanic?> GetByIdAsync(int id, CancellationToken ct = default) =>
        await db.Mechanics.FindAsync([id], ct);

    public async Task<IReadOnlyList<Mechanic>> ListAsync(bool activeOnly = false, CancellationToken ct = default) =>
        await db.Mechanics
            .Where(m => !activeOnly || m.IsActive)
            .OrderBy(m => m.FullName)
            .ToListAsync(ct);

    public Task<bool> EmployeeNumberExistsAsync(string employeeNumber, CancellationToken ct = default) =>
        db.Mechanics.AnyAsync(m => m.EmployeeNumber == employeeNumber, ct);

    public void Add(Mechanic mechanic) => db.Mechanics.Add(mechanic);
}
