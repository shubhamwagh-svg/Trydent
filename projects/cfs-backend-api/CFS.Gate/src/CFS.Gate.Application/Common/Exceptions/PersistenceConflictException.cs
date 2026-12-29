namespace CFS.Gate.Application.Common.Exceptions;

public sealed class PersistenceConflictException(
    string message,
    Exception? innerException = null,
    bool isDeterministic = false)
    : Exception(message, innerException)
{
    public bool IsDeterministic { get; } = isDeterministic;
}
