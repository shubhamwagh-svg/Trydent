using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class ContextRequest { public Guid ClientId { get; set; } public Guid? SiteId { get; set; } }
