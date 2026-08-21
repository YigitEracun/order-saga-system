namespace Inventory.API.Contracts;

/// <summary>What GET /api/products returns. Kept separate from the domain entity.</summary>
public record ProductResponse(
    Guid Id,
    string Name,
    string Sku,
    decimal Price,
    int AvailableQuantity,
    int ReservedQuantity);

/// <summary>Body of the demo-only stock override endpoint.</summary>
public record SetStockRequest(int Quantity);
