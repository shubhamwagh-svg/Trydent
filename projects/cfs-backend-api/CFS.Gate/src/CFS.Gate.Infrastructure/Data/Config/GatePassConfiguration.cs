using CFS.Gate.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class GatePassConfiguration : IEntityTypeConfiguration<GatePass>
{
    public void Configure(EntityTypeBuilder<GatePass> builder)
    {
        builder.ToTable("gate_passes");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.GatePassNumber).HasColumnName("gate_pass_number").HasMaxLength(50).IsRequired();
        builder.Property(x => x.ContainerNumber).HasColumnName("container_number").HasMaxLength(20).IsRequired();
        builder.Property(x => x.ContainerSize).HasColumnName("container_size").HasMaxLength(10);
        builder.Property(x => x.CargoStatus).HasColumnName("cargo_status").HasMaxLength(30);
        builder.Property(x => x.CycleType).HasColumnName("cycle_type").HasMaxLength(30);
        builder.Property(x => x.GateType).HasColumnName("gate_type").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
        builder.Property(x => x.PartnerId).HasColumnName("partner_id");
        builder.Property(x => x.PartnerCode).HasColumnName("partner_code").HasMaxLength(50);
        builder.Property(x => x.Sender).HasColumnName("sender").HasMaxLength(150);
        builder.Property(x => x.Receiver).HasColumnName("receiver").HasMaxLength(150);
        builder.Property(x => x.ContainerType).HasColumnName("container_type").HasMaxLength(20);
        builder.Property(x => x.MovementCategory).HasColumnName("movement_category").HasMaxLength(50);
        builder.Property(x => x.SpecialHandling).HasColumnName("special_handling").HasMaxLength(100);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Property(x => x.IsDeleted).HasColumnName("is_deleted");

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.GatePassNumber }).IsUnique();
        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNumber });
        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.Status });
    }
}
