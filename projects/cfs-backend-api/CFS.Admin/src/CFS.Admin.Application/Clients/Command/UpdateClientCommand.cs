using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Clients;

public sealed record UpdateClientCommand(
    Guid ClientId,
    string Name,
    string? Code = null,
    string? Domain = null,
    string? ContactName = null,
    string? ContactEmail = null,
    string? ContactPhone = null,
    string? PlanId = null,
    DateTimeOffset? SubscriptionStart = null,
    DateTimeOffset? SubscriptionEnd = null,
    string? Status = null) : IRequest<Result>;
