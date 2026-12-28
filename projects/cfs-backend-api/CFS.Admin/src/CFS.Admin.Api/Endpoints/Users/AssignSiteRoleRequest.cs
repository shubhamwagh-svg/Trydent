using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class AssignSiteRoleRequest { public Guid UserId { get; set; } public Guid SiteId { get; set; } public string Role { get; set; } = string.Empty; }
