using CFS.Gate.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class DeviceEventConfiguration : IEntityTypeConfiguration<DeviceEventRecord>
{
    public void Configure(EntityTypeBuilder<DeviceEventRecord> entity)
    {
        entity.ToTable("device");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        EntityConfigurationHelper.ApplySnakeCase(entity);

        entity.Property(x => x.EventId).HasColumnName("event_id").HasMaxLength(100).IsRequired();
        entity.Property(x => x.DeviceId).HasColumnName("device_id").HasMaxLength(100).IsRequired();
        entity.Property(x => x.Location).HasColumnName("location").HasMaxLength(30).IsRequired();
        entity.Property(x => x.TotalCameras).HasColumnName("total_cameras").IsRequired();
        entity.Property(x => x.CamerasOn).HasColumnName("cameras_on").IsRequired();
        entity.Property(x => x.CamerasOff).HasColumnName("cameras_off").IsRequired();
        entity.Property(x => x.CamerasJson).HasColumnName("cameras_json").HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Timestamp).HasColumnName("timestamp").IsRequired();
        entity.Property(x => x.ReceivedAt).HasColumnName("received_at").IsRequired();

        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.EventId }).IsUnique();
        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.DeviceId, x.Timestamp });
        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.Location, x.Timestamp });
    }
}
