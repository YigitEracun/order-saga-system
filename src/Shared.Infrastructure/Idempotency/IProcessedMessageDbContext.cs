using Microsoft.EntityFrameworkCore;

namespace Shared.Infrastructure.Idempotency;

/// <summary>
/// Implemented by each service's DbContext so the shared idempotency code can
/// write into that service's own database without knowing anything else about it.
/// </summary>
public interface IProcessedMessageDbContext
{
    DbSet<ProcessedMessage> ProcessedMessages { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
