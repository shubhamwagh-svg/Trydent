namespace CFS.Integration.Application.Common.Exceptions;
public sealed class ForbiddenException(string message, Exception? innerException = null) : Exception(message, innerException)
{
}
