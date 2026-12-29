namespace CFS.YardOps.Application.Common;

public sealed class NotFoundException(string message) : Exception(message);