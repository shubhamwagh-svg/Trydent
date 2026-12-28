using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class GetJwksHandler(ITokenService tokenService) : IRequestHandler<GetJwksQuery, Result<JwksDto>>
{
    public Task<Result<JwksDto>> Handle(GetJwksQuery request, CancellationToken ct) =>
        Task.FromResult(Result<JwksDto>.Success(new([tokenService.GetJwk()])));
}
