using Inventory.API.Contracts;
using Inventory.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Inventory.API.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController : ControllerBase
{
    private readonly InventoryDbContext _dbContext;
    private readonly ILogger<ProductsController> _logger;

    public ProductsController(InventoryDbContext dbContext, ILogger<ProductsController> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    /// <summary>Lists the catalogue with current available/reserved quantities.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductResponse>>> GetAll(CancellationToken cancellationToken)
    {
        var products = await _dbContext.Products
            .AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new ProductResponse(p.Id, p.Name, p.Sku, p.Price, p.AvailableQuantity, p.ReservedQuantity))
            .ToListAsync(cancellationToken);

        return Ok(products);
    }

    /// <summary>
    /// DEMO ONLY. Overwrites available stock so the "out of stock" scenario can be
    /// triggered on purpose (for example set it to 0 before placing an order).
    /// A real system would never expose this.
    /// </summary>
    [HttpPost("{id:guid}/set-stock")]
    public async Task<ActionResult<ProductResponse>> SetStock(Guid id, [FromBody] SetStockRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Quantity < 0)
            return BadRequest(new { error = "Quantity cannot be negative." });

        var product = await _dbContext.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
            return NotFound(new { error = $"Product {id} not found." });

        product.SetAvailableStock(request.Quantity);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogWarning("DEMO override: stock of {ProductName} set to {Quantity}.", product.Name, request.Quantity);

        return Ok(new ProductResponse(product.Id, product.Name, product.Sku, product.Price,
            product.AvailableQuantity, product.ReservedQuantity));
    }
}
