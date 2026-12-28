using CFS.Gate.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class VisitConfiguration : IEntityTypeConfiguration<Visit>
{
    public void Configure(EntityTypeBuilder<Visit> entity)
    {
        entity.ToTable("visits");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        EntityConfigurationHelper.ApplySnakeCase(entity);
        entity.HasAlternateKey(x => new { x.Id, x.ClientId, x.SiteId });
        entity.Property(x => x.VisitNumber).HasColumnName("visit_number").HasMaxLength(50);
        entity.Property(x => x.ContainerNumber).HasColumnName("container_number").HasMaxLength(20);
        entity.Property(x => x.ContainerNumberConfidence).HasColumnName("container_number_confidence").HasPrecision(5, 4);
        entity.Property(x => x.ContainerSize).HasColumnName("container_size").HasMaxLength(10);
        entity.Property(x => x.TruckNumber).HasColumnName("truck_number").HasMaxLength(30);
        entity.Property(x => x.TruckNumberConfidence).HasColumnName("truck_number_confidence").HasPrecision(5, 4);
        entity.Property(x => x.DriverName).HasColumnName("driver_name").HasMaxLength(150);
        entity.Property(x => x.DriverExternalId).HasColumnName("driver_external_id").HasMaxLength(50);
        entity.Property(x => x.LastEditedByUserId).HasColumnName("last_edited_by_user_id");
        entity.Property(x => x.LastEditedByUserName).HasColumnName("last_edited_by_user_name").HasMaxLength(150);
        entity.Property(x => x.LastEditedAt).HasColumnName("last_edited_at");
        entity.Property(x => x.GateStatus).HasColumnName("gate_status").HasMaxLength(20).HasDefaultValue("Active").IsRequired();
        entity.Property(x => x.ReviewStatus).HasColumnName("review_status").HasMaxLength(30).IsRequired(false);
        entity.Property(x => x.ReviewedByUserName).HasColumnName("reviewed_by_user_name").HasMaxLength(150);
        entity.Property(x => x.DriverMobile).HasColumnName("driver_mobile").HasMaxLength(50);
        entity.Property(x => x.Transporter).HasColumnName("transporter").HasMaxLength(150);
        entity.Ignore(x => x.Status);
        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.VisitNumber }).IsUnique();
        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.GateStatus });

        entity.HasMany(x => x.Containers)
            .WithOne()
            .HasForeignKey(x => new { x.VisitId, x.ClientId, x.SiteId })
            .HasPrincipalKey(x => new { x.Id, x.ClientId, x.SiteId })
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Events)
            .WithOne()
            .HasForeignKey(x => new { x.VisitId, x.ClientId, x.SiteId })
            .HasPrincipalKey(x => new { x.Id, x.ClientId, x.SiteId })
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Audits)
            .WithOne()
            .HasForeignKey(x => new { x.VisitId, x.ClientId, x.SiteId })
            .HasPrincipalKey(x => new { x.Id, x.ClientId, x.SiteId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
