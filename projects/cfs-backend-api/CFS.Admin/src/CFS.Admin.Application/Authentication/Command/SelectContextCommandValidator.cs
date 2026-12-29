using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class SelectContextCommandValidator : AbstractValidator<SelectContextCommand>
{
    public SelectContextCommandValidator() => RuleFor(x => x.ClientId).NotEmpty();
}
