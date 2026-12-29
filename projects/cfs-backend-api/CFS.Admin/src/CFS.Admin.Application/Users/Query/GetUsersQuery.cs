using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed record GetUsersQuery(Guid ClientId, Guid? SiteId) : IRequest<Result<IReadOnlyList<UserSummaryDto>>>;
