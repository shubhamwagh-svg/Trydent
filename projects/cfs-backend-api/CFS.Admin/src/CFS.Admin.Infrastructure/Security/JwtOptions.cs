using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CFS.Admin.Infrastructure;

public sealed record JwtOptions
{
    public string Issuer { get; init; } = "CFS.Admin";
    public string Audience { get; init; } = "cfs-api";
    public string PrivateKeyPath { get; init; } = "keys/dev-private.pem";
    public string PublicKeyPath { get; init; } = "keys/dev-public.pem";
    public int AccessTokenMinutes { get; init; } = 15;
    public int RefreshTokenDays { get; init; } = 14;
}
