using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Sites;

public sealed record SiteDto(
    Guid Id,
    string Name,
    string Code,
    bool IsActive,
    string AutoTask = "off",
    string? AutoTaskUpdatedBy = null,
    DateTimeOffset? AutoTaskUpdatedTime = null);
