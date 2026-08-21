using Inventory.API.Application;
using Inventory.API.Consumers;
using Inventory.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.Infrastructure.Http;
using Shared.Infrastructure.Idempotency;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Messaging;

var builder = WebApplication.CreateBuilder(args);

// ---------- Logging ----------
builder.Host.UseSharedSerilog("Inventory.API");

// ---------- Persistence (Inventory owns this database, nobody else touches it) ----------
builder.Services.AddDbContext<InventoryDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("InventoryDatabase")));

// Lets the shared idempotency filter write into Inventory's own database.
builder.Services.AddIdempotency<InventoryDbContext>();

builder.Services.AddScoped<StockService>();

// ---------- Messaging ----------
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<StockReservationRequestedConsumer>();
    x.AddConsumer<StockReleaseRequestedConsumer>();

    // Applied to every receive endpoint this service creates.
    x.AddConfigureEndpointsCallback((context, _, cfg) =>
    {
        cfg.UseDefaultRetryPolicy();
        // Registered after retry, so a retried delivery is still checked for duplicates.
        cfg.UseIdempotency(context);
    });

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(builder.Configuration.GetConnectionString("RabbitMq"));
        cfg.ConfigureEndpoints(context);
    });
});

// ---------- Web ----------
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHealthChecks().AddDbContextCheck<InventoryDbContext>();

var app = builder.Build();

// Create the schema and demo catalogue on start. Fine for a demo; a real system
// would run migrations as a separate deployment step.
await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    await dbContext.Database.MigrateAsync();
    await InventoryDbSeeder.SeedAsync(dbContext, logger);
}

app.UseSharedWebPipeline();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
