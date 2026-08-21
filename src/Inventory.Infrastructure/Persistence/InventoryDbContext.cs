using Inventory.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Shared.Infrastructure.Idempotency;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Inventory's own database (database-per-service): no other service is allowed
/// to read or write these tables, they must go through messages or the API.
/// </summary>
public class InventoryDbContext : DbContext, IProcessedMessageDbContext
{
    public InventoryDbContext(DbContextOptions<InventoryDbContext> options) : base(options) { }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();

    /// <summary>Deduplication table used by the shared idempotency filter.</summary>
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new ProcessedMessageConfiguration());
    }
}
