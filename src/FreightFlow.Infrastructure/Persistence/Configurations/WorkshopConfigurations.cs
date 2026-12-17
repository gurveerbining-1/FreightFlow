using FreightFlow.Domain.Workshop;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FreightFlow.Infrastructure.Persistence.Configurations;

internal sealed class MechanicConfiguration : IEntityTypeConfiguration<Mechanic>
{
    public void Configure(EntityTypeBuilder<Mechanic> builder)
    {
        builder.ToTable("mechanics");
        builder.HasKey(m => m.Id);

        builder.Property(m => m.FullName).HasMaxLength(100).IsRequired();
        builder.Property(m => m.EmployeeNumber).HasMaxLength(20).IsRequired();
        builder.HasIndex(m => m.EmployeeNumber).IsUnique().HasDatabaseName("ux_mechanics_employee_number");
        builder.Property(m => m.Specialty).HasMaxLength(100);
    }
}

internal sealed class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> builder)
    {
        builder.ToTable("work_orders", table =>
        {
            // CHECK constraint: the database rejects impossible values even if the C# validation is bypassed.
            table.HasCheckConstraint("ck_work_orders_labor_hours", "labor_hours IS NULL OR (labor_hours > 0 AND labor_hours <= 200)");
        });
        builder.HasKey(w => w.Id);

        builder.Property(w => w.Number).HasMaxLength(20).IsRequired();
        builder.HasIndex(w => w.Number).IsUnique().HasDatabaseName("ux_work_orders_number");

        builder.Property(w => w.Title).HasMaxLength(200).IsRequired();
        builder.Property(w => w.Description).HasMaxLength(2000);
        builder.Property(w => w.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(w => w.ResolutionNotes).HasMaxLength(2000);
        builder.Property(w => w.LaborHours).HasPrecision(6, 2);

        builder.Property(w => w.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(w => w.Status).HasConversion<string>().HasMaxLength(20);
        // Priority stays an INTEGER (EF's default for enums) because it is ordinal: we sort and compare it.
        builder.Property(w => w.Priority).HasConversion<int>();

        builder.HasOne(w => w.Trailer)
            .WithMany()
            .HasForeignKey(w => w.TrailerId)
            .OnDelete(DeleteBehavior.Restrict); // can't delete a trailer that has maintenance records

        builder.HasOne(w => w.AssignedMechanic)
            .WithMany()
            .HasForeignKey(w => w.AssignedMechanicId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(w => w.SourceInspection)
            .WithMany()
            .HasForeignKey(w => w.SourceInspectionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(w => w.History)
            .WithOne(h => h.WorkOrder)
            .HasForeignKey(h => h.WorkOrderId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(w => w.History).HasField("_history").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(w => w.IsOpen);
        builder.Ignore(w => w.TakesTrailerOutOfService);

        builder.HasIndex(w => new { w.Status, w.Priority }).HasDatabaseName("ix_work_orders_status_priority");
        builder.HasIndex(w => w.TrailerId).HasDatabaseName("ix_work_orders_trailer_id");
    }
}

internal sealed class WorkOrderHistoryEntryConfiguration : IEntityTypeConfiguration<WorkOrderHistoryEntry>
{
    public void Configure(EntityTypeBuilder<WorkOrderHistoryEntry> builder)
    {
        builder.ToTable("work_order_history");
        builder.HasKey(h => h.Id);

        builder.Property(h => h.PerformedBy).HasMaxLength(100).IsRequired();
        builder.Property(h => h.Details).HasMaxLength(1000).IsRequired();
        builder.Property(h => h.FromStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.ToStatus).HasConversion<string>().HasMaxLength(20);

        builder.HasIndex(h => new { h.WorkOrderId, h.OccurredAt }).HasDatabaseName("ix_work_order_history_work_order");
    }
}
