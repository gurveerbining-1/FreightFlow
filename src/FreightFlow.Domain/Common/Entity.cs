namespace FreightFlow.Domain.Common;

/// <summary>
/// Base class for everything stored in the database with its own identity.
/// The setter is private: only EF Core (via reflection) assigns the Id when a row is inserted.
/// </summary>
public abstract class Entity
{
    public int Id { get; private set; }
}
