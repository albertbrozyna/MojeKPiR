using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MojeKpir.Infrastructure.Messaging.Outbox;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventType).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(500);
        // Kolejność jak w pobieraniu (OutboxRunner): najstarsze pierwsze, bez sortowania całej kolejki.
        builder.HasIndex(x => x.OccurredAt)
            .HasFilter("processed_at IS NULL AND dead_lettered_at IS NULL")
            .HasDatabaseName("ix_outbox_messages_pending");
        builder.HasIndex(x => x.ProcessedAt).HasFilter("processed_at IS NOT NULL AND dead_lettered_at IS NULL").HasDatabaseName("ix_outbox_messages_processed");
    }
}

internal sealed class InboxConsumedConfiguration : IEntityTypeConfiguration<InboxConsumed>
{
    public void Configure(EntityTypeBuilder<InboxConsumed> builder)
    {
        builder.ToTable("inbox_consumed");
        builder.HasKey(x => new { x.MessageId, x.Consumer });
        builder.Property(x => x.Consumer).HasMaxLength(600).IsRequired();
    }
}
