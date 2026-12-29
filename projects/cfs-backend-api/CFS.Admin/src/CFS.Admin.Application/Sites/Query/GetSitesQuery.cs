using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Sites;

public sealed record GetSitesQuery(Guid? ClientId = null) : IRequest<Result<IReadOnlyList<SiteDto>>>;
