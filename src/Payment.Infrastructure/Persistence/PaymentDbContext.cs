using Microsoft.EntityFrameworkCore;
using Payment.Domain.Entities;
using Shared.Infrastructure.Idempotency;

namespace Payment.Infrastructure.Persistence;

/// <summary>Payment's own database - separate from Order and Inventory by design.</summary>
public class PaymentDbContext : DbContext, IProcessedMessageDbContext
{
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options) { }

    public DbSet<PaymentTransaction> Payments => Set<PaymentTransaction>();

    /// <summary>Deduplication table used by the shared idempotency filter.</summary>
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new ProcessedMessageConfiguration());
    }
}
