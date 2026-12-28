using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public interface IPasswordResetNotifier
{
    Task SendAsync(string recipient, string userName, string rawToken, CancellationToken ct = default);
}
