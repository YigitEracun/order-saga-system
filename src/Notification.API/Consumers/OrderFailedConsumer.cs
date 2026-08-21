using MassTransit;
using Notification.API.Services;
using Shared.Contracts.Events;
using LogContext = Serilog.Context.LogContext;

namespace Notification.API.Consumers;

/// <summary>Unhappy path: the saga gave up, tell the customer why.</summary>
public class OrderFailedConsumer : IConsumer<OrderFailed>
{
    private readonly EmailSender _emailSender;
    private readonly ILogger<OrderFailedConsumer> _logger;

    public OrderFailedConsumer(EmailSender emailSender, ILogger<OrderFailedConsumer> logger)
    {
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<OrderFailed> context)
    {
        var message = context.Message;

        using (LogContext.PushProperty("CorrelationId", context.CorrelationId ?? message.OrderId))
        {
            _logger.LogWarning("OrderFailed received. OrderId={OrderId} Reason={Reason}",
                message.OrderId, message.Reason);

            await _emailSender.SendAsync(
                subject: "We could not complete your order",
                body: $"Order {message.OrderId} was cancelled. Reason: {message.Reason}",
                orderId: message.OrderId,
                cancellationToken: context.CancellationToken);
        }
    }
}
