using CFS.Admin.Api;
using CFS.Admin.Application.Users;
using CFS.Admin.Domain;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class UsersSummaryRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public Guid? ClientId { get; set; }
}

public sealed class GetUsersSummaryEndpoint(ISender sender) : Endpoint<UsersSummaryRequest>
{
    public override void Configure()
    {
        Get("/api/users/summary");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Get users summary metrics";
            s.Description = "Returns aggregate user statistics (total, active, locked, invited) optionally filtered by client ID and date range.";
        });
    }

    public override async Task HandleAsync(UsersSummaryRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetUsersSummaryQuery(req.From, req.To, req.ClientId), ct));
}

public sealed class GetUserActivityRequest
{
    public Guid Id { get; set; }
    public int? Limit { get; set; }
}

public sealed class GetUserActivityEndpoint(ISender sender) : Endpoint<GetUserActivityRequest>
{
    public override void Configure()
    {
        Get("/api/users/{id:guid}/activity");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Get user activity history";
            s.Description = "Returns recent audit log entries associated with the specified user up to the requested limit.";
        });
    }

    public override async Task HandleAsync(GetUserActivityRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetUserActivityQuery(req.Id, req.Limit ?? 20), ct));
}

public sealed class InviteUserRequest
{
    public string UserName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? MobileNumber { get; set; }
    public string? Designation { get; set; }
    public Guid? ClientId { get; set; }
    public int? RoleId { get; set; }
    public string? Role { get; set; }
    public List<Guid>? SiteIds { get; set; }
}

public sealed class InviteUserEndpoint(ISender sender) : Endpoint<InviteUserRequest>
{
    public override void Configure()
    {
        Post("/api/users/invite");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Invite a new user";
            s.Description = "Creates an invited user account, assigns client/site roles, and triggers an invitation email with a password setup link.";
        });
    }

    public override async Task HandleAsync(InviteUserRequest req, CancellationToken ct)
    {
        var command = new InviteUserCommand(
            req.UserName,
            req.FirstName,
            req.LastName,
            req.Email,
            req.MobileNumber,
            req.Designation,
            req.ClientId,
            req.RoleId,
            req.Role,
            req.SiteIds);

        var result = await sender.Send(command, ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status201Created;
            await HttpContext.Response.WriteAsJsonAsync(result.Value, ct);
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}

public sealed class UserActionByIdRequest
{
    public Guid Id { get; set; }
}

public sealed class ResendUserInvitationEndpoint(ISender sender) : Endpoint<UserActionByIdRequest>
{
    public override void Configure()
    {
        Post("/api/users/{id:guid}/resend-invitation");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Resend user invitation";
            s.Description = "Generates a fresh invitation/reset token and resends the onboarding invitation email to the specified user.";
        });
    }

    public override async Task HandleAsync(UserActionByIdRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new ResendUserInvitationCommand(req.Id), ct));
}

public sealed class RequestUserPasswordResetEndpoint(ISender sender) : Endpoint<UserActionByIdRequest>
{
    public override void Configure()
    {
        Post("/api/users/{id:guid}/reset-password");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Initiate admin-triggered password reset";
            s.Description = "Generates a password reset token for the specified user and triggers password reset instructions.";
        });
    }

    public override async Task HandleAsync(UserActionByIdRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new RequestUserPasswordResetCommand(req.Id), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status200OK;
            await HttpContext.Response.WriteAsJsonAsync(new { message = "Password reset initiated.", resetToken = result.Value }, ct);
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}

public sealed class UnlockUserEndpoint(ISender sender) : Endpoint<UserActionByIdRequest>
{
    public override void Configure()
    {
        Post("/api/users/{id:guid}/unlock");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Unlock a locked user account";
            s.Description = "Clears failed login attempts and removes any temporary account lockout for the specified user.";
        });
    }

    public override async Task HandleAsync(UserActionByIdRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new UnlockUserCommand(req.Id), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}

public sealed class BulkUserStatusRequest
{
    public List<Guid> UserIds { get; set; } = [];
    public string Status { get; set; } = "Active";
}

public sealed class BulkUserStatusEndpoint(ISender sender) : Endpoint<BulkUserStatusRequest>
{
    public override void Configure()
    {
        Post("/api/users/bulk-status");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Bulk update user status";
            s.Description = "Updates the status (e.g., Active, Inactive) for multiple user IDs in a single operation and returns the updated count.";
        });
    }

    public override async Task HandleAsync(BulkUserStatusRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new BulkUserStatusCommand(req.UserIds, req.Status), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status200OK;
            await HttpContext.Response.WriteAsJsonAsync(new { updatedCount = result.Value }, ct);
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}

public sealed class CheckEmailExistsRequest
{
    public string Email { get; set; } = string.Empty;
    public Guid? ExceptUserId { get; set; }
}

public sealed class CheckEmailExistsEndpoint(ISender sender) : Endpoint<CheckEmailExistsRequest>
{
    public override void Configure()
    {
        Get("/api/users/email-exists");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Check if an email address is already in use";
            s.Description = "Checks whether an email address is already registered to a user, optionally excluding a specific user ID.";
        });
    }

    public override async Task HandleAsync(CheckEmailExistsRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new CheckEmailExistsQuery(req.Email, req.ExceptUserId), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status200OK;
            await HttpContext.Response.WriteAsJsonAsync(new { exists = result.Value }, ct);
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}
