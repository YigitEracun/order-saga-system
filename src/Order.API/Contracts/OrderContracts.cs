namespace Order.API.Contracts;

/// <summary>Body of POST /api/orders.</summary>
public record CreateOrderRequest(Guid CustomerId, List<CreateOrderItemRequest> Items);

public record CreateOrderItemRequest(Guid ProductId, string ProductName, int Quantity, decimal UnitPrice);

/// <summary>
/// Answer to POST /api/orders. The order is only *accepted* here - the saga is still
/// running - so the caller gets the id and polls the GET endpoint for the outcome.
/// </summary>
public record CreateOrderResponse(Guid OrderId, decimal TotalAmount, string Status);

/// <summary>Answer to GET /api/orders/{id}: the order plus where its saga stands.</summary>
public record OrderDetailsResponse(
    Guid OrderId,
    Guid CustomerId,
    decimal TotalAmount,
    DateTime CreatedAtUtc,
    string SagaState,
    string? FailureReason,
    DateTime? StockReservedAtUtc,
    DateTime? PaidAtUtc,
    DateTime? CompletedAtUtc,
    DateTime? FailedAtUtc,
    List<OrderItemResponse> Items);

public record OrderItemResponse(Guid ProductId, string ProductName, int Quantity, decimal UnitPrice);
