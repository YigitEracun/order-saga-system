using Shared.Contracts.Models;

namespace Shared.Contracts.Events;

/// <summary>Saga -> Inventory: please reserve stock for these items.</summary>
public record StockReservationRequested(Guid OrderId, List<OrderItemDto> Items);

/// <summary>Inventory -> Saga: stock is reserved, the order may continue.</summary>
public record StockReserved(Guid OrderId);

/// <summary>Inventory -> Saga: not enough stock, the order must fail.</summary>
public record StockReservationFailed(Guid OrderId, string Reason);

/// <summary>
/// Saga -> Inventory: compensating action. Payment failed after stock was
/// already reserved, so give the reserved quantities back.
/// </summary>
public record StockReleaseRequested(Guid OrderId);

/// <summary>Inventory -> Saga: the compensation finished, reserved stock is back.</summary>
public record StockReleased(Guid OrderId);
