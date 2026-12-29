using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class PatchTaskRequest
{
    public string Id { get; set; } = string.Empty;
    public string? Priority { get; set; }
    public string? Status { get; set; }
    public string? ContainerSize { get; set; }
    public string? ContainerType { get; set; }
    public string? IsoCode { get; set; }
    public string? Cycle { get; set; }
    public string? Size { get; set; }
    public string? SizeType { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("container_size")]
    public string? ContainerSizeSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) ContainerSize = value; }
    }

    [System.Text.Json.Serialization.JsonPropertyName("size_type")]
    public string? SizeTypeSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) SizeType = value; }
    }

    public string? OperatorId { get; set; }
    public string? EquipmentId { get; set; }
    [System.Text.Json.Serialization.JsonConverter(typeof(CFS.YardOps.Application.Common.NullableDateTimeOffsetConverter))]
    public DateTimeOffset? Due { get; set; }
    public string? Notes { get; set; }
    public string? Source { get; set; }
    public string? SourceSlot { get; set; }
    public string? FromSlot { get; set; }
    public string? Destination { get; set; }
    public string? DestinationSlot { get; set; }
    public string? ToSlot { get; set; }

    public string? GetEffectiveContainerSize()
    {
        var raw = !string.IsNullOrWhiteSpace(ContainerSize) ? ContainerSize :
                  !string.IsNullOrWhiteSpace(SizeType) ? SizeType :
                  !string.IsNullOrWhiteSpace(Size) ? Size : null;
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim().ToUpperInvariant();
        if (s.Contains("45")) return "45FT";
        if (s.Contains("40")) return "40FT";
        if (s.Contains("20")) return "20FT";
        return s;
    }

    public string? GetEffectiveSource() =>
        !string.IsNullOrWhiteSpace(Source) ? Source :
        !string.IsNullOrWhiteSpace(SourceSlot) ? SourceSlot :
        !string.IsNullOrWhiteSpace(FromSlot) ? FromSlot : null;

    public string? GetEffectiveDestination() =>
        !string.IsNullOrWhiteSpace(Destination) ? Destination :
        !string.IsNullOrWhiteSpace(DestinationSlot) ? DestinationSlot :
        !string.IsNullOrWhiteSpace(ToSlot) ? ToSlot : null;
}

public sealed class PatchTaskEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<PatchTaskRequest, TaskDto>
{
    public override void Configure()
    {
        Patch("api/tasks/{id}");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Edit task properties";
            s.Description = "Modifies priority, operator, equipment, due date, notes, source, or destination.";
        });
    }

    public override async Task HandleAsync(PatchTaskRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        TaskPriority? priority = Enum.TryParse<TaskPriority>(r.Priority, true, out var p) ? p : null;

        var result = await service.PatchTaskAsync(
            c.ClientId,
            c.SiteId,
            r.Id,
            c.UserId.ToString(),
            priority,
            r.OperatorId,
            r.EquipmentId,
            r.Due,
            r.Notes,
            r.GetEffectiveSource(),
            r.GetEffectiveDestination(),
            ct,
            r.GetEffectiveContainerSize(),
            r.Cycle,
            r.ContainerType,
            r.IsoCode,
            r.Status);

        await Send.OkAsync(result, ct);
    }
}

