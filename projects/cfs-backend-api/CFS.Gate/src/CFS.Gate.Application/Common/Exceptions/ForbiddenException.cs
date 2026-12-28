namespace CFS.Gate.Application.Common.Exceptions;

public sealed class ForbiddenException(string message) : Exception(message);
