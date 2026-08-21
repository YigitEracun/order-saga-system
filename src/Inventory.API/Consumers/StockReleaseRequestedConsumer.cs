using Inventory.API.Application;
using MassTransit;
using LogContext = Serilog.Context.LogContext;
using Shared.Contracts.Events;

namespace Inventory.API.Consumers;

/// <summary>
/// The compensating step: payment failed after stock was reserved, so the saga
/// asks Inventory to undo the reservation and then confirms with StockReleased.
/// </summary>
public class StockReleaseRequestedConsumer : IConsumer<StockReleaseRequested>
{
    private readonly StockService _stockService;
    private readonly ILogger<StockReleaseRequestedConsumer> _logger;

    public StockReleaseRequestedConsumer(StockService stockService,
        ILogger<StockReleaseRequestedConsumer> logger)
    {
        _stockService = stockService;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<StockReleaseRequested> context)
    {
        var message = context.Message;

        using (LogContext.PushProperty("CorrelationId", context.CorrelationId ?? message.OrderId))
        {
            _logger.LogInformation("StockReleaseRequested received (compensation). OrderId={OrderId}", message.OrderId);

            await _stockService.ReleaseAsync(message.OrderId, context.CancellationToken);

            await context.Publish(new StockReleased(message.OrderId));
            _logger.LogInformation("StockReleased published. OrderId={OrderId}", message.OrderId);
        }
    }
}
