using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.Integration.Infrastructure.Data;

public sealed class IntegrationDbContext(DbContextOptions<IntegrationDbContext> options)
    : DbContext(options), IUnitOfWork
{
    public DbSet<IntegrationPartner> Partners => Set<IntegrationPartner>();
    public DbSet<PartnerSubscription> Subscriptions => Set<PartnerSubscription>();
    public DbSet<InboundMessage> InboundMessages => Set<InboundMessage>();
    public DbSet<GatePassRecord> GatePassRecords => Set<GatePassRecord>();
    public DbSet<IntegrationOutboxMessage> OutboxMessages => Set<IntegrationOutboxMessage>();
    public DbSet<OutboundEvent> OutboundEvents => Set<OutboundEvent>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<WebhookAttempt> WebhookAttempts => Set<WebhookAttempt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("public");

        modelBuilder.Entity<IntegrationPartner>(b =>
        {
            b.ToTable("integration_partners");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(100).IsRequired();
            b.HasIndex(x => x.Code).IsUnique();
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.ExpectedSender).HasMaxLength(100).IsRequired();
            b.Property(x => x.ExpectedReceiver).HasMaxLength(100).IsRequired();
            b.Property(x => x.ApiKeySha256).HasMaxLength(64).IsRequired();
            b.Property(x => x.CallbackUrl).HasMaxLength(2048);
            b.Property(x => x.WebhookSecretName).HasMaxLength(200);
            b.Property(x => x.ApiKeyHeaderName).HasMaxLength(100);
            b.Property(x => x.WebhookAuthType).HasConversion<string>().HasMaxLength(30);
        });

        modelBuilder.Entity<PartnerSubscription>(b =>
        {
            b.ToTable("partner_subscriptions");
            b.HasKey(x => x.Id);
            b.Property(x => x.EventType).HasMaxLength(100).IsRequired();
            b.HasIndex(x => new { x.PartnerId, x.EventType }).IsUnique();
        });

        modelBuilder.Entity<InboundMessage>(b =>
        {
            b.ToTable("inbound_messages");
            b.HasKey(x => x.Id);
            b.Property(x => x.ExternalMessageId).HasMaxLength(200).IsRequired();
            b.Property(x => x.MessageType).HasMaxLength(100).IsRequired();
            b.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.PayloadSha256).HasMaxLength(64).IsRequired();
            b.Property(x => x.CorrelationId).HasMaxLength(100).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            b.HasIndex(x => new { x.PartnerId, x.ExternalMessageId }).IsUnique();
        });

        modelBuilder.Entity<GatePassRecord>(b =>
        {
            b.ToTable("gate_pass_records");
            b.HasKey(x => x.Id);
            b.Property(x => x.GatePassNumber).HasMaxLength(100).IsRequired();
            b.Property(x => x.ContainerNumber).HasMaxLength(20).IsRequired();
            b.Property(x => x.ContainerSize).HasMaxLength(10).IsRequired();
            b.Property(x => x.CargoStatus).HasMaxLength(30).IsRequired();
            b.Property(x => x.CycleType).HasMaxLength(30).IsRequired();
            b.Property(x => x.GateType).HasMaxLength(30).IsRequired();
            b.Property(x => x.GatePassStatus).HasMaxLength(40).IsRequired();
            b.Property(x => x.ContainerType).HasMaxLength(20);
            b.Property(x => x.MovementCategory).HasMaxLength(50);
            b.Property(x => x.SpecialHandling).HasMaxLength(100);
            b.HasIndex(x => new { x.PartnerId, x.GatePassNumber }).IsUnique();
        });

        modelBuilder.Entity<IntegrationOutboxMessage>(b =>
        {
            b.ToTable("integration_outbox");
            b.HasKey(x => x.Id);
            b.Property(x => x.Destination).HasMaxLength(200).IsRequired();
            b.Property(x => x.Subject).HasMaxLength(100).IsRequired();
            b.Property(x => x.MessageId).HasMaxLength(100).IsRequired();
            b.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.CorrelationId).HasMaxLength(100).IsRequired();
            b.HasIndex(x => x.MessageId).IsUnique();
            b.HasIndex(x => new { x.PublishedAt, x.NextAttemptAt });
        });

        modelBuilder.Entity<OutboundEvent>(b =>
        {
            b.ToTable("outbound_events");
            b.HasKey(x => x.Id);
            b.Property(x => x.EventId).HasMaxLength(100).IsRequired();
            b.Property(x => x.EventType).HasMaxLength(100).IsRequired();
            b.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(x => x.EventId).IsUnique();
        });

        modelBuilder.Entity<WebhookDelivery>(b =>
        {
            b.ToTable("webhook_deliveries");
            b.HasKey(x => x.Id);
            b.Property(x => x.EventId).HasMaxLength(100).IsRequired();
            b.Property(x => x.EventType).HasMaxLength(100).IsRequired();
            b.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            b.HasIndex(x => new { x.PartnerId, x.EventId }).IsUnique();
            b.HasIndex(x => new { x.Status, x.NextAttemptAt });
        });

        modelBuilder.Entity<WebhookAttempt>(b =>
        {
            b.ToTable("webhook_attempts");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.DeliveryId, x.AttemptNumber }).IsUnique();
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default) => base.SaveChangesAsync(ct);
    public void ClearTracking() => ChangeTracker.Clear();
}
