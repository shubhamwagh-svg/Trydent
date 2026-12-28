using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class GateEventConfiguration : IEntityTypeConfiguration<GateEvent>
{
    public void Configure(EntityTypeBuilder<GateEvent> entity)
    {
        entity.ToTable("gate_events");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        EntityConfigurationHelper.ApplySnakeCase(entity);
        entity.HasAlternateKey(x => new { x.Id, x.ClientId, x.SiteId });
        entity.Property(x => x.EventType)
            .HasConversion(
                value => value == GateEventType.GateIn ? "GATE_IN" : "GATE_OUT",
                value => value == "GATE_IN" ? GateEventType.GateIn : GateEventType.GateOut)
            .HasColumnName("event_type")
            .HasMaxLength(10);
        entity.Property(x => x.SourceEventId).HasColumnName("source_event_id").HasMaxLength(120);
        entity.Property(x => x.DeviceId).HasColumnName("device_id").HasMaxLength(100);
        entity.Property(x => x.DetectedContainerNumber).HasColumnName("detected_container_number").HasMaxLength(20);
        entity.Property(x => x.DetectedContainerConfidence).HasColumnName("detected_container_confidence").HasPrecision(5, 4);
        entity.Property(x => x.DetectedContainerSize).HasColumnName("detected_container_size").HasMaxLength(10);
        entity.Property(x => x.DetectedTruckNumber).HasColumnName("detected_truck_number").HasMaxLength(30);
        entity.Property(x => x.DetectedTruckConfidence).HasColumnName("detected_truck_confidence").HasPrecision(5, 4);
        entity.Property(x => x.IsGatePassCreated).HasColumnName("is_gate_pass_created");
        entity.Property(x => x.RawOcrContainerNumber).HasColumnName("raw_ocr_container_number").HasMaxLength(20);
        entity.Property(x => x.GateStatus).HasColumnName("gate_status").HasMaxLength(20);
        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.VisitId, x.EventType }).IsUnique();
        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.SourceEventId }).IsUnique();

        entity.HasMany(x => x.Containers)
            .WithOne()
            .HasForeignKey(x => new { x.GateEventId, x.ClientId, x.SiteId })
            .HasPrincipalKey(x => new { x.Id, x.ClientId, x.SiteId })
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Images)
            .WithOne()
            .HasForeignKey(x => new { x.GateEventId, x.ClientId, x.SiteId })
            .HasPrincipalKey(x => new { x.Id, x.ClientId, x.SiteId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
