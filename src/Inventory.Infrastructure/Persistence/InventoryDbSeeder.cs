using Inventory.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Puts a small demo catalogue in the database on first start.
///
/// The ids are hard-coded instead of random so the README's curl commands keep
/// working after every "docker compose down -v".
/// </summary>
public static class InventoryDbSeeder
{
    public static readonly Guid LaptopId = Guid.Parse("a1000000-0000-0000-0000-000000000001");
    public static readonly Guid MouseId = Guid.Parse("a1000000-0000-0000-0000-000000000002");
    public static readonly Guid KeyboardId = Guid.Parse("a1000000-0000-0000-0000-000000000003");
    public static readonly Guid MonitorId = Guid.Parse("a1000000-0000-0000-0000-000000000004");
    public static readonly Guid HeadsetId = Guid.Parse("a1000000-0000-0000-0000-000000000005");
    public static readonly Guid WebcamId = Guid.Parse("a1000000-0000-0000-0000-000000000006");
    public static readonly Guid DockId = Guid.Parse("a1000000-0000-0000-0000-000000000007");
    public static readonly Guid SsdId = Guid.Parse("a1000000-0000-0000-0000-000000000008");

    public static async Task SeedAsync(InventoryDbContext dbContext, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (await dbContext.Products.AnyAsync(cancellationToken))
        {
            logger.LogInformation("Product catalogue already seeded, skipping.");
            return;
        }

        var products = new[]
        {
            new Product(LaptopId,   "Developer Laptop 16\"", "SKU-LAPTOP-16", 1899.00m, 12),
            new Product(MouseId,    "Wireless Mouse",        "SKU-MOUSE-01",    39.90m, 250),
            new Product(KeyboardId, "Mechanical Keyboard",   "SKU-KEYB-01",    129.50m, 60),
            new Product(MonitorId,  "27\" 4K Monitor",       "SKU-MON-27",     549.00m, 25),
            new Product(HeadsetId,  "Noise Cancelling Headset", "SKU-HEAD-01", 219.00m, 40),
            new Product(WebcamId,   "1080p Webcam",          "SKU-CAM-01",      79.90m, 5),
            new Product(DockId,     "USB-C Docking Station", "SKU-DOCK-01",    189.00m, 18),
            new Product(SsdId,      "1TB NVMe SSD",          "SKU-SSD-1TB",    119.00m, 100)
        };

        await dbContext.Products.AddRangeAsync(products, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Seeded {Count} products into the inventory database.", products.Length);
    }
}
