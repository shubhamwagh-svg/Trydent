namespace CFS.YardOps.Application.Common;

public sealed class BadRequestException(string message) : Exception(message);