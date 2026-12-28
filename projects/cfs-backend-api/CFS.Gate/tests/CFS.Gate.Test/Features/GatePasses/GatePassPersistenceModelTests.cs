using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Domain.Exceptions;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.Gate.Test.Features.GatePasses;

public sealed class GatePassPersistenceModelTests
{
    [Fact]
    public void GatePass_Create_InitializesAllFieldsCorrectly()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var partnerId = Guid.NewGuid();
        var pass = GatePass.Create(
            clientId: clientId,
            siteId: siteId,
            gatePassNumber: "GP-2026-9999",
            containerNumber: "MSCU-123456-7",
            containerSize: "40FT",
            cargoStatus: "LOADED",
            cycleType: "IMPORT",
            gateType: "GATE_IN",
            status: "APPROVED",
            partnerId: partnerId,
            partnerCode: "PARTNER-ABC",
            sender: "Sender Co",
            receiver: "Receiver Co",
            now: now);

        Assert.NotEqual(Guid.Empty, pass.Id);
        Assert.Equal(clientId, pass.ClientId);
        Assert.Equal(siteId, pass.SiteId);
        Assert.Equal("GP-2026-9999", pass.GatePassNumber);
        Assert.Equal("MSCU1234567", pass.ContainerNumber); // Normalized
        Assert.Equal("40FT", pass.ContainerSize);
        Assert.Equal("LOADED", pass.CargoStatus);
        Assert.Equal("IMPORT", pass.CycleType);
        Assert.Equal("GATE_IN", pass.GateType);
        Assert.Equal("APPROVED", pass.Status);
        Assert.Equal("APPROVED", pass.GatePassStatus);
        Assert.Equal(partnerId, pass.PartnerId);
        Assert.Equal("PARTNER-ABC", pass.PartnerCode);
        Assert.Equal("Sender Co", pass.Sender);
        Assert.Equal("Receiver Co", pass.Receiver);
        Assert.Equal(now, pass.CreatedAt);
        Assert.Equal(now, pass.UpdatedAt);
    }

    [Fact]
    public void GatePass_Update_UpdatesFieldsAndTimestamp()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var createdTime = DateTimeOffset.UtcNow.AddHours(-1);
        var updatedTime = DateTimeOffset.UtcNow;
        var partnerId = Guid.NewGuid();

        var pass = GatePass.Create(
            clientId, siteId, "GP-123", "MSCU1111111", "20FT", "EMPTY", "EXPORT", "GATE_OUT", "PENDING", "Sender 1", "Receiver 1", createdTime);

        pass.Update(
            containerNumber: "MSCU2222222",
            containerSize: "40FT",
            cargoStatus: "LOADED",
            cycleType: "IMPORT",
            gateType: "GATE_IN",
            status: "APPROVED",
            partnerId: partnerId,
            partnerCode: "PARTNER-XYZ",
            sender: "New Sender",
            receiver: "New Receiver",
            now: updatedTime);

        Assert.Equal("MSCU2222222", pass.ContainerNumber);
        Assert.Equal("40FT", pass.ContainerSize);
        Assert.Equal("LOADED", pass.CargoStatus);
        Assert.Equal("IMPORT", pass.CycleType);
        Assert.Equal("GATE_IN", pass.GateType);
        Assert.Equal("APPROVED", pass.Status);
        Assert.Equal(partnerId, pass.PartnerId);
        Assert.Equal("PARTNER-XYZ", pass.PartnerCode);
        Assert.Equal("New Sender", pass.Sender);
        Assert.Equal("New Receiver", pass.Receiver);
        Assert.Equal(createdTime, pass.CreatedAt);
        Assert.Equal(updatedTime, pass.UpdatedAt);
    }

    [Fact]
    public void GatePass_Cancel_SetsStatusToCancelled()
    {
        var pass = GatePass.Create(
            Guid.NewGuid(), Guid.NewGuid(), "GP-123", "MSCU1111111", "20FT", "EMPTY", "EXPORT", "GATE_OUT", "PENDING", null, null, DateTimeOffset.UtcNow);

        var cancelTime = DateTimeOffset.UtcNow.AddMinutes(5);
        pass.Cancel(cancelTime);

        Assert.Equal("GATEPASS_CANCELLED", pass.Status);
        Assert.Equal(cancelTime, pass.UpdatedAt);
    }

    [Fact]
    public void GateCommandInbox_Create_StoresCorrelationIdAndMetadata()
    {
        var now = DateTimeOffset.UtcNow;
        var inbox = GateCommandInbox.Create("msg-001", "corr-001", "GatePassAction", now);

        Assert.Equal("msg-001", inbox.MessageId);
        Assert.Equal("corr-001", inbox.CorrelationId);
        Assert.Equal("GatePassAction", inbox.Subject);
        Assert.Equal(now, inbox.ProcessedAt);
    }

    [Fact]
    public void GateDbContext_ModelBuilder_MapsGatePassAndInboxCorrectly()
    {
        var options = new DbContextOptionsBuilder<GateDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=postgres;Password=postgres")
            .Options;

        using var context = new GateDbContext(options);
        var model = context.Model;

        var gatePassType = model.FindEntityType(typeof(GatePass));
        Assert.NotNull(gatePassType);
        Assert.Equal("gate_passes", gatePassType.GetTableName());
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.Id)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.ClientId)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.SiteId)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.GatePassNumber)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.ContainerNumber)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.ContainerSize)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.CargoStatus)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.CycleType)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.GateType)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.Status)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.PartnerId)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.PartnerCode)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.CreatedAt)));
        Assert.NotNull(gatePassType.FindProperty(nameof(GatePass.UpdatedAt)));

        var inboxType = model.FindEntityType(typeof(GateCommandInbox));
        Assert.NotNull(inboxType);
        Assert.Equal("gate_command_inbox", inboxType.GetTableName());
        Assert.NotNull(inboxType.FindProperty(nameof(GateCommandInbox.MessageId)));
        Assert.NotNull(inboxType.FindProperty(nameof(GateCommandInbox.CorrelationId)));
        Assert.NotNull(inboxType.FindProperty(nameof(GateCommandInbox.Subject)));
        Assert.NotNull(inboxType.FindProperty(nameof(GateCommandInbox.ProcessedAt)));
    }

    [Fact]
    public void ModelConfiguration_ClientGeneratedIds_ConfiguredWithValueGeneratedNever()
    {
        var options = new DbContextOptionsBuilder<GateDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=postgres;Password=postgres")
            .Options;

        using var context = new GateDbContext(options);
        var model = context.Model;

        var imageIdProp = model.FindEntityType(typeof(GateEventImage))?.FindProperty(nameof(GateEventImage.Id));
        Assert.NotNull(imageIdProp);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, imageIdProp.ValueGenerated);

        var eventContainerIdProp = model.FindEntityType(typeof(GateEventContainer))?.FindProperty(nameof(GateEventContainer.Id));
        Assert.NotNull(eventContainerIdProp);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, eventContainerIdProp.ValueGenerated);

        var visitContainerIdProp = model.FindEntityType(typeof(VisitContainer))?.FindProperty(nameof(VisitContainer.Id));
        Assert.NotNull(visitContainerIdProp);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, visitContainerIdProp.ValueGenerated);

        var gateEventIdProp = model.FindEntityType(typeof(GateEvent))?.FindProperty(nameof(GateEvent.Id));
        Assert.NotNull(gateEventIdProp);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, gateEventIdProp.ValueGenerated);

        var visitIdProp = model.FindEntityType(typeof(Visit))?.FindProperty(nameof(Visit.Id));
        Assert.NotNull(visitIdProp);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, visitIdProp.ValueGenerated);
    }

    [Fact]
    public void GateOut_WhenAddedToExistingTrackedVisit_EntitiesMarkedAsAdded()
    {
        var options = new DbContextOptionsBuilder<GateDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=postgres;Password=postgres")
            .Options;

        using var context = new GateDbContext(options);
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var visit = Visit.Create(clientId, siteId, "VISIT-001", "ONEU5637214", 0.95m, "40", "TRUCK-01", null, null, null, now);
        // Simulate existing visit with GateIn event loaded from database
        var gateIn = visit.AddEvent(GateEventType.GateIn, "SRC-IN", "DEV-01", now, null, "ONEU5637214", 0.95m, "40", "TRUCK-01", null, now);
        var gateInContainer = gateIn.AddContainer("ONEU5637214", 0.95m, "40", "A", now);

        context.Attach(visit);
        // Mark existing entities as Unchanged (as if loaded from DB)
        context.Entry(visit).State = EntityState.Unchanged;
        context.Entry(gateIn).State = EntityState.Unchanged;
        context.Entry(gateInContainer).State = EntityState.Unchanged;

        // Perform GateOut (same as CreateGateEventHandler)
        var gateOut = visit.AddEvent(GateEventType.GateOut, "SRC-OUT", "DEV-01", now, null, "ONEU5637214", 0.95m, "40", "TRUCK-01", null, now);
        var gateOutContainer = gateOut.AddContainer("ONEU5637214", 0.95m, "40", "A", now);

        context.ChangeTracker.DetectChanges();

        Assert.Equal(EntityState.Modified, context.Entry(visit).State); // DepartedAt updated
        Assert.Equal(EntityState.Added, context.Entry(gateOut).State);
        Assert.Equal(EntityState.Added, context.Entry(gateOutContainer).State);
    }
}
