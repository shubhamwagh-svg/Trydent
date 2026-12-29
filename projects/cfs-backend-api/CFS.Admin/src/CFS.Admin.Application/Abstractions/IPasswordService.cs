using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public interface IPasswordService
{
    string Hash(User user, string password);
    bool Verify(User user, string hash, string password);
}
