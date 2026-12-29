namespace CFS.Integration.Application.Common.Exceptions;
public sealed class BadRequestException(string message, Exception? innerException = null) : Exception(message, innerException)
{
}
