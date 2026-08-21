using MassTransit;
using Notification.API.Services;
using Shared.Contracts.Events;
using LogContext = Serilog.Context.LogContext;

namespace Notification.API.Consumers;

/// <summary>Happy path: the saga finished, tell the customer the order is on its way.</summary>
public class OrderShippedConsumer : IConsumer<OrderShipped>
{
    private readonly EmailSender _emailSender;
    private readonly ILogger<OrderShippedConsumer> _logger;

    public OrderShippedConsumer(EmailSender emailSender, ILogger<OrderShippedConsumer> logger)
    {
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<OrderShipped> context)
    {
        var orderId = context.Message.OrderId;

        using (LogContext.PushProperty("CorrelationId", context.CorrelationId ?? orderId))
        {
            _logger.LogInformation("OrderShipped received. OrderId={OrderId}", orderId);

            await _emailSender.SendAsync(
                subject: "Your order is on its way",
                body: $"Good news - order {orderId} has been paid for and shipped.",
                orderId: orderId,
                cancellationToken: context.CancellationToken);
        }
    }
}
