using MassTransit;
using Payment.API.Application;
using Payment.Domain.Entities;
using Shared.Contracts.Events;
using LogContext = Serilog.Context.LogContext;

namespace Payment.API.Consumers;

/// <summary>
/// Saga step 2: charge the customer and answer with PaymentCompleted or
/// PaymentFailed. A PaymentFailed is what triggers the compensating action
/// (releasing the stock that was already reserved).
/// </summary>
public class PaymentRequestedConsumer : IConsumer<PaymentRequested>
{
    private readonly PaymentProcessor _processor;
    private readonly ILogger<PaymentRequestedConsumer> _logger;

    public PaymentRequestedConsumer(PaymentProcessor processor, ILogger<PaymentRequestedConsumer> logger)
    {
        _processor = processor;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PaymentRequested> context)
    {
        var message = context.Message;

        using (LogContext.PushProperty("CorrelationId", context.CorrelationId ?? message.OrderId))
        {
            _logger.LogInformation("PaymentRequested received. OrderId={OrderId} Amount={Amount}",
                message.OrderId, message.Amount);

            var payment = await _processor.ProcessAsync(message.OrderId, message.Amount, context.CancellationToken);

            if (payment.Status == PaymentStatus.Completed)
            {
                await context.Publish(new PaymentCompleted(message.OrderId));
                _logger.LogInformation("PaymentCompleted published. OrderId={OrderId}", message.OrderId);
            }
            else
            {
                await context.Publish(new PaymentFailed(message.OrderId, payment.FailureReason!));
                _logger.LogWarning("PaymentFailed published. OrderId={OrderId} Reason={Reason}",
                    message.OrderId, payment.FailureReason);
            }
        }
    }
}
