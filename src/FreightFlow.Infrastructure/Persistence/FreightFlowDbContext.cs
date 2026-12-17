using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using Microsoft.EntityFrameworkCore;

namespace FreightFlow.Infrastructure.Persistence;

/// <summary>
/// The EF Core DbContext: a session with the database.
/// - Each DbSet is a table you can query with LINQ.
/// - It tracks every entity it loads; SaveChangesAsync() turns the changes into INSERT/UPDATE/DELETE
///   statements and runs them in a single transaction.
/// - It is registered as Scoped, so each HTTP request gets its own instance.
/// </summary>
public class FreightFlowDbContext(DbContextOptions<FreightFlowDbContext> options) : DbContext(options)
{
    public const string WorkOrderNumberSequence = "work_order_number_seq";

    public DbSet<Trailer> Trailers => Set<Trailer>();
    public DbSet<YardVisit> YardVisits => Set<YardVisit>();
    public DbSet<YardLocation> YardLocations => Set<YardLocation>();
    public DbSet<Inspection> Inspections => Set<Inspection>();
    public DbSet<InspectionItem> InspectionItems => Set<InspectionItem>();
    public DbSet<Mechanic> Mechanics => Set<Mechanic>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<WorkOrderHistoryEntry> WorkOrderHistory => Set<WorkOrderHistoryEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // A PostgreSQL sequence produces WO-1001, WO-1002... safely even with many concurrent users.
        modelBuilder.HasSequence<long>(WorkOrderNumberSequence).StartsAt(1001);

        // Picks up every IEntityTypeConfiguration<T> class in this assembly (see Configurations/).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FreightFlowDbContext).Assembly);

        // Must run last: renames columns/keys/indexes to PostgreSQL-style snake_case.
        SnakeCaseNaming.Apply(modelBuilder);
    }
}
