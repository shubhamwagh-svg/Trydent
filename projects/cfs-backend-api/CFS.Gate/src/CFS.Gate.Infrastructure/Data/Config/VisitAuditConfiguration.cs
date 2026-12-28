using CFS.Gate.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class VisitAuditConfiguration : IEntityTypeConfiguration<VisitAudit>
{
    public void Configure(EntityTypeBuilder<VisitAudit> entity)
    {
        entity.ToTable("visit_audits");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        EntityConfigurationHelper.ApplySnakeCase(entity);

        entity.Property(x => x.Action).HasColumnName("action").HasMaxLength(50).IsRequired();
        entity.Property(x => x.UserName).HasColumnName("user_name").HasMaxLength(150);
        entity.Property(x => x.Notes).HasColumnName("notes");
        entity.Property(x => x.Changes).HasColumnName("changes").HasColumnType("jsonb");
        entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        entity.Property(x => x.PreviousStatus).HasColumnName("previous_status").HasMaxLength(20);
        entity.Property(x => x.NewStatus).HasColumnName("new_status").HasMaxLength(20);
        entity.Property(x => x.ContainerNumber).HasColumnName("container_number").HasMaxLength(20);
        entity.Property(x => x.ClientUpdatedAt).HasColumnName("client_updated_at");
        entity.Property(x => x.ClientUpdatedBy).HasColumnName("client_updated_by").HasMaxLength(150);
        entity.Property(x => x.Source).HasColumnName("source").HasMaxLength(30);

        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.VisitId, x.CreatedAt });
    }
}
