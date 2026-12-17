using FreightFlow.Domain.Common;

namespace FreightFlow.Domain.Yard;

/// <summary>A numbered spot in the yard: a parking spot, a dock door, or a workshop repair bay.</summary>
public class YardLocation : Entity
{
    private YardLocation() { }

    public YardLocation(string code, YardLocationType type)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new DomainException("Location code is required.");
        }

        Code = code.Trim().ToUpperInvariant();
        Type = type;
        IsActive = true;
    }

    public string Code { get; private set; } = null!;
    public YardLocationType Type { get; private set; }
    public bool IsActive { get; private set; }

    public void Close() => IsActive = false;
    public void Reopen() => IsActive = true;

    /// <summary>
    /// Rules that depend only on the location and the trailer.
    /// ("Is someone already parked here?" needs a database query, so the service checks that.)
    /// </summary>
    public void EnsureCanAccept(Trailer trailer)
    {
        if (!IsActive)
        {
            throw new DomainException($"Location {Code} is closed.");
        }

        if (Type == YardLocationType.RepairBay && trailer.ServiceStatus == ServiceStatus.InService)
        {
            throw new DomainException($"Repair bay {Code} is reserved for trailers that are out of service.");
        }
    }
}
