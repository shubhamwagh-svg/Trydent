using CFS.Gate.Domain.Entities.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config.Inventory;

public sealed class HighRiskContainerConfiguration : IEntityTypeConfiguration<HighRiskContainer>
{
    public void Configure(EntityTypeBuilder<HighRiskContainer> builder)
    {
        builder.ToTable("high_risk_containers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ClientId).HasColumnName("client_id");
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(32).IsRequired();
        builder.Property(x => x.Category).HasColumnName("category").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Subject).HasColumnName("subject").HasMaxLength(200);
        builder.Property(x => x.EmailsJson).HasColumnName("emails_json").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(500);
        builder.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").HasMaxLength(120).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Property(x => x.RemovedBy).HasColumnName("removed_by").HasMaxLength(120);
        builder.Property(x => x.RemovedAt).HasColumnName("removed_at");

        builder.HasIndex(x => new { x.SiteId, x.ContainerNo }).IsUnique();
        builder.HasIndex(x => new { x.SiteId, x.IsActive, x.CreatedAt });
    }
}

public sealed class HighRiskContainerLogConfiguration : IEntityTypeConfiguration<HighRiskContainerLog>
{
    public void Configure(EntityTypeBuilder<HighRiskContainerLog> builder)
    {
        builder.ToTable("high_risk_container_logs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.HighRiskId).HasColumnName("high_risk_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(32).IsRequired();
        builder.Property(x => x.Action).HasColumnName("action").HasMaxLength(64).IsRequired();
        builder.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(64);
        builder.Property(x => x.PerformedBy).HasColumnName("performed_by").HasMaxLength(120).IsRequired();
        builder.Property(x => x.Details).HasColumnName("details").HasColumnType("text").IsRequired();
        builder.Property(x => x.MailSent).HasColumnName("mail_sent");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => new { x.SiteId, x.ContainerNo, x.CreatedAt });
        builder.HasIndex(x => new { x.HighRiskId, x.CreatedAt });
        builder.HasOne<HighRiskContainer>()
            .WithMany()
            .HasForeignKey(x => x.HighRiskId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class HighRiskAlertDeliveryConfiguration : IEntityTypeConfiguration<HighRiskAlertDelivery>
{
    public void Configure(EntityTypeBuilder<HighRiskAlertDelivery> builder)
    {
        builder.ToTable("high_risk_alert_deliveries");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.HighRiskId).HasColumnName("high_risk_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(32).IsRequired();
        builder.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(64).IsRequired();
        builder.Property(x => x.EventAt).HasColumnName("event_at").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(24).IsRequired();
        builder.Property(x => x.RecipientsJson).HasColumnName("recipients_json").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ErrorMessage).HasColumnName("error_message").HasColumnType("text");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => new { x.SiteId, x.Status, x.EventAt });
        builder.HasIndex(x => new { x.SiteId, x.ContainerNo, x.EventAt });
        builder.HasOne<HighRiskContainer>()
            .WithMany()
            .HasForeignKey(x => x.HighRiskId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
