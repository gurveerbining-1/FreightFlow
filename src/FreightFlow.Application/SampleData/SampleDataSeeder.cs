using FreightFlow.Application.Abstractions;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using Microsoft.Extensions.Logging;

namespace FreightFlow.Application.SampleData;

/// <summary>
/// Fills an empty database with a realistic yard so the app is demo-ready on first run.
/// It goes through the domain methods (CheckIn, RecordInspection, AssignTo...) rather than raw INSERTs,
/// so the sample data obeys exactly the same rules as real data.
/// </summary>
public sealed class SampleDataSeeder(
    ITrailerRepository trailers,
    IYardLocationRepository locations,
    IMechanicRepository mechanics,
    IWorkOrderRepository workOrders,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<SampleDataSeeder> logger)
{
    private const string Gate = "Gate - J. Roy";
    private const string Inspector = "Yard - A. Chen";
    private const string Supervisor = "Shop - L. Martin";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if ((await locations.ListAsync(includeClosed: true, ct)).Count > 0)
        {
            return; // already seeded
        }

        var now = time.GetUtcNow();

        // 1. Yard layout and staff (saved first so they get database ids)
        var parking = Enumerable.Range(1, 16).Select(i => new YardLocation($"P-{i:00}", YardLocationType.ParkingSpot)).ToList();
        var docks = Enumerable.Range(1, 6).Select(i => new YardLocation($"D-{i:00}", YardLocationType.DockDoor)).ToList();
        var bays = Enumerable.Range(1, 3).Select(i => new YardLocation($"R-{i:00}", YardLocationType.RepairBay)).ToList();
        foreach (var location in parking.Concat(docks).Concat(bays))
        {
            locations.Add(location);
        }

        var marc = new Mechanic("Marc Tremblay", "EMP-1001", "Brakes & air systems");
        var priya = new Mechanic("Priya Singh", "EMP-1002", "Tires & wheels");
        var daniel = new Mechanic("Daniel Okafor", "EMP-1003", "Reefer units");
        var sophie = new Mechanic("Sophie Gagnon", "EMP-1004", "Electrical & lighting");
        foreach (var mechanic in new[] { marc, priya, daniel, sophie })
        {
            mechanics.Add(mechanic);
        }

        var fleet = new List<Trailer>
        {
            new("TRL-1001", "ON-4821K", TrailerType.DryVan, "Northline Freight"),
            new("TRL-1002", "ON-7730B", TrailerType.Reefer, "Northline Freight"),
            new("TRL-1003", "QC-1189X", TrailerType.Flatbed, "Laurentian Haulage"),
            new("TRL-1004", "ON-5502M", TrailerType.DryVan, "Northline Freight"),
            new("TRL-1005", "MB-3317T", TrailerType.Reefer, "Prairie Cold Chain"),
            new("TRL-1006", "ON-9044R", TrailerType.Tanker, "Great Lakes Bulk"),
            new("TRL-1007", "QC-6620L", TrailerType.DryVan, "Laurentian Haulage"),
            new("TRL-1008", "ON-2289C", TrailerType.Chassis, "Northline Freight"),
            new("TRL-1009", "AB-8812F", TrailerType.Flatbed, "Prairie Cold Chain"),
            new("TRL-1010", "ON-4410D", TrailerType.DryVan, "Northline Freight"),
            new("TRL-1011", "QC-3392P", TrailerType.Reefer, "Laurentian Haulage"),
            new("TRL-1012", "ON-6675W", TrailerType.DryVan, "Great Lakes Bulk"),
            new("TRL-1013", "ON-1208H", TrailerType.Flatbed, "Northline Freight"),
            new("TRL-1014", "MB-5530N", TrailerType.DryVan, "Prairie Cold Chain")
        };
        foreach (var trailer in fleet)
        {
            trailers.Add(trailer);
        }

        await unitOfWork.SaveChangesAsync(ct);

        Trailer T(int number) => fleet[number - 1001];
        DateTimeOffset Ago(double days) => now.AddDays(-days);

        // 2. Maintenance history: most trailers are current, a few are overdue for PM
        var pmDaysAgo = new[] { 20, 45, 120, 30, 60, 101, 15, 200, 75, 10, 88, 40, 35, 5 };
        for (var i = 0; i < fleet.Count; i++)
        {
            fleet[i].RecordPreventiveMaintenance(Ago(pmDaysAgo[i]));
        }

        // 3. Past visits (arrived and left) — gives the movement history some depth
        T(1003).CheckIn(Ago(6), Gate, parking[5]);
        T(1003).CheckOut(Ago(5.2), Gate);
        T(1010).CheckIn(Ago(4), Gate, docks[3]);
        T(1010).CheckOut(Ago(3.5), Gate);
        T(1012).CheckIn(Ago(3), Gate, parking[9]);
        T(1012).CheckOut(Ago(1.1), Gate);

        // 4. Who is in the yard right now
        T(1001).CheckIn(Ago(2.3), Gate, parking[0]);
        T(1002).CheckIn(Ago(5.0), Gate, docks[0], "Reefer pre-cooled to -18C");
        T(1004).CheckIn(Ago(1.4), Gate, parking[2]);
        T(1005).CheckIn(Ago(0.6), Gate, docks[1]);
        T(1006).CheckIn(Ago(3.2), Gate, parking[3]);
        T(1007).CheckIn(Ago(0.9), Gate, parking[4]);
        T(1009).CheckIn(Ago(0.3), Gate); // just arrived, not parked yet
        T(1011).CheckIn(Ago(1.8), Gate, parking[6]);
        T(1013).CheckIn(Ago(2.6), Gate, docks[2]);

        // 5. Inspections and the work orders they triggered

        // TRL-1002: lights failed 5 days ago -> High WO -> repaired 3 days ago -> back in service
        var lightsInspection = T(1002).RecordInspection(InspectionType.Arrival, Ago(4.9), Inspector, Checklist(
            (TrailerComponent.Lights, false, "Left rear marker light out, brake light intermittent")));
        var lightsJob = await OpenAsync(T(1002), WorkOrderType.Repair, WorkOrderPriority.High,
            "Lights defect found during Arrival inspection", "Left rear marker light out, brake light intermittent",
            Ago(4.9), lightsInspection, ct);
        lightsJob.AssignTo(sophie, Ago(4.8), Supervisor);
        lightsJob.Start(Ago(4.5), "Sophie Gagnon");
        lightsJob.Complete(Ago(3.1), "Sophie Gagnon", "Replaced marker lamp and corroded brake-light connector.", 1.5m);
        T(1002).ReturnToService();

        // TRL-1004: tire damage found yesterday -> Critical WO -> out of service, moved to repair bay, in progress
        var tireInspection = T(1004).RecordInspection(InspectionType.Arrival, Ago(1.35), Inspector, Checklist(
            (TrailerComponent.Tires, false, "Sidewall bulge on axle 2, outer right"),
            (TrailerComponent.Brakes, true, null),
            (TrailerComponent.Lights, true, null)));
        var tireJob = await OpenAsync(T(1004), WorkOrderType.TireService, WorkOrderPriority.Critical,
            "Tires defect found during Arrival inspection", "Sidewall bulge on axle 2, outer right",
            Ago(1.35), tireInspection, ct);
        T(1004).AssignLocation(bays[0]);
        tireJob.AssignTo(priya, Ago(1.2), Supervisor);
        tireJob.Start(Ago(0.4), "Priya Singh");

        // TRL-1007: door seal damaged -> Medium WO, trailer stays in service
        var doorInspection = T(1007).RecordInspection(InspectionType.Arrival, Ago(0.85), Inspector, Checklist(
            (TrailerComponent.Doors, false, "Right door seal torn, minor water ingress risk"),
            (TrailerComponent.Tires, true, null)));
        await OpenAsync(T(1007), WorkOrderType.Repair, WorkOrderPriority.Medium,
            "Doors defect found during Arrival inspection", "Right door seal torn, minor water ingress risk",
            Ago(0.85), doorInspection, ct);

        // TRL-1006: brakes reported by driver -> Critical, unassigned (shows up as urgent on the dashboard)
        await OpenAsync(T(1006), WorkOrderType.Repair, WorkOrderPriority.Critical,
            "Brake drag reported by driver", "Driver reports pulling to the right under braking.", Ago(0.2), null, ct);

        // TRL-1011: passed yard check
        T(1011).RecordInspection(InspectionType.YardCheck, Ago(1.0), Inspector, Checklist(
            (TrailerComponent.Tires, true, null), (TrailerComponent.Brakes, true, null),
            (TrailerComponent.ReeferUnit, true, null)));

        // TRL-1008 (off-site): PM overdue and already scheduled
        var pmJob = await OpenAsync(T(1008), WorkOrderType.PreventiveMaintenance, WorkOrderPriority.Medium,
            "90-day preventive maintenance", "Scheduled service.", Ago(2), null, ct);
        pmJob.AssignTo(marc, Ago(1.9), Supervisor);

        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Seeded sample data: {Locations} locations, {Trailers} trailers, 4 mechanics",
            parking.Count + docks.Count + bays.Count, fleet.Count);
    }

    private async Task<WorkOrder> OpenAsync(
        Trailer trailer, WorkOrderType type, WorkOrderPriority priority, string title, string? description,
        DateTimeOffset at, Inspection? source, CancellationToken ct)
    {
        var workOrder = new WorkOrder(await workOrders.NextNumberAsync(ct), trailer, type, priority, title, description,
            at, Supervisor, source);
        workOrders.Add(workOrder);
        if (workOrder.TakesTrailerOutOfService)
        {
            trailer.MarkOutOfService($"{workOrder.Number}: {workOrder.Title}");
        }

        return workOrder;
    }

    private static IEnumerable<InspectionItem> Checklist(params (TrailerComponent Component, bool Passed, string? Notes)[] items) =>
        items.Select(i => new InspectionItem(i.Component, i.Passed, i.Notes));
}
