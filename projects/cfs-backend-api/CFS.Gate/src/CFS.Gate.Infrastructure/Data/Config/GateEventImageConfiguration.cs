using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class GateEventImageConfiguration : IEntityTypeConfiguration<GateEventImage>
{
    public void Configure(EntityTypeBuilder<GateEventImage> entity)
    {
        entity.ToTable("gate_event_images");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        EntityConfigurationHelper.ApplySnakeCase(entity);
        entity.Property(x => x.ImageType)
            .HasConversion(
                value => value.ToString().ToUpperInvariant(),
                value => Enum.Parse<ImageType>(value, true))
            .HasColumnName("image_type")
            .HasMaxLength(20);
        entity.Property(x => x.CameraId).HasColumnName("camera_id").HasMaxLength(100);
        entity.Property(x => x.GateEventContainerId).HasColumnName("gate_event_container_id");
        entity.Property(x => x.StorageKey).HasColumnName("s3_key").HasMaxLength(1024);
        entity.Property(x => x.ImageUrl).HasColumnName("image_url").HasColumnType("text");
        entity.Property(x => x.ContentType).HasColumnName("content_type").HasMaxLength(100);
        entity.Property(x => x.LegacyData).HasColumnName("image_data").HasColumnType("bytea");
        entity.Property(x => x.Sha256).HasColumnName("sha256").HasColumnType("bytea");
        entity.HasIndex(x => new { x.GateEventContainerId, x.CameraId })
            .IsUnique();
        entity.HasIndex(x => x.StorageKey).IsUnique().HasFilter("s3_key IS NOT NULL");
    }
}
