using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public sealed record JwkPublicKey(string kty, string use, string kid, string alg, string n, string e);
