using MassTransit;

namespace Shared.Infrastructure.Messaging;

/// <summary>Retry and error-handling defaults shared by all services.</summary>
public static class MassTransitDefaults
{
    /// <summary>
    /// Three retries with exponential backoff (~1s, 2s, 4s).
    ///
    /// Retrying helps with transient problems: the database was briefly unreachable,
    /// another service was restarting, a deadlock. When all attempts fail MassTransit
    /// moves the message to the "&lt;queue-name&gt;_error" queue - its dead letter
    /// queue - so nothing is lost and you can inspect it in the RabbitMQ UI.
    /// </summary>
    public static void UseDefaultRetryPolicy(this IReceiveEndpointConfigurator configurator)
    {
        configurator.UseMessageRetry(retry => retry.Exponential(
            retryLimit: 3,
            minInterval: TimeSpan.FromSeconds(1),
            maxInterval: TimeSpan.FromSeconds(10),
            intervalDelta: TimeSpan.FromSeconds(2)));
    }
}
