using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.Models;

namespace Inventory.API.Application;

/// <summary>
/// All stock rules live here, so the consumers stay thin: they only translate
/// messages into calls and results back into events.
/// </summary>
public class StockService
{
    private readonly InventoryDbContext _dbContext;
    private readonly ILogger<StockService> _logger;

    public StockService(InventoryDbContext dbContext, ILogger<StockService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    /// <summary>
    /// Reserves every line of an order, all-or-nothing: if one product is short,
    /// nothing is reserved at all. A half-reserved order would be impossible to
    /// reason about in the saga.
    /// </summary>
    public async Task<StockReservationResult> ReserveAsync(Guid orderId, IReadOnlyCollection<OrderItemDto> items,
        CancellationToken cancellationToken)
    {
        // Already reserved for this order? Then this is a retry - report success again
        // instead of reserving twice. (Second line of defence next to the dedup filter.)
        var existing = await _dbContext.StockReservations
            .AnyAsync(x => x.OrderId == orderId && x.Status == ReservationStatus.Reserved, cancellationToken);

        if (existing)
        {
            _logger.LogInformation("Stock already reserved for OrderId={OrderId}, treating as success.", orderId);
            return StockReservationResult.Reserved();
        }

        var productIds = items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _dbContext.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        // Step 1 - check everything first.
        foreach (var item in items)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
                return StockReservationResult.Failed($"Product {item.ProductId} does not exist.");

            if (!product.HasEnoughStock(item.Quantity))
                return StockReservationResult.Failed(
                    $"Insufficient stock for '{product.Name}': requested {item.Quantity}, available {product.AvailableQuantity}.");
        }

        // Step 2 - only now change anything.
        foreach (var item in items)
        {
            products[item.ProductId].Reserve(item.Quantity);
            _dbContext.StockReservations.Add(new StockReservation(orderId, item.ProductId, item.Quantity));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Reserved stock for OrderId={OrderId} across {LineCount} line(s).", orderId, items.Count);
        return StockReservationResult.Reserved();
    }

    /// <summary>
    /// The compensating transaction: puts reserved quantities back on the shelf
    /// after the saga decided the order cannot go through.
    /// </summary>
    public async Task ReleaseAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var reservations = await _dbContext.StockReservations
            .Where(x => x.OrderId == orderId && x.Status == ReservationStatus.Reserved)
            .ToListAsync(cancellationToken);

        if (reservations.Count == 0)
        {
            // Nothing to undo. Either the reservation never happened or it was already
            // released - both are fine, compensation must be safe to repeat.
            _logger.LogInformation("No active reservation found for OrderId={OrderId}, nothing to release.", orderId);
            return;
        }

        var productIds = reservations.Select(r => r.ProductId).Distinct().ToList();
        var products = await _dbContext.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        foreach (var reservation in reservations)
        {
            if (products.TryGetValue(reservation.ProductId, out var product))
                product.Release(reservation.Quantity);

            reservation.MarkReleased();
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Released {Count} reservation(s) for OrderId={OrderId}.", reservations.Count, orderId);
    }
}
