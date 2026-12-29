using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed record MeDto(Guid Id, string UserName, string FirstName, string LastName, string? Email, bool IsActive, bool IsSystemAdmin, Guid? ClientId, Guid? SiteId);
