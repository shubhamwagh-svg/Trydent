using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Application.Visits.Query;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Infrastructure.Repositories;
using Xunit;

namespace CFS.Gate.Test.Features.Reports;

public sealed class SystemAuditReportTests
{
    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId) : IRequestContextAccessor
    {
        public string? LastPermissionChecked { get; private set; }

        public RequestContext GetRequiredContext(string permission)
        {
            LastPermissionChecked = permission;
            return new RequestContext(Guid.NewGuid(), clientId, siteId);
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission)
            => [GetRequiredContext(permission)];
    }

    public class InterceptingProxy<T> : DispatchProxy where T : class
    {
        private Func<MethodInfo, object?[]?, object?>? _handler;

        public static T Create(Func<MethodInfo, object?[]?, object?> handler)
        {
            var proxy = Create<T, InterceptingProxy<T>>();
            ((InterceptingProxy<T>)(object)proxy)._handler = handler;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => _handler?.Invoke(targetMethod!, args);
    }

    [Fact]
    public async Task GetSiteVisitAuditsHandler_EnforcesPermissionClampsPagingAndForwardsFilters()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var from = DateTimeOffset.UtcNow.AddDays(-2);
        var to = DateTimeOffset.UtcNow;

        Guid? capturedClient = null;
        Guid? capturedSite = null;
        int capturedPage = 0;
        int capturedPageSize = 0;
        string? capturedQ = null;

        var repo = InterceptingProxy<IVisitRepository>.Create((method, args) =>
        {
            Assert.Equal(nameof(IVisitRepository.GetSiteAuditsAsync), method.Name);
            capturedClient = (Guid)args![0]!;
            capturedSite = (Guid)args[1]!;
            capturedPage = (int)args[4]!;
            capturedPageSize = (int)args[5]!;
            capturedQ = (string?)args[6];
            return Task.FromResult(new PagedResult<GateEditAuditItemDto>([], capturedPage, capturedPageSize, 0));
        });

        var accessor = new FakeRequestContextAccessor(clientId, siteId);
        var handler = new GetSiteVisitAuditsHandler(repo, accessor);

        var result = await handler.Handle(
            new GetSiteVisitAuditsQuery(from, to, Page: 0, PageSize: 250, Q: "MSCU"),
            CancellationToken.None);

        Assert.Equal(GatePermissions.VisitsRead, accessor.LastPermissionChecked);
        Assert.Equal(clientId, capturedClient);
        Assert.Equal(siteId, capturedSite);
        Assert.Equal(1, capturedPage);
        Assert.Equal(100, capturedPageSize);
        Assert.Equal("MSCU", capturedQ);
        Assert.Equal(0, result.TotalCount);
    }

    [Fact]
    public async Task GetContainerHistoryReportHandler_EnforcesPermissionClampsPagingAndForwardsFilters()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var from = DateTimeOffset.UtcNow.AddDays(-5);
        var to = DateTimeOffset.UtcNow;

        string? capturedStatus = null;
        string? capturedQ = null;
        int capturedPage = 0;
        int capturedPageSize = 0;

        var repo = InterceptingProxy<IInventoryRepository>.Create((method, args) =>
        {
            Assert.Equal(nameof(IInventoryRepository.GetContainerHistoryReportAsync), method.Name);
            capturedQ = (string?)args![4];
            capturedStatus = (string?)args[5];
            capturedPage = (int)args[6]!;
            capturedPageSize = (int)args[7]!;
            return Task.FromResult(new PagedResult<ContainerHistoryReportItemDto>([], capturedPage, capturedPageSize, 0));
        });

        var accessor = new FakeRequestContextAccessor(clientId, siteId);
        var handler = new GetContainerHistoryReportHandler(repo, accessor);

        await handler.Handle(
            new GetContainerHistoryReportQuery(from, to, Q: "TGHU", Status: "IN_YARD", Page: -3, PageSize: 500),
            CancellationToken.None);

        Assert.Equal(GatePermissions.InventoryRead, accessor.LastPermissionChecked);
        Assert.Equal("TGHU", capturedQ);
        Assert.Equal("IN_YARD", capturedStatus);
        Assert.Equal(1, capturedPage);
        Assert.Equal(100, capturedPageSize);
    }

    [Fact]
    public void ParseVisitAuditChange_ExtractsJsonFieldAndStatusFallback()
    {
        var jsonParsed = VisitRepository.ParseVisitAuditChange(
            "MANUAL_CORRECTION",
            "{\"field\":\"containerNumber\",\"oldValue\":\"MSCU1234561\",\"newValue\":\"MSCU1234567\"}",
            null, null, null);
        Assert.Equal("containerNumber", jsonParsed.Field);
        Assert.Equal("MSCU1234561", jsonParsed.OldValue);
        Assert.Equal("MSCU1234567", jsonParsed.NewValue);

        var statusParsed = VisitRepository.ParseVisitAuditChange(
            "STATUS_CHANGE", null, null, "Pending", "Verified");
        Assert.Equal("status", statusParsed.Field);
        Assert.Equal("Pending", statusParsed.OldValue);
        Assert.Equal("Verified", statusParsed.NewValue);
    }

    [Fact]
    public void BuildContainerHistoryReportItems_BuildsChronologicalNewestFirstTimelineAndCountsDropsOnly()
    {
        var now = DateTimeOffset.UtcNow;
        var stepsByContainer = new Dictionary<string, List<(string Kind, DateTimeOffset At, string Title, string? Badge, string? From, string? To, string By)>>(StringComparer.OrdinalIgnoreCase)
        {
            ["TGHU1111111"] =
            [
                ("in", now.AddHours(-5), "Gate In", "OCR 97%", "Terminal gate", "GATE IN", "Camera / EDGE-GATE-1"),
                ("drop", now.AddHours(-4), "Yard drop", null, null, "A-3-2-1", "Ravi Kumar"),
                ("drop", now.AddHours(-2), "Yard drop", null, "A-3-2-1", "B-1-4-1", "Ravi Kumar")
            ],
            ["TEMU2222222"] =
            [
                ("in", now.AddHours(-8), "Gate In", "OCR 95%", "Terminal gate", "GATE IN", "Camera / EDGE-GATE-1"),
                ("out", now.AddHours(-1), "Gate Out", "OCR 95%", null, "GATE OUT", "Camera / EDGE-GATE-2")
            ]
        };

        var invMeta = new Dictionary<string, InventoryContainer>(StringComparer.OrdinalIgnoreCase);

        var inYard = InventoryRepository.BuildContainerHistoryReportItems(
            stepsByContainer, invMeta, now.AddHours(-10), now, status: "IN_YARD", containerFilter: null);

        var c1 = Assert.Single(inYard);
        Assert.Equal("TGHU1111111", c1.ContainerNo);
        Assert.False(c1.Departed);
        Assert.Equal("B-1-4-1", c1.LastLocation);
        Assert.Equal("Yard drop", c1.LastEvent);
        Assert.Equal(2, c1.Moves);
        Assert.Equal(3, c1.Steps.Count);
        Assert.Equal(3, c1.Steps[0].Seq); // Newest first
        Assert.Equal("A-3-2-1 → B-1-4-1", c1.Steps[0].Path);
        Assert.Equal("GATE IN → A-3-2-1", c1.Steps[1].Path);
        Assert.Equal(1, c1.Steps[2].Seq);
        Assert.Equal("OCR 97%", c1.Steps[2].Badge);

        var departed = InventoryRepository.BuildContainerHistoryReportItems(
            stepsByContainer, invMeta, now.AddHours(-10), now, status: "DEPARTED", containerFilter: null);

        var c2 = Assert.Single(departed);
        Assert.Equal("TEMU2222222", c2.ContainerNo);
        Assert.True(c2.Departed);
        Assert.Equal(0, c2.Moves);
        Assert.Equal("GATE IN → GATE OUT", c2.Steps[0].Path);
    }
}
