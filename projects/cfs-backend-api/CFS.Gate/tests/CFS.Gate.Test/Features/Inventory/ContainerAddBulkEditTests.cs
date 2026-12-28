using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Api.Endpoints.Inventory.Containers;
using CFS.Gate.Api.ExceptionHandling;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Inventory;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class ContainerAddBulkEditTests
{
    [Fact]
    public void ValidateAdd_AcceptsAllSpecFields_NormalizesContainerAndIso_AndRejectsInvalidInputs()
    {
        var valid = InventoryContainerValidation.ValidateAdd(new AddContainerRequestDto(
            ContainerNo: "mscu 123456 7",
            SizeType: "40' HC",
            Line: " msk ",
            FullEmpty: "full",
            YardSlot: new YardSlotDto("a", "a", "01", "g"),
            YardStatus: "In Yard",
            CustomerName: "ABC Exports Pvt Ltd",
            BookingNo: "BKG123456",
            GrossWeightKg: 24500,
            SealNo: "SL998877",
            IsHazardous: true,
            Holds: null,
            IsoCode: "45g1"));

        Assert.Equal("MSCU1234567", valid.ContainerNo);
        Assert.Equal("45G1", valid.IsoCode);
        Assert.Equal("40' HC", valid.SizeType);
        Assert.Equal("MSK", valid.Line);
        Assert.Equal("Full", valid.FullEmpty);
        Assert.Equal("In Yard", valid.YardStatus);
        Assert.Equal("G", valid.YardSlot?.Tier);
        Assert.True(valid.IsHazardous);

        // Invalid containerNo -> exact message from spec
        var badNo = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateAdd(new AddContainerRequestDto(
                "BAD123", "40' HC", "MSK", "Full", null, null, null, null, null, null, null, null)));
        Assert.Equal(400, badNo.StatusCode);
        Assert.Equal("Container No must be 4 letters + 7 digits", badNo.Message);
        Assert.True(badNo.Errors!.ContainsKey("containerNo"));

        // Invalid tier ("4") -> rejected
        var badTier = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateAdd(new AddContainerRequestDto(
                "MSCU1234567", "40' HC", "MSK", "Full", new YardSlotDto("A", "A", "01", "4"), null, null, null, null, null, null, null)));
        Assert.Equal(400, badTier.StatusCode);
        Assert.True(badTier.Errors!.ContainsKey("yardSlot.tier"));

        // Invalid sizeType & grossWeightKg <= 0 -> rejected
        var badFields = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateAdd(new AddContainerRequestDto(
                "MSCU1234567", "99' XX", "MSK", "Full", null, null, null, null, 0, null, null, null, "45R1")));
        Assert.Equal(400, badFields.StatusCode);
        Assert.True(badFields.Errors!.ContainsKey("sizeType"));
        Assert.True(badFields.Errors!.ContainsKey("grossWeightKg"));
    }

    [Fact]
    public void ValidateAdd_AcceptsBulkExcelPayloadVariants_20Ft40FtAndInYardUnderscore()
    {
        var r20 = InventoryContainerValidation.ValidateAdd(new AddContainerRequestDto(
            "MSCU1234566", "20FT", "MSC", "FULL",
            new YardSlotDto("B", "E", "23", "1"), "IN_YARD",
            "Reliance Industries", "BKG20260001", 24000, "SEAL100001", false, null, "22G1"));

        Assert.Equal("20' GP", r20.SizeType);
        Assert.Equal("22G1", r20.IsoCode);
        Assert.Equal("Full", r20.FullEmpty);
        Assert.Equal("In Yard", r20.YardStatus);

        var r40 = InventoryContainerValidation.ValidateAdd(new AddContainerRequestDto(
            "CMAU4567893", "40FT", "CMA CGM", "FULL",
            new YardSlotDto("D", "B", "3", "1"), "IN_YARD",
            "Adani Logistics", "BKG20260004", 29500, "SEAL100004", false, null, "45G1"));

        Assert.Equal("40' GP", r40.SizeType);
        Assert.Equal("45G1", r40.IsoCode);
        Assert.Equal("Full", r40.FullEmpty);
        Assert.Equal("In Yard", r40.YardStatus);
    }

    [Fact]
    public void ValidateEdit_RequiresReasonOnlyOnRename_AndVerifiesPreviousContainerNo()
    {
        // Same number edit without reason -> allowed
        var sameNo = InventoryContainerValidation.ValidateEdit(
            "GESU1234567",
            new EditContainerRequestDto(
                "GESU1234567", null, null, "45R1", "40' Reefer", "MSK", "Full",
                "ABC Exports", "BKG1", "SL1", 24500, false));

        Assert.False(sameNo.IsRename);
        Assert.Equal("GESU1234567", sameNo.ContainerNo);
        Assert.Equal("45R1", sameNo.IsoCode);
        Assert.Equal("40' Reefer", sameNo.SizeType);

        // Rename without reason -> 400 exact spec message
        var missingReason = Assert.Throws<InventoryApiException>(() =>
            InventoryContainerValidation.ValidateEdit(
                "GESU1234567",
                new EditContainerRequestDto(
                    "GESU1234568", "GESU1234567", "  ", "45R1", "40' Reefer", "MSK", "Full",
                    null, null, null, 24500, false)));
        Assert.Equal(400, missingReason.StatusCode);
        Assert.Equal("Give a reason for changing the container number", missingReason.Message);
        Assert.True(missingReason.Errors!.ContainsKey("reason"));

        // Rename with valid reason -> succeeds
        var rename = InventoryContainerValidation.ValidateEdit(
            "GESU1234567",
            new EditContainerRequestDto(
                "gesu 123456 8", "gesu1234567", "OCR misread the container number", "45R1", "40' Reefer", "MSK", "Full",
                null, null, null, 24500, true));
        Assert.True(rename.IsRename);
        Assert.Equal("GESU1234568", rename.ContainerNo);
        Assert.True(rename.IsHazardous);
    }

    [Fact]
    public void InventoryDomain_PreservesExplicitIsoCode_UpdatesDetails_AndTracksAuditPreviousNo()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var entity = InventoryContainer.Create(
            clientId, siteId, "MSCU1234567", "40' Reefer", "MSK", "Full", "Import",
            "In Yard", "A", "A", "01", "G", "ABC Exports", "BKG123", 24500, "SL1", true, now, isoCode: "45R1");

        Assert.Equal("45R1", entity.IsoCode);
        Assert.Equal("G", entity.Tier);
        Assert.True(entity.Hazardous);
        Assert.True(entity.Reefer);

        entity.UpdateDetails(
            newContainerNo: "GESU1234568",
            isoCode: "22G1",
            sizeType: "20' GP",
            line: "ONE",
            fullEmpty: "Empty",
            customerName: "XYZ Corp",
            bookingNo: "BKG999",
            sealNo: "SL999",
            grossWeightKg: 18000,
            hazardous: false,
            now: now.AddMinutes(5));

        Assert.Equal("GESU1234568", entity.ContainerNo);
        Assert.Equal("22G1", entity.IsoCode);
        Assert.Equal("20' GP", entity.SizeType);
        Assert.Equal("ONE", entity.Line);
        Assert.Equal("Empty", entity.FullEmpty);
        Assert.False(entity.Hazardous);
        Assert.False(entity.Reefer);
        Assert.Equal("Renamed", entity.LastAction);

        var audit = InventoryAudit.Create(
            clientId, siteId, "GESU1234568", now, "tester", "ContainerRenamed",
            "Renamed from GESU1234567 to GESU1234568", previousContainerNo: "GESU1234567", reason: "OCR misread");
        Assert.Equal("GESU1234567", audit.PreviousContainerNo);
        Assert.Equal("OCR misread", audit.Reason);
    }

    [Fact]
    public void GateDbContext_MapsInventoryAuditPreviousContainerNoAndReason()
    {
        var options = new DbContextOptionsBuilder<GateDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=postgres;Password=postgres")
            .Options;

        using var context = new GateDbContext(options);
        var auditType = context.Model.FindEntityType(typeof(InventoryAudit));
        Assert.NotNull(auditType);
        Assert.Equal("previous_container_no", auditType.FindProperty(nameof(InventoryAudit.PreviousContainerNo))?.GetColumnName());
        Assert.Equal("reason", auditType.FindProperty(nameof(InventoryAudit.Reason))?.GetColumnName());
    }

    [Fact]
    public async Task Handlers_EnforceInventoryWritePermission_AndForwardBulkAndEditCommands()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var ctx = new FakeRequestContextAccessor(new RequestContext(Guid.NewGuid(), clientId, siteId));
        var repo = new FakeInventoryRepository();

        var bulkHandler = new BulkAddContainersHandler(repo, ctx);
        var bulkResult = await bulkHandler.Handle(
            new BulkAddContainersCommand(new BulkAddContainersRequestDto("containers-dec.xlsx", [])),
            CancellationToken.None);
        Assert.Equal(1, bulkResult.Added);
        Assert.Equal(GatePermissions.InventoryWrite, ctx.LastCheckedPermission);

        var editHandler = new EditContainerHandler(repo, ctx);
        var editResult = await editHandler.Handle(
            new EditContainerCommand(
                "GESU1234567",
                new EditContainerRequestDto("GESU1234568", "GESU1234567", "OCR fix", "45R1", "40' Reefer", "MSK", "Full", null, null, null, 24500, false)),
            CancellationToken.None);
        Assert.Equal("GESU1234568", editResult.ContainerNo);
        Assert.Equal("GESU1234567", repo.LastEditCurrentContainerNo);
        Assert.Equal(GatePermissions.InventoryWrite, ctx.LastCheckedPermission);
    }

    [Fact]
    public async Task ApiExceptionMiddleware_FormatsInventoryApiException_WithMessageAndOptionalErrors()
    {
        // 1. 400 validation error with field errors
        var ctx400 = new DefaultHttpContext();
        ctx400.Response.Body = new MemoryStream();
        var mw400 = new ApiExceptionMiddleware(NullLogger<ApiExceptionMiddleware>.Instance);
        await mw400.InvokeAsync(ctx400, _ => throw InventoryApiException.Validation(
            "Container No must be 4 letters + 7 digits",
            "containerNo",
            "Container No must be 4 letters + 7 digits"));

        ctx400.Response.Body.Position = 0;
        using var doc400 = await JsonDocument.ParseAsync(ctx400.Response.Body);
        Assert.Equal(400, ctx400.Response.StatusCode);
        Assert.Equal("Container No must be 4 letters + 7 digits", doc400.RootElement.GetProperty("message").GetString());
        Assert.Equal("Container No must be 4 letters + 7 digits", doc400.RootElement.GetProperty("errors").GetProperty("containerNo")[0].GetString());

        // 2. 409 conflict without field errors
        var ctx409 = new DefaultHttpContext();
        ctx409.Response.Body = new MemoryStream();
        await mw400.InvokeAsync(ctx409, _ => throw InventoryApiException.Conflict("MSCU1234567 is already in inventory"));

        ctx409.Response.Body.Position = 0;
        using var doc409 = await JsonDocument.ParseAsync(ctx409.Response.Body);
        Assert.Equal(409, ctx409.Response.StatusCode);
        Assert.Equal("MSCU1234567 is already in inventory", doc409.RootElement.GetProperty("message").GetString());
        Assert.False(doc409.RootElement.TryGetProperty("errors", out _));
    }

    [Fact]
    public void EditContainerRequest_DeserializesJsonContainerNoDistinctFromRoute()
    {
        const string json = """
        {
          "containerNo": "GESU1234568",
          "previousContainerNo": "GESU1234567",
          "reason": "OCR misread",
          "isoCode": "45R1",
          "sizeType": "40' Reefer",
          "line": "MSK",
          "fullEmpty": "Full",
          "isHazardous": true
        }
        """;

        var req = JsonSerializer.Deserialize<EditContainerRequest>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        Assert.NotNull(req);
        Assert.Equal("GESU1234568", req.NewContainerNo);
        Assert.Equal("GESU1234567", req.PreviousContainerNo);
        Assert.Equal("45R1", req.IsoCode);
        Assert.True(req.IsHazardous);
    }

    private sealed class FakeRequestContextAccessor(RequestContext ctx) : IRequestContextAccessor
    {
        public string? LastCheckedPermission { get; private set; }

        public RequestContext GetRequiredContext(string permission)
        {
            LastCheckedPermission = permission;
            return ctx;
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission)
        {
            LastCheckedPermission = permission;
            return [ctx];
        }

        public string GetUserName() => "yard-operator";
        public string? GetAuthorizationHeader() => null;
    }

    private sealed class FakeInventoryRepository : IInventoryRepository
    {
        public string? LastEditCurrentContainerNo { get; private set; }

        public Task<BulkAddContainersResponseDto> BulkAddContainersAsync(
            Guid clientId,
            Guid siteId,
            BulkAddContainersRequestDto request,
            string actorName,
            CancellationToken ct)
            => Task.FromResult(new BulkAddContainersResponseDto(1, 0, [new BulkAddContainerRowResultDto(2, "MSCU1234567", true)]));

        public Task<InventoryContainerDto> EditContainerAsync(
            Guid clientId,
            Guid siteId,
            string currentContainerNo,
            EditContainerRequestDto request,
            string actorName,
            CancellationToken ct)
        {
            LastEditCurrentContainerNo = currentContainerNo;
            return Task.FromResult(new InventoryContainerDto(
                Guid.NewGuid().ToString(), request.ContainerNo, request.SizeType, request.IsoCode,
                request.Line, request.FullEmpty, "Import", "Import", "In Yard", null, "In Yard",
                "Renamed", DateTimeOffset.UtcNow, null, 0, 0, "Good", false, null, request.SealNo,
                3800, request.GrossWeightKg, request.CustomerName, "-", request.BookingNo, null, null,
                request.IsHazardous == true, false, false, false, DateTimeOffset.UtcNow));
        }

        public Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(Guid clientId, Guid siteId, Guid currentUserId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDetailDto?> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, Guid currentUserId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventorySummaryDto> GetSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(Guid clientId, Guid siteId, string? location, int top, string? cargoType, string? hazardous, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, bool? inYardOnly, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryLookupsDto> GetLookupsAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerMoveResultDto> MoveContainerAsync(Guid clientId, Guid siteId, string containerNo, MoveContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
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
        public Task<DwellSummaryDto> GetDwellSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? at, int compareDays, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DwellAgingItemDto>> GetDwellAgingAsync(Guid clientId, Guid siteId, int minDays, int limit, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DwellHeatmapItemDto>> GetDwellHeatmapAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDto> AddContainerAsync(Guid clientId, Guid siteId, AddContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> SetContainerStarAsync(Guid clientId, Guid siteId, Guid userId, string containerNo, bool starred, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<SavedFilterDto>> GetSavedFiltersAsync(Guid clientId, Guid siteId, Guid userId, CancellationToken ct) => throw new NotImplementedException();
        public Task<SavedFilterDto> CreateSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, CreateSavedFilterRequestDto request, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> DeleteSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, Guid filterId, CancellationToken ct) => throw new NotImplementedException();
        public Task<byte[]> ExportContainersCsvAsync(Guid clientId, Guid siteId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
    }
}
