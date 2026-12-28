using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class RemoveClientRoleRequest 
{
    public Guid UserId { get; set; } 
    public Guid ClientId { get; set; } 
    public string Role { get; set; } = string.Empty; 
}
