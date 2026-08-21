using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Shared.Infrastructure.Idempotency;

/// <summary>
/// A MassTransit consume filter that runs around EVERY consumer in the service.
///
/// This is the "generic behaviour" that keeps idempotency out of the consumers:
///   1. look up (MessageId, MessageType) in the processed_messages table
///   2. already there  -> swallow the message, the consumer never runs
///   3. not there yet  -> stage the dedup row, run the consumer, make sure it is saved
///
/// The dedup row is *staged before* the consumer runs so that the consumer's own
/// SaveChangesAsync commits the business change and the dedup row in one single
/// transaction. Without that, a crash in between would leave the work done but the
/// message not marked, and a redelivery would do the work twice.
///
/// It reaches the database through IProcessedMessageDbContext, which each service
/// maps onto its own DbContext, so every service deduplicates in its own database.
/// </summary>
public class IdempotencyFilter<TMessage> : IFilter<ConsumeContext<TMessage>>
    where TMessage : class
{
    private readonly IProcessedMessageDbContext _dbContext;
    private readonly ILogger<IdempotencyFilter<TMessage>> _logger;

    public IdempotencyFilter(IProcessedMessageDbContext dbContext, ILogger<IdempotencyFilter<TMessage>> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task Send(ConsumeContext<TMessage> context, IPipe<ConsumeContext<TMessage>> next)
    {
        var messageId = context.MessageId;

        // Without a MessageId there is nothing to deduplicate on. MassTransit always
        // sets one for messages we publish/send, so this is only a safety net.
        if (messageId is null)
        {
            await next.Send(context);
            return;
        }

        // In this system each service has at most one consumer per message type,
        // so the message type name identifies "who handled it".
        var messageType = typeof(TMessage).Name;

        var alreadyProcessed = await _dbContext.ProcessedMessages
            .AsNoTracking()
            .AnyAsync(x => x.MessageId == messageId.Value && x.ConsumerType == messageType,
                context.CancellationToken);

        if (alreadyProcessed)
        {
            _logger.LogWarning(
                "Duplicate message skipped. MessageId={MessageId} MessageType={MessageType} CorrelationId={CorrelationId}",
                messageId, messageType, context.CorrelationId);
            return;
        }

        // Staged, not saved: the consumer's SaveChangesAsync will flush this too.
        var processed = new ProcessedMessage
        {
            MessageId = messageId.Value,
            ConsumerType = messageType,
            ProcessedAtUtc = DateTime.UtcNow
        };
        _dbContext.ProcessedMessages.Add(processed);

        try
        {
            await next.Send(context);

            // Consumers that touch no data (or chose not to save) still need marking.
            if (_dbContext.ProcessedMessages.Entry(processed).State == EntityState.Added)
            {
                await _dbContext.SaveChangesAsync(context.CancellationToken);
            }
        }
        catch (DbUpdateException)
        {
            // Two deliveries raced each other and both got past the check above.
            // The primary key stopped the loser - which is exactly what we want.
            _logger.LogWarning(
                "Concurrent duplicate detected for MessageId={MessageId} MessageType={MessageType}",
                messageId, messageType);
        }
    }

    public void Probe(ProbeContext context) => context.CreateFilterScope("idempotency");
}
