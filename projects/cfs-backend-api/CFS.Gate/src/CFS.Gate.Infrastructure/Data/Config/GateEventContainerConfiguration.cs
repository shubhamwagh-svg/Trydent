using CFS.Gate.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class GateEventContainerConfiguration : IEntityTypeConfiguration<GateEventContainer>
{
    public void Configure(EntityTypeBuilder<GateEventContainer> entity)
    {
        entity.ToTable("gate_event_containers");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        EntityConfigurationHelper.ApplySnakeCase(entity);
        entity.HasAlternateKey(x => new { x.Id, x.ClientId, x.SiteId });
        entity.Property(x => x.DetectedContainerNumber).HasColumnName("detected_container_number").HasMaxLength(20);
        entity.Property(x => x.DetectedContainerConfidence).HasColumnName("detected_container_confidence").HasPrecision(5, 4);
        entity.Property(x => x.DetectedContainerSize).HasColumnName("detected_container_size").HasMaxLength(10);
        entity.Property(x => x.Position).HasColumnName("position").HasMaxLength(20);
        entity.Property(x => x.IsGatePassCreated).HasColumnName("is_gate_pass_created");
        entity.Property(x => x.RawOcrContainerNumber).HasColumnName("raw_ocr_container_number").HasMaxLength(20);
        entity.HasIndex(x => new { x.GateEventId, x.DetectedContainerNumber }).IsUnique();

        entity.HasMany(x => x.Images)
            .WithOne()
            .HasForeignKey(x => x.GateEventContainerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
