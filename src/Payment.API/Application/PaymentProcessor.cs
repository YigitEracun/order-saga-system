using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Payment.Domain.Entities;
using Payment.Infrastructure.Persistence;

namespace Payment.API.Application;

/// <summary>Decides whether a payment succeeds and stores the result.</summary>
public class PaymentProcessor
{
    private readonly PaymentDbContext _dbContext;
    private readonly PaymentSimulationOptions _options;
    private readonly ILogger<PaymentProcessor> _logger;

    public PaymentProcessor(PaymentDbContext dbContext, IOptions<PaymentSimulationOptions> options,
        ILogger<PaymentProcessor> logger)
    {
        _dbContext = dbContext;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<PaymentTransaction> ProcessAsync(Guid orderId, decimal amount,
        CancellationToken cancellationToken)
    {
        // If this order was already charged, return the original result instead of
        // charging again. Charging twice is the worst bug this system could have.
        var existing = await _dbContext.Payments
            .FirstOrDefaultAsync(p => p.OrderId == orderId, cancellationToken);

        if (existing is not null)
        {
            _logger.LogInformation("Payment for OrderId={OrderId} already exists with status {Status}.",
                orderId, existing.Status);
            return existing;
        }

        var transaction = Decide(orderId, amount);

        _dbContext.Payments.Add(transaction);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return transaction;
    }

    /// <summary>The simulation rules, in order of priority.</summary>
    private PaymentTransaction Decide(Guid orderId, decimal amount)
    {
        // Rule 1 - the controlled test hook, always wins.
        if (amount >= _options.DeclineAtOrAboveAmount)
        {
            var reason = $"Amount {amount:0.00} is at or above the demo decline threshold " +
                         $"{_options.DeclineAtOrAboveAmount:0.00}.";
            _logger.LogWarning("Payment declined by threshold rule. OrderId={OrderId} Amount={Amount}",
                orderId, amount);
            return PaymentTransaction.Declined(orderId, amount, reason);
        }

        // Rule 2 - optional random failures, off by default.
        if (_options.RandomFailuresEnabled && Random.Shared.NextDouble() > _options.SuccessRate)
        {
            _logger.LogWarning("Payment declined by random simulation. OrderId={OrderId}", orderId);
            return PaymentTransaction.Declined(orderId, amount, "Payment provider declined the card (simulated).");
        }

        _logger.LogInformation("Payment approved. OrderId={OrderId} Amount={Amount}", orderId, amount);
        return PaymentTransaction.Completed(orderId, amount);
    }
}
