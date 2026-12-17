namespace FreightFlow.Domain.Common;

/// <summary>
/// Thrown when an operation would break a business rule
/// (e.g. checking in a trailer that is already in the yard).
/// The UI catches it and shows the message to the user.
/// </summary>
public class DomainException(string message) : Exception(message);
