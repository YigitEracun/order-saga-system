using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Payment.Domain.Entities;

namespace Payment.Infrastructure.Persistence.Configurations;

public class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("payments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.FailureReason).HasMaxLength(500);

        // One payment attempt per order: the unique index makes a duplicated
        // PaymentRequested impossible to charge twice, even if everything else fails.
        builder.HasIndex(x => x.OrderId).IsUnique();
    }
}
