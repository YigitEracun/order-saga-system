namespace Inventory.API.Application;

/// <summary>
/// Outcome of a reservation attempt. Using a small result type instead of throwing
/// keeps "not enough stock" a normal business answer rather than an error.
/// </summary>
public record StockReservationResult(bool Success, string? FailureReason)
{
    public static StockReservationResult Reserved() => new(true, null);
    public static StockReservationResult Failed(string reason) => new(false, reason);
}
