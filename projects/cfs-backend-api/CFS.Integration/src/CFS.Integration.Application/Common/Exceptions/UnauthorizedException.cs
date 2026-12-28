namespace CFS.Integration.Application.Common.Exceptions;
public sealed class UnauthorizedException(string message, Exception? innerException = null) : Exception(message, innerException)
{
}
