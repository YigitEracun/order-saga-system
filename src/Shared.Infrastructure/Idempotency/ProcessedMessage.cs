namespace Shared.Infrastructure.Idempotency;

/// <summary>
/// One row per message a service has already handled.
///
/// RabbitMQ gives "at least once" delivery: after a network hiccup or a retry the
/// very same message can arrive twice. Reserving stock or charging a card twice
/// would be a real bug, so every consumer records what it processed and skips
/// anything it has seen before.
/// </summary>
public class ProcessedMessage
{
    /// <summary>The transport level MessageId assigned by MassTransit.</summary>
    public Guid MessageId { get; set; }

    /// <summary>
    /// Which consumer handled it. The same message can legitimately be delivered to
    /// several consumers, so uniqueness is per (message, consumer) - not per message.
    /// </summary>
    public string ConsumerType { get; set; } = string.Empty;

    public DateTime ProcessedAtUtc { get; set; }
}
