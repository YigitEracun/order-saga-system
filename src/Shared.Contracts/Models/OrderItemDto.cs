namespace Shared.Contracts.Models;

/// <summary>
/// A single line of an order as it travels between services.
/// Contracts carry plain data only - no behaviour, no domain rules.
/// </summary>
public record OrderItemDto(
    Guid ProductId,
    string ProductName,
    int Quantity,
    decimal UnitPrice);
