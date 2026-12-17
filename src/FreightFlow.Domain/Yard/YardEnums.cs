namespace FreightFlow.Domain.Yard;

public enum TrailerType
{
    DryVan,
    Reefer,
    Flatbed,
    Tanker,
    Chassis
}

/// <summary>Whether the trailer may be dispatched. Independent of where it is.</summary>
public enum ServiceStatus
{
    InService,
    OutOfService
}

public enum YardLocationType
{
    ParkingSpot,
    DockDoor,
    RepairBay
}

public enum InspectionType
{
    Arrival,
    YardCheck,
    Departure
}

/// <summary>The checklist items a yard inspector walks through.</summary>
public enum TrailerComponent
{
    Tires,
    Brakes,
    Lights,
    Suspension,
    LandingGear,
    Doors,
    Floor,
    Roof,
    ReeferUnit,
    MudFlaps
}
