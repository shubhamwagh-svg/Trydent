using System.Collections.Generic;

namespace CFS.Admin.Application.Authentication;

public sealed record NavigationModuleDto(
    string Id,
    string Title,
    string TransKey,
    string Icon,
    string? Route = null,
    int Order = 0,
    IReadOnlyList<NavigationModuleDto>? Children = null
);
