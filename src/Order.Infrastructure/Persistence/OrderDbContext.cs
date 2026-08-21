using MassTransit;
using Microsoft.EntityFrameworkCore;
using Order.Infrastructure.Sagas;
using Shared.Infrastructure.Idempotency;

namespace Order.Infrastructure.Persistence;

/// <summary>
/// Order's own database. It holds four different kinds of table:
///   - the business data (orders, order_items)
///   - the saga instances (order_saga_state)
///   - the MassTransit transactional outbox/inbox tables
///   - the deduplication table used by the shared idempotency filter
/// </summary>
public class OrderDbContext : DbContext, IProcessedMessageDbContext
{
    public OrderDbContext(DbContextOptions<OrderDbContext> options) : base(options) { }

    public DbSet<Domain.Entities.Order> Orders => Set<Domain.Entities.Order>();
    public DbSet<Domain.Entities.OrderItem> OrderItems => Set<Domain.Entities.OrderItem>();

    public DbSet<OrderState> OrderSagaStates => Set<OrderState>();

    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new ProcessedMessageConfiguration());


        // Transactional outbox/inbox tables. These are what make "save the order and
        // publish the event" a single atomic operation - see the README.
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}
