namespace CFS.Gate.Application.Common.Exceptions;

public sealed class PayloadTooLargeException(string message) : Exception(message);
