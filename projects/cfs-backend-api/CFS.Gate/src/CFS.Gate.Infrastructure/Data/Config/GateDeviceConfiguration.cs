using CFS.Gate.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;public sealed class GateDeviceConfiguration:IEntityTypeConfiguration<GateDevice>{public void Configure(EntityTypeBuilder<GateDevice> entity){entity.ToTable("gate_devices");entity.HasKey(x=>x.Id);EntityConfigurationHelper.ApplySnakeCase(entity);entity.Property(x=>x.DeviceId).HasColumnName("device_id").HasMaxLength(100);entity.Property(x=>x.Name).HasColumnName("name").HasMaxLength(150);entity.HasIndex(x=>new{x.ClientId,x.SiteId,x.DeviceId}).IsUnique();}}
