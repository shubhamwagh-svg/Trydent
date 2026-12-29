namespace CFS.Gate.Application.Common.Exceptions;

public sealed class UnauthorizedException(string message) : Exception(message);
