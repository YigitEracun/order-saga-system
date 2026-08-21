using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Shared.Infrastructure.Idempotency;

/// <summary>EF mapping for <see cref="ProcessedMessage"/>, applied by every service.</summary>
public class ProcessedMessageConfiguration : IEntityTypeConfiguration<ProcessedMessage>
{
    public void Configure(EntityTypeBuilder<ProcessedMessage> builder)
    {
        builder.ToTable("processed_messages");

        // Composite key: the same message may be consumed by more than one consumer.
        builder.HasKey(x => new { x.MessageId, x.ConsumerType });

        builder.Property(x => x.ConsumerType).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ProcessedAtUtc).IsRequired();
    }
}
