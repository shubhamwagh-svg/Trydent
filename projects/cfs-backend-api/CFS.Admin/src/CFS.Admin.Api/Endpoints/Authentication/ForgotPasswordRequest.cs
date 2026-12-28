using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class ForgotPasswordRequest { public string UserNameOrEmail { get; set; } = string.Empty; }
