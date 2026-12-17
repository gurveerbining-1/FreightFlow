namespace FreightFlow.Application.Common;

/// <summary>Thrown when a requested record does not exist. The web layer turns this into a 404 page.</summary>
public class NotFoundException(string entityName, object key)
    : Exception($"{entityName} '{key}' was not found.")
{
    public string EntityName { get; } = entityName;
    public object Key { get; } = key;
}
