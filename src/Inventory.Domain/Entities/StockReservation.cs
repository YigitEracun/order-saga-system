namespace Inventory.Domain.Entities;

public enum ReservationStatus
{
    Reserved = 1,
    Released = 2
}

/// <summary>
/// What was reserved for which order. Without this record the compensating action
/// would not know how much to give back when StockReleaseRequested arrives.
/// </summary>
public class StockReservation
{
    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }
    public ReservationStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? ReleasedAtUtc { get; private set; }

    private StockReservation() { }

    public StockReservation(Guid orderId, Guid productId, int quantity)
    {
        Id = Guid.NewGuid();
        OrderId = orderId;
        ProductId = productId;
        Quantity = quantity;
        Status = ReservationStatus.Reserved;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void MarkReleased()
    {
        Status = ReservationStatus.Released;
        ReleasedAtUtc = DateTime.UtcNow;
    }
}
