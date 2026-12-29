using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class GetUsersQueryValidator : AbstractValidator<GetUsersQuery>
{
    public GetUsersQueryValidator() => RuleFor(x => x.ClientId).NotEmpty();
}
