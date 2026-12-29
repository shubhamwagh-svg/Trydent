using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Api.Authorization;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.Inventory;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class CustomsOfficerHoldsTests
{
    [Theory]
    [InlineData("MSCU12345678")]
    [InlineData("MSC1234567")]
    [InlineData("mscu1234567")]
    [InlineData("MSCU 1234567")]
    [InlineData("")]
    public void ValidateHoldCreate_RejectsInvalidContainerNumbers_With400(string containerNo)
    {
        var req = new CreateHoldRequestDto("Customs Hold", "Mis-declared cargo", null, "HOLD20261208-001");
        var ex = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateHoldCreate(containerNo, req));

        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public void ValidateHoldCreate_RejectsUnknownType_MissingReason_AndOversizedFields()
    {
        var unknownType = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateHoldCreate("MSCU1234567", new CreateHoldRequestDto("Unknown Hold", "Reason", null)));
        Assert.Equal(400, unknownType.StatusCode);

        var missingReason = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateHoldCreate("MSCU1234567", new CreateHoldRequestDto("Customs Hold", "   ", null)));
        Assert.Equal(400, missingReason.StatusCode);

        var longMaterial = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateHoldCreate("MSCU1234567", new CreateHoldRequestDto("Customs Hold", "Reason", null, Material: new string('a', 201))));
        Assert.Equal(400, longMaterial.StatusCode);

        var valid = InventoryContainerValidation.ValidateHoldCreate(
            "MSCU1234567",
            new CreateHoldRequestDto("Customs Hold", "Mis-declared cargo", "Remarks text", "HOLD20261208-001", "Electronic goods, 120 cartons", "Examine before release"));

        Assert.Equal("MSCU1234567", valid.ContainerNo);
        Assert.Equal("Customs Hold", valid.Type);
        Assert.Equal("Electronic goods, 120 cartons", valid.Material);
        Assert.Equal("Examine before release", valid.Notes);
        Assert.Equal("HOLD20261208-001", valid.Ref);
    }

    [Fact]
    public void ValidateHoldReleaseNote_AllowsEmptyAndRejectsOver1000Chars()
    {
        Assert.Null(InventoryContainerValidation.ValidateHoldReleaseNote(null, null));
        Assert.Equal("Examined and cleared", InventoryContainerValidation.ValidateHoldReleaseNote("Examined and cleared", null));

        var ex = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateHoldReleaseNote(new string('x', 1001), null));
        Assert.Equal(400, ex.StatusCode);
    }

    [Theory]
    [InlineData("SiteAdmin")]
    [InlineData("ClientAdmin")]
    [InlineData("SystemAdmin")]
    [InlineData("GateOperator")]
    public void NonCustomsOfficerRoles_CannotCreateOrReleaseHold_Returns403WithMessage(string role)
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var claims = new List<Claim>
        {
            new("sub", userId.ToString()),
            new("role", role),
            new("client_id", clientId.ToString()),
            new("site_id", siteId.ToString()),
            new("site_role", $"{siteId}|{role}")
        };
        if (role == "SystemAdmin")
        {
            claims.Add(new Claim("is_system_admin", "true"));
            claims.Add(new Claim("full_access", "true"));
        }

        var accessor = CreateAccessor(claims, clientId, siteId);

        var createEx = Assert.Throws<InventoryApiException>(() =>
            accessor.GetRequiredContext(GatePermissions.CustomsHoldCreate));
        Assert.Equal(403, createEx.StatusCode);
        Assert.Equal("Only a customs officer can create a hold.", createEx.Message);

        var releaseEx = Assert.Throws<InventoryApiException>(() =>
            accessor.GetRequiredContext(GatePermissions.CustomsHoldRelease));
        Assert.Equal(403, releaseEx.StatusCode);
        Assert.Equal("Only a customs officer can release a hold.", releaseEx.Message);
    }

    [Theory]
    [InlineData("CustomOfficer")]
    [InlineData("CustomsOfficer")]
    public void CustomsOfficerRole_CanCreateReleaseAndManageInventory_AndUsesDisplayName(string role)
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var claims = new List<Claim>
        {
            new("sub", userId.ToString()),
            new("first_name", "Sarveshwar"),
            new("last_name", "Panvel"),
            new("email", "custom@gmail.com"),
            new("role", role),
            new("client_id", clientId.ToString()),
            new("site_id", siteId.ToString()),
            new("site_role", $"{siteId}|{role}"),
            new("permission", "customs.hold.create"),
            new("permission", "customs.hold.release"),
            new("permission", "yard-inventory.manage")
        };

        var accessor = CreateAccessor(claims, clientId, siteId);

        Assert.Equal("Sarveshwar Panvel", accessor.GetUserName());
        var createCtx = accessor.GetRequiredContext(GatePermissions.CustomsHoldCreate);
        var releaseCtx = accessor.GetRequiredContext(GatePermissions.CustomsHoldRelease);
        var writeCtx = accessor.GetRequiredContext(GatePermissions.InventoryWrite);

        Assert.Equal(siteId, createCtx.SiteId);
        Assert.Equal(siteId, releaseCtx.SiteId);
        Assert.Equal(siteId, writeCtx.SiteId);
    }

    [Fact]
    public void ComputeHoldsSummary_UsesSiteLocalDay_AndCountsOver48hAndByType()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var tz = TimeZoneResolver.Resolve("Asia/Kolkata"); // UTC+05:30

        // Now is 2026-12-08 06:30 UTC => 2026-12-08 12:00 IST
        var nowUtc = new DateTimeOffset(2026, 12, 8, 6, 30, 0, TimeSpan.Zero);

        // Held 50h ago (over 48h, not today)
        var oldHold = InventoryHold.Create(clientId, siteId, "MSCU1111111", "HOLD20261206-001", "Customs Hold", "Docs", null, "Officer", nowUtc.AddHours(-50));
        // Held at 2026-12-07 19:00 UTC => 2026-12-08 00:30 IST (today in IST, though Dec 7 UTC!)
        var istTodayHold = InventoryHold.Create(clientId, siteId, "MSCU2222222", "HOLD20261208-001", "Customs Hold", "Inspect", null, "Officer", new DateTimeOffset(2026, 12, 7, 19, 0, 0, TimeSpan.Zero));
        // Held today and released today
        var releasedHold = InventoryHold.Create(clientId, siteId, "MSCU3333333", "HOLD20261208-002", "Damage Hold", "Damaged", null, "Officer", new DateTimeOffset(2026, 12, 8, 2, 0, 0, TimeSpan.Zero));
        releasedHold.Release("Officer", new DateTimeOffset(2026, 12, 8, 4, 0, 0, TimeSpan.Zero), Guid.NewGuid(), "Cleared");

        var summary = InventoryHoldsHelper.ComputeHoldsSummary([oldHold, istTodayHold, releasedHold], tz, nowUtc);

        Assert.Equal(2, summary.OnHold);
        Assert.Equal(1, summary.HeldOver48h);
        Assert.Equal(2, summary.HeldToday);
        Assert.Equal(1, summary.ReleasedToday);
        var customsBucket = Assert.Single(summary.ByType);
        Assert.Equal("Customs Hold", customsBucket.Type);
        Assert.Equal(2, customsBucket.Count);
    }

    [Fact]
    public async Task HoldHandlers_ForwardPermissionedRequestsAndContext()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var ctx = new FakeRequestContextAccessor(new RequestContext(userId, clientId, siteId), "Sarveshwar Panvel");
        var repo = new FakeHoldInventoryRepository();

        var createHandler = new CreateContainerHoldHandler(repo, ctx);
        var created = await createHandler.Handle(
            new CreateContainerHoldCommand("MSCU1234567", new CreateHoldRequestDto("Customs Hold", "Reason", "Note", "HOLD20261208-001", "Electronics", "Note")),
            CancellationToken.None);

        Assert.Equal(GatePermissions.CustomsHoldCreate, ctx.LastPermission);
        Assert.Equal("HOLD20261208-001", created.Ref);
        Assert.Equal("Sarveshwar Panvel", created.CreatedBy);
        Assert.Equal(userId, created.CreatedByUserId);

        var releaseHandler = new ReleaseContainerHoldHandler(repo, ctx);
        var released = await releaseHandler.Handle(
            new ReleaseContainerHoldCommand("HOLD20261208-001", new ReleaseHoldRequestDto("Cleared", null)),
            CancellationToken.None);

        Assert.Equal(GatePermissions.CustomsHoldRelease, ctx.LastPermission);
        Assert.Equal("Released", released.Status);
        Assert.Equal("Cleared", released.ReleaseNote);
    }

    private static HttpRequestContextAccessor CreateAccessor(IEnumerable<Claim> claims, Guid clientId, Guid siteId)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
        };
        httpContext.Request.Headers["X-Client-Id"] = clientId.ToString();
        httpContext.Request.Headers["X-Site-Id"] = siteId.ToString();

        return new HttpRequestContextAccessor(
            new HttpContextAccessor { HttpContext = httpContext },
            Options.Create(new GateAuthorizationOptions()));
    }

    private sealed class FakeRequestContextAccessor(RequestContext ctx, string userName) : IRequestContextAccessor
    {
        public string? LastPermission { get; private set; }

        public RequestContext GetRequiredContext(string permission)
        {
            LastPermission = permission;
            return ctx;
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission)
        {
            LastPermission = permission;
            return [ctx];
        }

        public string GetUserName() => userName;
    }

    private sealed class FakeHoldInventoryRepository : IInventoryRepository
    {
        public Task<ContainerHoldDto> CreateHoldWithContextAsync(
            Guid clientId,
            Guid siteId,
            string containerNo,
            CreateHoldRequestDto request,
            string actorName,
            Guid actorUserId,
            bool strictValidation,
            CancellationToken ct) =>
            Task.FromResult(new ContainerHoldDto(
                Id: Guid.NewGuid().ToString(),
                Ref: request.Ref ?? "HOLD20261208-001",
                Type: request.Type,
                Reason: request.Reason,
                Remarks: request.Remarks,
                Status: "Active",
                CreatedBy: actorName,
                CreatedAt: DateTimeOffset.UtcNow,
                ReleasedBy: null,
                ReleasedAt: null,
                ContainerNo: containerNo,
                Material: request.Material,
                Notes: request.Notes,
                CreatedByUserId: actorUserId));

        public Task<ContainerHoldDto> ReleaseHoldAsync(
            Guid clientId,
            Guid siteId,
            string holdIdOrRef,
            ReleaseHoldRequestDto? request,
            string actorName,
            Guid actorUserId,
            CancellationToken ct) =>
            Task.FromResult(new ContainerHoldDto(
                Id: Guid.NewGuid().ToString(),
                Ref: holdIdOrRef,
                Type: "Customs Hold",
                Reason: "Reason",
                Remarks: null,
                Status: "Released",
                CreatedBy: actorName,
                CreatedAt: DateTimeOffset.UtcNow.AddHours(-1),
                ReleasedBy: actorName,
                ReleasedAt: DateTimeOffset.UtcNow,
                ContainerNo: "MSCU1234567",
                ReleasedByUserId: actorUserId,
                ReleaseNote: request?.Note ?? request?.Remarks));

        public Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(Guid clientId, Guid siteId, Guid currentUserId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDetailDto?> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, Guid currentUserId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventorySummaryDto> GetSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(Guid clientId, Guid siteId, string? location, int top, string? cargoType, string? hazardous, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, bool? inYardOnly, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryLookupsDto> GetLookupsAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerMoveResultDto> MoveContainerAsync(Guid clientId, Guid siteId, string containerNo, MoveContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<DwellSummaryDto> GetDwellSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? at, int compareDays, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DwellAgingItemDto>> GetDwellAgingAsync(Guid clientId, Guid siteId, int minDays, int limit, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DwellHeatmapItemDto>> GetDwellHeatmapAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerHoldDto>> GetHoldsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerHoldDto> CreateHoldAsync(Guid clientId, Guid siteId, string containerNo, CreateHoldRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerHoldDto> ReleaseHoldAsync(Guid clientId, Guid siteId, Guid holdId, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerDocumentDto>> GetDocumentsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerDocumentDto> UploadDocumentAsync(Guid clientId, Guid siteId, string containerNo, string type, string fileName, string contentType, long sizeBytes, byte[] fileBytes, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<DocumentFileResultDto?> GetDocumentFileAsync(Guid clientId, Guid siteId, Guid documentId, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> DeleteDocumentAsync(Guid clientId, Guid siteId, Guid documentId, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerCustomsDto> GetCustomsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerPhotoDto>> GetPhotosAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerAlertDto>> GetAlertsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerAuditDto>> GetAuditAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDto> AddContainerAsync(Guid clientId, Guid siteId, AddContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> SetContainerStarAsync(Guid clientId, Guid siteId, Guid userId, string containerNo, bool starred, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<SavedFilterDto>> GetSavedFiltersAsync(Guid clientId, Guid siteId, Guid userId, CancellationToken ct) => throw new NotImplementedException();
        public Task<SavedFilterDto> CreateSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, CreateSavedFilterRequestDto request, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> DeleteSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, Guid filterId, CancellationToken ct) => throw new NotImplementedException();
        public Task<byte[]> ExportContainersCsvAsync(Guid clientId, Guid siteId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
    }
}
