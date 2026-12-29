using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public sealed record AccessTokenValue(string Token, DateTimeOffset ExpiresAt);
