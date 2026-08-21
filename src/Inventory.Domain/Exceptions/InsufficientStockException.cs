namespace Inventory.Domain.Exceptions;

/// <summary>Thrown when an order asks for more units than are available.</summary>
public class InsufficientStockException : Exception
{
    public InsufficientStockException(Guid productId, string productName, int requested, int available)
        : base($"Insufficient stock for '{productName}': requested {requested}, available {available}.")
    {
        ProductId = productId;
        Requested = requested;
        Available = available;
    }

    public Guid ProductId { get; }
    public int Requested { get; }
    public int Available { get; }
}
