using Inventory.Domain.Exceptions;

namespace Inventory.Domain.Entities;

/// <summary>
/// A product and its stock. Stock is split in two numbers on purpose:
///   Available = free to sell right now
///   Reserved  = promised to an order that has not been paid for yet
/// Reserving moves quantity from Available to Reserved; the compensating action
/// moves it back. Nothing is ever silently lost.
/// </summary>
public class Product
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Sku { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public int AvailableQuantity { get; private set; }
    public int ReservedQuantity { get; private set; }

    // EF Core needs a parameterless constructor.
    private Product() { }

    public Product(Guid id, string name, string sku, decimal price, int availableQuantity)
    {
        Id = id;
        Name = name;
        Sku = sku;
        Price = price;
        AvailableQuantity = availableQuantity;
    }

    public bool HasEnoughStock(int quantity) => AvailableQuantity >= quantity;

    /// <summary>Moves quantity from Available to Reserved.</summary>
    public void Reserve(int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive.");

        if (!HasEnoughStock(quantity))
            throw new InsufficientStockException(Id, Name, quantity, AvailableQuantity);

        AvailableQuantity -= quantity;
        ReservedQuantity += quantity;
    }

    /// <summary>
    /// The compensating action: gives a reservation back after a failure downstream
    /// (for example a declined payment).
    /// </summary>
    public void Release(int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive.");

        // Guard against releasing more than was reserved - that would invent stock.
        var releasable = Math.Min(quantity, ReservedQuantity);
        ReservedQuantity -= releasable;
        AvailableQuantity += releasable;
    }

    /// <summary>Demo-only helper so a failure scenario can be forced from the API.</summary>
    public void SetAvailableStock(int quantity)
    {
        if (quantity < 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Stock cannot be negative.");

        AvailableQuantity = quantity;
    }
}
