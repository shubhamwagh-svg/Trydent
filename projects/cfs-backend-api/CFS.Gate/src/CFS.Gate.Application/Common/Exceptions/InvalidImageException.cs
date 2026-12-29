namespace CFS.Gate.Application.Common.Exceptions;

public sealed class InvalidImageException(string message) : Exception(message);
