using CFS.Gate.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;

public sealed class GateCommandInboxConfiguration : IEntityTypeConfiguration<GateCommandInbox>
{
    public void Configure(EntityTypeBuilder<GateCommandInbox> builder)
    {
        builder.ToTable("gate_command_inbox");

        builder.HasKey(x => x.MessageId);

        builder.Property(x => x.MessageId)
            .HasColumnName("message_id")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.CorrelationId)
            .HasColumnName("correlation_id")
            .HasMaxLength(100);

        builder.Property(x => x.Subject)
            .HasColumnName("subject")
            .HasMaxLength(100);

        builder.Property(x => x.ProcessedAt)
            .HasColumnName("processed_at")
            .IsRequired();
    }
}
