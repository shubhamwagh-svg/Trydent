using System.Text.Json;

namespace CFS.Integration.Application.Webhooks.Dto;

public sealed record BusinessEventMessageV1(
    int SchemaVersion,
    string EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    Guid? ClientId,
    Guid? SiteId,
    string? ContainerNumber,
    string? GatePassNumber,
    string? VisitId,
    JsonElement Data);
