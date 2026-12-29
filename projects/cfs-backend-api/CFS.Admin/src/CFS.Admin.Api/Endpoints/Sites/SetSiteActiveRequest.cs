using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Sites;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Sites;

public sealed class SetSiteActiveRequest { public Guid SiteId { get; set; } public bool Active { get; set; } }
