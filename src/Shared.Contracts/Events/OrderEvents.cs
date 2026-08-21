using Shared.Contracts.Models;

namespace Shared.Contracts.Events;

/// <summary>
/// Published by Order.API when a customer submits an order.
/// This message starts the saga - OrderId is the correlation id for the whole flow.
/// </summary>
public record OrderSubmitted(
    Guid OrderId,
    Guid CustomerId,
    List<OrderItemDto> Items,
    decimal TotalAmount);

/// <summary>Published by the saga when the order finished successfully.</summary>
public record OrderShipped(Guid OrderId);

/// <summary>Published by the saga when the order could not be fulfilled (any reason).</summary>
public record OrderFailed(Guid OrderId, string Reason);
