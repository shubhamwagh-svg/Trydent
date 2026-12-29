using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public enum UserLoad
{
    Basic = 0,
    Credential = 1,
    Memberships = 2,
    All = Credential | Memberships
}
