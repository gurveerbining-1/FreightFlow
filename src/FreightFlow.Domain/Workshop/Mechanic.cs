using FreightFlow.Domain.Common;

namespace FreightFlow.Domain.Workshop;

public class Mechanic : Entity
{
    private Mechanic() { }

    public Mechanic(string fullName, string employeeNumber, string? specialty = null)
    {
        if (string.IsNullOrWhiteSpace(fullName)) throw new DomainException("Mechanic name is required.");
        if (string.IsNullOrWhiteSpace(employeeNumber)) throw new DomainException("Employee number is required.");

        FullName = fullName.Trim();
        EmployeeNumber = employeeNumber.Trim().ToUpperInvariant();
        Specialty = string.IsNullOrWhiteSpace(specialty) ? null : specialty.Trim();
        IsActive = true;
    }

    public string FullName { get; private set; } = null!;
    public string EmployeeNumber { get; private set; } = null!;
    public string? Specialty { get; private set; }
    public bool IsActive { get; private set; }

    public void Deactivate() => IsActive = false;
    public void Reactivate() => IsActive = true;
}
