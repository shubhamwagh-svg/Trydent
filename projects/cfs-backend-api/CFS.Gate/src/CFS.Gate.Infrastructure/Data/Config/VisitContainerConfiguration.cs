using CFS.Gate.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class VisitContainerConfiguration : IEntityTypeConfiguration<VisitContainer>
{
    public void Configure(EntityTypeBuilder<VisitContainer> entity)
    {
        entity.ToTable("visit_containers");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        EntityConfigurationHelper.ApplySnakeCase(entity);
        entity.Property(x => x.ContainerNumber).HasColumnName("container_number").HasMaxLength(20);
        entity.Property(x => x.ContainerNumberConfidence).HasColumnName("container_number_confidence").HasPrecision(5, 4);
        entity.Property(x => x.ContainerSize).HasColumnName("container_size").HasMaxLength(10);
        entity.Property(x => x.Position).HasColumnName("position").HasMaxLength(20);
        entity.HasIndex(x => new { x.VisitId, x.ContainerNumber }).IsUnique();
        entity.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNumber });
    }
}
