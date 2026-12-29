using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Clients;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Clients;

public sealed class SetClientActiveRequest { public Guid ClientId { get; set; } public bool Active { get; set; } }
