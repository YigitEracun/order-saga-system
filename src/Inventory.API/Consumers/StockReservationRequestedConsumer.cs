using Inventory.API.Application;
using MassTransit;
using LogContext = Serilog.Context.LogContext;
using Shared.Contracts.Events;

namespace Inventory.API.Consumers;

/// <summary>
/// Saga step 1: try to reserve stock and answer with StockReserved or
/// StockReservationFailed. The saga is waiting for exactly one of the two.
/// </summary>
public class StockReservationRequestedConsumer : IConsumer<StockReservationRequested>
{
    private readonly StockService _stockService;
    private readonly ILogger<StockReservationRequestedConsumer> _logger;

    public StockReservationRequestedConsumer(StockService stockService,
        ILogger<StockReservationRequestedConsumer> logger)
    {
        _stockService = stockService;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<StockReservationRequested> context)
    {
        var message = context.Message;

        // Put the correlation id on every log line written while handling this message.
        using (LogContext.PushProperty("CorrelationId", context.CorrelationId ?? message.OrderId))
        {
            _logger.LogInformation("StockReservationRequested received. OrderId={OrderId}", message.OrderId);

            var result = await _stockService.ReserveAsync(message.OrderId, message.Items, context.CancellationToken);

            if (result.Success)
            {
                await context.Publish(new StockReserved(message.OrderId));
                _logger.LogInformation("StockReserved published. OrderId={OrderId}", message.OrderId);
            }
            else
            {
                await context.Publish(new StockReservationFailed(message.OrderId, result.FailureReason!));
                _logger.LogWarning("StockReservationFailed published. OrderId={OrderId} Reason={Reason}",
                    message.OrderId, result.FailureReason);
            }
        }
    }
}
