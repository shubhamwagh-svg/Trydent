using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits.Command;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using Xunit;

namespace CFS.Gate.Test.Features.Visits;

public sealed class CorrectVisitAuditTests
{
    [Fact]
    public void Visit_ApplyCorrection_UpdatesFieldsAndTracksEditor()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var userName = "admin@prosperinfotech.com";
        var now = DateTimeOffset.UtcNow;

        var visit = Visit.Create(
            clientId,
            siteId,
            "VIS-001",
            "OLD1234567",
            0.95m,
            "20",
            "MH12AA1111",
            0.90m,
            "Driver A",
            "ID-1",
            now);

        visit.AddContainer("OLD1234567", 0.95m, "20", "FRONT", now);

        // Apply correction
        visit.ApplyCorrection(
            "NEW7654321",
            "40",
            "MH12BB2222",
            "SEAL-999",
            "Correction from physical gate document",
            userId,
            userName,
            now);

        Assert.Equal("NEW7654321", visit.ContainerNumber);
        Assert.Equal("40", visit.ContainerSize);
        Assert.Equal("MH12BB2222", visit.TruckNumber);
        Assert.Equal("SEAL-999", visit.SealNo);
        Assert.Equal("Correction from physical gate document", visit.Notes);
        Assert.Equal(userId, visit.LastEditedByUserId);
        Assert.Equal(userName, visit.LastEditedByUserName);
        Assert.Equal(now, visit.LastEditedAt);

        // Synchronized child container
        var child = Assert.Single(visit.Containers);
        Assert.Equal("NEW7654321", child.ContainerNumber);
        Assert.Equal("40", child.ContainerSize);
        Assert.Equal("SEAL-999", child.SealNo);
        Assert.Equal("Correction from physical gate document", child.Notes);
    }

    [Fact]
    public void VisitAudit_Create_ConstructsValidAuditEntry()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var visitId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var audit = VisitAudit.Create(
            clientId,
            siteId,
            visitId,
            userId,
            "Akshay Operator",
            "MANUAL_CORRECTION",
            "Updated container and truck number",
            "{\"containerNumber\":{\"old\":\"AAA\",\"new\":\"BBB\"}}",
            now);

        Assert.NotNull(audit);
        Assert.Equal(clientId, audit.ClientId);
        Assert.Equal(siteId, audit.SiteId);
        Assert.Equal(visitId, audit.VisitId);
        Assert.Equal(userId, audit.UserId);
        Assert.Equal("Akshay Operator", audit.UserName);
        Assert.Equal("MANUAL_CORRECTION", audit.Action);
        Assert.Equal("Updated container and truck number", audit.Notes);
        Assert.Equal("{\"containerNumber\":{\"old\":\"AAA\",\"new\":\"BBB\"}}", audit.Changes);
        Assert.Equal(now, audit.CreatedAt);
    }

    [Fact]
    public async Task Handler_ResolvesUserAndCreatesAuditEntry()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var userName = "editor@smartyard.com";
        var now = DateTimeOffset.UtcNow;

        var fakeContext = new FakeRequestContextAccessor(
            new RequestContext(userId, clientId, siteId),
            userName);

        var visit = Visit.Create(
            clientId,
            siteId,
            "VIS-002",
            "OLD1111111",
            0.95m,
            "20",
            "MH12AA1111",
            0.90m,
            "Driver B",
            "ID-2",
            now);

        var fakeRepo = new FakeVisitRepository(visit);
        var fakeUow = new FakeUnitOfWork();

        var handler = new CorrectVisitCommandHandler(fakeRepo, fakeUow, fakeContext);

        var command = new CorrectVisitCommand(
            visit.Id.ToString(), // Pass Visit GUID as requested!
            "NEW2222222",
            "40",
            "MH12BB9999",
            "SEAL-888",
            "Updated based on manifest");

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(1, fakeUow.SaveCount);
        Assert.NotNull(fakeRepo.AddedAudit);
        Assert.Equal(visit.Id, fakeRepo.AddedAudit.VisitId);
        Assert.Equal(userId, fakeRepo.AddedAudit.UserId);
        Assert.Equal(userName, fakeRepo.AddedAudit.UserName);
        Assert.Equal("Updated based on manifest", fakeRepo.AddedAudit.Notes);

        // Verify changes json contains the diff
        using var doc = JsonDocument.Parse(fakeRepo.AddedAudit.Changes!);
        Assert.True(doc.RootElement.TryGetProperty("containerNumber", out var cProp));
        Assert.Equal("OLD1111111", cProp.GetProperty("old").GetString());
        Assert.Equal("NEW2222222", cProp.GetProperty("new").GetString());

        Assert.True(doc.RootElement.TryGetProperty("truckNumber", out var tProp));
        Assert.Equal("MH12AA1111", tProp.GetProperty("old").GetString());
        Assert.Equal("MH12BB9999", tProp.GetProperty("new").GetString());
    }

    private sealed class FakeRequestContextAccessor(RequestContext context, string userName) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext(string permission)
        {
            Assert.Equal(GatePermissions.GateEventsCreate, permission);
            return context;
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => [context];
        public string GetUserName() => userName;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(1);
        }

        public void ClearTracking() { }
    }

    private sealed class FakeVisitRepository(Visit visit) : IVisitRepository
    {
        public VisitAudit? AddedAudit { get; private set; }

        public Task<Visit?> GetForUpdateAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken)
        {
            return Task.FromResult<Visit?>(visit);
        }

        public Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken)
        {
            var dto = new VisitDetailsDto(
                visit.Id,
                visit.VisitNumber,
                visit.ContainerNumber,
                visit.ContainerNumberConfidence,
                visit.ContainerSize,
                visit.TruckNumber,
                visit.TruckNumberConfidence,
                visit.DriverName,
                visit.DriverExternalId,
                "InYard",
                visit.ArrivedAt,
                visit.DepartedAt,
                visit.CreatedAt,
                visit.UpdatedAt,
                [],
                [],
                "OCR",
                null,
                "Pending",
                null,
                null,
                "Approved",
                null,
                null,
                null,
                visit.SealNo,
                visit.Notes,
                null,
                null,
                null,
                null,
                null,
                null,
                false,
                false,
                false,
                null,
                null,
                false,
                visit.LastEditedByUserId,
                visit.LastEditedByUserName,
                visit.LastEditedAt,
                AddedAudit != null ? [new VisitAuditDto(AddedAudit.Id, AddedAudit.VisitId, AddedAudit.UserId, AddedAudit.UserName, AddedAudit.Action, AddedAudit.Notes, AddedAudit.Changes, AddedAudit.CreatedAt)] : []);

            return Task.FromResult<VisitDetailsDto?>(dto);
        }

        public void AddAudit(VisitAudit audit)
        {
            AddedAudit = audit;
        }

        public void Add(Visit visit) => throw new NotImplementedException();
        public Task<Visit?> GetVisitByEventIdAsync(Guid clientId, Guid siteId, Guid eventId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<GateEvent?> GetEventAsync(Guid clientId, Guid siteId, string visitNumber, GateEventType eventType, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<GateEvent?> GetEventBySourceIdAsync(Guid clientId, Guid siteId, string sourceEventId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PagedResult<VisitListItemDto>> SearchAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(Guid clientId, Guid siteId, GateMovementReportCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<StoredImageDto?> GetImageAsync(Guid clientId, Guid siteId, string visitNumber, Guid imageId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<GateCountsDto> GetGateCountsAsync(Guid clientId, Guid siteId, Guid userId, DateTimeOffset? targetDate, bool filterByUser, CancellationToken cancellationToken) => throw new NotImplementedException();
    }
}
