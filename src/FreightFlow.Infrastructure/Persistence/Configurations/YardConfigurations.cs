using FreightFlow.Domain.Yard;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FreightFlow.Infrastructure.Persistence.Configurations;

// Fluent API configuration: how each class maps to tables, columns, keys and indexes.
// Keeping this out of the Domain classes (instead of [Attributes]) keeps the domain free of database concerns.

internal sealed class TrailerConfiguration : IEntityTypeConfiguration<Trailer>
{
    public void Configure(EntityTypeBuilder<Trailer> builder)
    {
        builder.ToTable("trailers");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.TrailerNumber).HasMaxLength(20).IsRequired();
        builder.HasIndex(t => t.TrailerNumber).IsUnique().HasDatabaseName("ux_trailers_trailer_number");

        builder.Property(t => t.LicensePlate).HasMaxLength(15).IsRequired();
        builder.Property(t => t.Carrier).HasMaxLength(100).IsRequired();
        builder.Property(t => t.OutOfServiceReason).HasMaxLength(250);

        // Categorical enums are stored as readable text: 'Reefer', 'OutOfService'.
        builder.Property(t => t.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.ServiceStatus).HasConversion<string>().HasMaxLength(20);

        // One trailer -> many visits / inspections. EF writes through the private List fields.
        builder.HasMany(t => t.Visits)
            .WithOne(v => v.Trailer)
            .HasForeignKey(v => v.TrailerId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Visits).HasField("_visits").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(t => t.Inspections)
            .WithOne(i => i.Trailer)
            .HasForeignKey(i => i.TrailerId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Inspections).HasField("_inspections").UsePropertyAccessMode(PropertyAccessMode.Field);

        // Computed in C#, not stored.
        builder.Ignore(t => t.CurrentVisit);
        builder.Ignore(t => t.IsInYard);
        builder.Ignore(t => t.IsAvailable);
    }
}

internal sealed class YardVisitConfiguration : IEntityTypeConfiguration<YardVisit>
{
    public void Configure(EntityTypeBuilder<YardVisit> builder)
    {
        builder.ToTable("yard_visits");
        builder.HasKey(v => v.Id);

        builder.Property(v => v.CheckedInBy).HasMaxLength(100).IsRequired();
        builder.Property(v => v.CheckedOutBy).HasMaxLength(100);
        builder.Property(v => v.Notes).HasMaxLength(500);

        builder.HasOne(v => v.YardLocation)
            .WithMany()
            .HasForeignKey(v => v.YardLocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(v => v.IsActive);

        // Business rules enforced by PostgreSQL itself, using PARTIAL unique indexes.
        // Even if two clerks click "check in" at the same moment, the database refuses the second one.

        // Rule: a trailer can have only ONE active visit (no duplicate check-ins).
        builder.HasIndex(v => v.TrailerId)
            .IsUnique()
            .HasFilter("departed_at IS NULL")
            .HasDatabaseName("ux_yard_visits_one_active_per_trailer");

        // Rule: a location can hold only ONE trailer at a time.
        builder.HasIndex(v => v.YardLocationId)
            .IsUnique()
            .HasFilter("departed_at IS NULL AND yard_location_id IS NOT NULL")
            .HasDatabaseName("ux_yard_visits_one_trailer_per_location");

        // Speeds up "recent movements" and visit history lookups.
        builder.HasIndex(v => new { v.TrailerId, v.ArrivedAt }).HasDatabaseName("ix_yard_visits_trailer_arrived");
    }
}

internal sealed class YardLocationConfiguration : IEntityTypeConfiguration<YardLocation>
{
    public void Configure(EntityTypeBuilder<YardLocation> builder)
    {
        builder.ToTable("yard_locations");
        builder.HasKey(l => l.Id);

        builder.Property(l => l.Code).HasMaxLength(10).IsRequired();
        builder.HasIndex(l => l.Code).IsUnique().HasDatabaseName("ux_yard_locations_code");
        builder.Property(l => l.Type).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class InspectionConfiguration : IEntityTypeConfiguration<Inspection>
{
    public void Configure(EntityTypeBuilder<Inspection> builder)
    {
        builder.ToTable("inspections");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.InspectorName).HasMaxLength(100).IsRequired();
        builder.Property(i => i.Notes).HasMaxLength(1000);

        builder.HasOne(i => i.YardVisit)
            .WithMany()
            .HasForeignKey(i => i.YardVisitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(i => i.Items)
            .WithOne()
            .HasForeignKey(item => item.InspectionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(i => i.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(i => i.Passed);
        builder.Ignore(i => i.FailedItems);

        builder.HasIndex(i => new { i.TrailerId, i.InspectedAt }).HasDatabaseName("ix_inspections_trailer_inspected");
    }
}

internal sealed class InspectionItemConfiguration : IEntityTypeConfiguration<InspectionItem>
{
    public void Configure(EntityTypeBuilder<InspectionItem> builder)
    {
        builder.ToTable("inspection_items");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.Component).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.Notes).HasMaxLength(500);

        // Rule: each component appears once per inspection.
        builder.HasIndex(i => new { i.InspectionId, i.Component })
            .IsUnique()
            .HasDatabaseName("ux_inspection_items_component");
    }
}
