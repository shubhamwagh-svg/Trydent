using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class LoginRequest 
{
    public string UserName { get; set; } = string.Empty; 
    public string Password { get; set; } = string.Empty; 
}
