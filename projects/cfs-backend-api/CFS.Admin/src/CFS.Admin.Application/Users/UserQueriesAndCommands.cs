using System.Security.Cryptography;
using System.Text;
using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Dashboard;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed record GetUsersPagedQuery(UserQueryFilter Filter)
    : IRequest<Result<Common.PagedResult<UserListItemDto>>>;

public sealed record GetUsersSummaryQuery(DateTimeOffset? From = null, DateTimeOffset? To = null, Guid? ClientId = null)
    : IRequest<Result<UserSummaryCountsDto>>;

public sealed record GetUserDetailNewQuery(Guid Id)
    : IRequest<Result<UserDetailDto>>;

public sealed record GetUserActivityQuery(Guid Id, int Limit = 20)
    : IRequest<Result<IReadOnlyList<RecentActivityDto>>>;

public sealed record CheckEmailExistsQuery(string Email, Guid? ExceptUserId = null)
    : IRequest<Result<bool>>;

public sealed record UserInvitedDto(
    Guid Id,
    string UserName,
    string Email,
    string Status,
    string InvitationToken,
    DateTimeOffset InvitationExpiry);

public sealed record UserInvitationResultDto(
    Guid Id,
    string InvitationToken,
    DateTimeOffset ExpiresAt);

public sealed record InviteUserCommand(
    string UserName,
    string FirstName,
    string LastName,
    string Email,
    string? MobileNumber = null,
    string? Designation = null,
    Guid? ClientId = null,
    int? RoleId = null,
    string? Role = null,
    IReadOnlyList<Guid>? SiteIds = null) : IRequest<Result<UserInvitedDto>>;

public sealed record ResendUserInvitationCommand(Guid UserId)
    : IRequest<Result<UserInvitationResultDto>>;

public sealed record RequestUserPasswordResetCommand(Guid UserId)
    : IRequest<Result<string>>;

public sealed record UnlockUserCommand(Guid UserId)
    : IRequest<Result>;

public sealed record BulkUserStatusCommand(IReadOnlyList<Guid> UserIds, string Status)
    : IRequest<Result<int>>;

public sealed class UserHandlers(
    IAdminRepository repository,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IPasswordService passwords,
    IAuditService audit,
    IAuthenticationSettings? settings = null)
    : IRequestHandler<GetUsersPagedQuery, Result<Common.PagedResult<UserListItemDto>>>,
      IRequestHandler<GetUsersSummaryQuery, Result<UserSummaryCountsDto>>,
      IRequestHandler<GetUserDetailNewQuery, Result<UserDetailDto>>,
      IRequestHandler<GetUserActivityQuery, Result<IReadOnlyList<RecentActivityDto>>>,
      IRequestHandler<CheckEmailExistsQuery, Result<bool>>,
      IRequestHandler<InviteUserCommand, Result<UserInvitedDto>>,
      IRequestHandler<ResendUserInvitationCommand, Result<UserInvitationResultDto>>,
      IRequestHandler<RequestUserPasswordResetCommand, Result<string>>,
      IRequestHandler<UnlockUserCommand, Result>,
      IRequestHandler<BulkUserStatusCommand, Result<int>>
{
    public async Task<Result<Common.PagedResult<UserListItemDto>>> Handle(GetUsersPagedQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<Common.PagedResult<UserListItemDto>>.Unauthorized();

        var filter = request.Filter;
        // Apply scope restrictions if not SystemAdmin
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin))
        {
            if (currentUser.IsInRole(SystemRoles.ClientAdmin) && !filter.ClientId.HasValue)
            {
                filter = filter with { ClientId = currentUser.ClientId };
            }
        }

        var result = await repository.GetUsersPagedAsync(filter, ct);
        return Result<Common.PagedResult<UserListItemDto>>.Success(result);
    }

    public async Task<Result<UserSummaryCountsDto>> Handle(GetUsersSummaryQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<UserSummaryCountsDto>.Unauthorized();

        var clientId = request.ClientId;
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) && !clientId.HasValue)
        {
            clientId = currentUser.ClientId;
        }

        var result = await repository.GetUsersSummaryAsync(request.From, request.To, clientId, ct);
        return Result<UserSummaryCountsDto>.Success(result);
    }

    public async Task<Result<UserDetailDto>> Handle(GetUserDetailNewQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<UserDetailDto>.Unauthorized();

        var user = await repository.GetUserDetailAsync(request.Id, ct);
        if (user is null) return Result<UserDetailDto>.NotFound();

        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) &&
            currentUser.UserId != user.Id &&
            (!currentUser.ClientId.HasValue || user.ClientId != currentUser.ClientId.Value))
        {
            return Result<UserDetailDto>.Forbidden();
        }

        return Result<UserDetailDto>.Success(user);
    }

    public async Task<Result<IReadOnlyList<RecentActivityDto>>> Handle(GetUserActivityQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<RecentActivityDto>>.Unauthorized();

        var user = await repository.GetUserAsync(request.Id, ct: ct);
        if (user is null) return Result<IReadOnlyList<RecentActivityDto>>.NotFound();

        var activity = await repository.GetUserActivityAsync(request.Id, request.Limit, ct);
        return Result<IReadOnlyList<RecentActivityDto>>.Success(activity);
    }

    public async Task<Result<bool>> Handle(CheckEmailExistsQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<bool>.Unauthorized();
        if (string.IsNullOrWhiteSpace(request.Email)) return Result<bool>.Success(false);

        var exists = await repository.EmailExistsAsync(request.Email.Trim().ToUpperInvariant(), request.ExceptUserId, ct);
        return Result<bool>.Success(exists);
    }

    public async Task<Result<UserInvitedDto>> Handle(InviteUserCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<UserInvitedDto>.Unauthorized();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) &&
            !currentUser.IsInRole(SystemRoles.ClientAdmin) &&
            !currentUser.IsInRole(SystemRoles.SiteAdmin))
        {
            return Result<UserInvitedDto>.Forbidden();
        }

        var normalizedUserName = request.UserName.Trim().ToUpperInvariant();
        if (await repository.UserNameExistsAsync(normalizedUserName, ct: ct))
            return Result<UserInvitedDto>.Conflict("Username already exists.");

        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        if (await repository.EmailExistsAsync(normalizedEmail, ct: ct))
            return Result<UserInvitedDto>.Conflict("Email already exists.");

        // Generate invitation token
        var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
        var expiry = DateTimeOffset.UtcNow.AddHours(48);

        var user = new User
        {
            UserName = request.UserName.Trim(),
            NormalizedUserName = normalizedUserName,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = request.Email.Trim().ToLowerInvariant(),
            NormalizedEmail = normalizedEmail,
            MobileNumber = request.MobileNumber?.Trim(),
            Designation = request.Designation?.Trim(),
            Status = "Invited",
            IsActive = true,
            InvitationTokenHash = tokenHash,
            InvitationExpiry = expiry,
            InvitedBy = currentUser.UserName,
            InvitationStatus = "Pending",
            CreatedBy = currentUser.UserName,
            UpdatedBy = currentUser.UserName
        };

        user.Credential = new UserCredential
        {
            User = user,
            PasswordHash = passwords.Hash(user, Guid.NewGuid().ToString("N")),
            MustChangePassword = true
        };

        // Assign client role if specified
        if (request.ClientId.HasValue)
        {
            var client = await repository.GetClientAsync(request.ClientId.Value, ct: ct);
            if (client is not null)
            {
                Role? role = null;
                if (request.RoleId.HasValue)
                {
                    var allRoles = await repository.GetRolesAsync(ct);
                    role = allRoles.FirstOrDefault(r => r.Id == request.RoleId.Value);
                }
                else if (!string.IsNullOrWhiteSpace(request.Role))
                {
                    role = await repository.GetRoleAsync(request.Role, RoleScope.Client, ct)
                        ?? await repository.GetRoleAsync(request.Role, RoleScope.Site, ct);
                }

                if (role is not null && role.Scope == RoleScope.Client)
                {
                    user.ClientRoles.Add(new UserClientRole
                    {
                        User = user,
                        Client = client,
                        Role = role,
                        IsActive = true
                    });
                }
            }
        }

        // Assign site roles if specified
        if (request.SiteIds is { Count: > 0 })
        {
            Role? siteRole = null;
            if (request.RoleId.HasValue)
            {
                var allRoles = await repository.GetRolesAsync(ct);
                siteRole = allRoles.FirstOrDefault(r => r.Id == request.RoleId.Value && r.Scope == RoleScope.Site);
            }
            else if (!string.IsNullOrWhiteSpace(request.Role))
            {
                siteRole = await repository.GetRoleAsync(request.Role, RoleScope.Site, ct);
            }

            siteRole ??= await repository.GetRoleAsync(SystemRoles.User, RoleScope.Site, ct);

            if (siteRole is not null)
            {
                var sitesById = (await repository.GetSitesByIdsAsync(request.SiteIds.Distinct().ToArray(), ct))
                    .ToDictionary(s => s.Id);
                foreach (var siteId in request.SiteIds)
                {
                    if (sitesById.TryGetValue(siteId, out var site))
                    {
                        user.UserSites.Add(new UserSite
                        {
                            User = user,
                            Site = site,
                            Role = siteRole,
                            IsActive = true
                        });
                    }
                }
            }
        }

        repository.AddUser(user);
        await uow.SaveChangesAsync(ct);

        await audit.WriteAsync(new(
            currentUser.UserId,
            "UserInvited",
            "User",
            user.Id.ToString(),
            request.ClientId,
            Detail: $"Invited user '{user.UserName}' ({user.Email})"), ct);

        return Result<UserInvitedDto>.Success(new UserInvitedDto(
            user.Id,
            user.UserName,
            user.Email,
            user.Status,
            rawToken,
            expiry));
    }

    public async Task<Result<UserInvitationResultDto>> Handle(ResendUserInvitationCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<UserInvitationResultDto>.Unauthorized();

        var user = await repository.GetUserAsync(request.UserId, ct: ct);
        if (user is null) return Result<UserInvitationResultDto>.NotFound();

        if (user.Status != "Invited")
        {
            return Result<UserInvitationResultDto>.Conflict("User has already accepted the invitation or is active.");
        }

        var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
        var expiry = DateTimeOffset.UtcNow.AddHours(48);

        user.InvitationTokenHash = tokenHash;
        user.InvitationExpiry = expiry;
        user.InvitationStatus = "Pending";
        user.UpdatedAt = DateTimeOffset.UtcNow;
        user.UpdatedBy = currentUser.UserName;

        await uow.SaveChangesAsync(ct);

        await audit.WriteAsync(new(
            currentUser.UserId,
            "UserInvitationResent",
            "User",
            user.Id.ToString(),
            Detail: $"Resent invitation to '{user.UserName}' ({user.Email})"), ct);

        return Result<UserInvitationResultDto>.Success(new UserInvitationResultDto(user.Id, rawToken, expiry));
    }

    public async Task<Result<string>> Handle(RequestUserPasswordResetCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<string>.Unauthorized();

        var user = await repository.GetUserAsync(request.UserId, ct: ct);
        if (user is null) return Result<string>.NotFound();

        var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

        await repository.InvalidatePasswordResetTokensAsync(user.DatabaseId, ct);

        repository.AddPasswordResetToken(new PasswordResetToken
        {
            UserDatabaseId = user.DatabaseId,
            User = user,
            TokenHash = tokenHash,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(settings?.PasswordResetTokenMinutes ?? 600)
        });

        await uow.SaveChangesAsync(ct);

        await audit.WriteAsync(new(
            currentUser.UserId,
            "PasswordResetRequested",
            "User",
            user.Id.ToString(),
            Detail: $"Password reset initiated for '{user.UserName}'"), ct);

        return Result<string>.Success(rawToken);
    }

    public async Task<Result> Handle(UnlockUserCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) && !currentUser.IsInRole(SystemRoles.ClientAdmin))
            return Result.Forbidden();

        var user = await repository.GetUserAsync(request.UserId, ct: ct);
        if (user is null) return Result.NotFound();

        await repository.UnlockUserAsync(request.UserId, ct);

        await audit.WriteAsync(new(
            currentUser.UserId,
            "UserUnlocked",
            "User",
            user.Id.ToString(),
            Detail: $"Unlocked account for user '{user.UserName}'"), ct);

        return Result.NoContent();
    }

    public async Task<Result<int>> Handle(BulkUserStatusCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<int>.Unauthorized();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) && !currentUser.IsInRole(SystemRoles.ClientAdmin))
            return Result<int>.Forbidden();

        var isDeactivating = string.Equals(request.Status, "Inactive", StringComparison.OrdinalIgnoreCase);
        if (isDeactivating)
        {
            var superAdminCount = await repository.GetActiveSuperAdminCountAsync(ct);
            if (superAdminCount <= 1)
            {
                var targets = await repository.GetUsersByIdsAsync(request.UserIds.Distinct().ToArray(), tracking: false, ct);
                if (targets.Any(u => u.IsSystemAdmin && u.IsActive))
                {
                    return Result<int>.Conflict("Cannot deactivate the only remaining active Super Administrator.");
                }
            }
        }

        var active = string.Equals(request.Status, "Active", StringComparison.OrdinalIgnoreCase);
        var updated = await repository.BulkUpdateUserStatusAsync(request.UserIds, active, request.Status, ct);

        await audit.WriteAsync(new(
            currentUser.UserId,
            "UsersBulkStatusUpdated",
            "User",
            string.Join(",", request.UserIds),
            Detail: $"Bulk updated status to '{request.Status}' ({updated} users updated)"), ct);

        return Result<int>.Success(updated);
    }
}
