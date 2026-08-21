using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Order.Infrastructure.Sagas;

namespace Order.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF mapping for the saga instance table. A saga instance is just an entity whose
/// primary key is the CorrelationId, so a plain IEntityTypeConfiguration is enough.
/// </summary>
public class OrderStateConfiguration : IEntityTypeConfiguration<OrderState>
{
    public void Configure(EntityTypeBuilder<OrderState> builder)
    {
        builder.ToTable("order_saga_state");

        // MassTransit correlates every event of one order to this key.
        builder.HasKey(x => x.CorrelationId);
        builder.Property(x => x.CorrelationId).ValueGeneratedNever();

        builder.Property(x => x.CurrentState).HasMaxLength(64).IsRequired();
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.FailureReason).HasMaxLength(500);
    }
}
