namespace CFS.YardOps.Application.Zones;

public sealed record ZoneCategoryDto(
    Guid Id,
    string CategoryCode,
    string CategoryName,
    string? Description,
    string? ColorHex,
    string Priority,
    string Status,
    int ZoneCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string CreatedBy = "",
    string UpdatedBy = ""
);

public sealed record SaveZoneCategoryRequest(
    string? CategoryCode,
    string? CategoryName,
    string? Description = null,
    string? ColorHex = null,
    string? Priority = null,
    string? Status = null
);

public sealed record ZoneDto(
    Guid Id,
    string ZoneId,
    string ZoneName,
    Guid CategoryId,
    string CategoryName,
    string? ColorHex,
    IReadOnlyList<string> Blocks,
    IReadOnlyList<int> Stacks,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string CreatedBy = "",
    string UpdatedBy = ""
);

public sealed record SaveZoneRequest(
    string? ZoneId,
    string? ZoneName,
    Guid CategoryId,
    string? ColorHex = null,
    IReadOnlyList<string>? Blocks = null,
    IReadOnlyList<int>? Stacks = null,
    string? Status = null
);
