namespace CFS.Integration.Application.Common.Exceptions;
public sealed class NotFoundException(string message, Exception? innerException = null) : Exception(message, innerException)
{
}
