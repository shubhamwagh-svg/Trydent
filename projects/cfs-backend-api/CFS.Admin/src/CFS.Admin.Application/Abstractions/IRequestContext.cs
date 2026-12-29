using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public interface IRequestContext
{
    string? IpAddress { get; }
    string? UserAgent { get; }
    string? CorrelationId { get; }
}
