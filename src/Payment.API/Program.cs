using MassTransit;
using Microsoft.EntityFrameworkCore;
using Payment.API.Application;
using Payment.API.Consumers;
using Payment.Infrastructure.Persistence;
using Shared.Infrastructure.Http;
using Shared.Infrastructure.Idempotency;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Messaging;

var builder = WebApplication.CreateBuilder(args);

// ---------- Logging ----------
builder.Host.UseSharedSerilog("Payment.API");

// ---------- Persistence ----------
builder.Services.AddDbContext<PaymentDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("PaymentDatabase")));

builder.Services.AddIdempotency<PaymentDbContext>();

// ---------- Payment simulation settings ----------
builder.Services.Configure<PaymentSimulationOptions>(
    builder.Configuration.GetSection(PaymentSimulationOptions.SectionName));

builder.Services.AddScoped<PaymentProcessor>();

// ---------- Messaging ----------
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<PaymentRequestedConsumer>();

    x.AddConfigureEndpointsCallback((context, _, cfg) =>
    {
        cfg.UseDefaultRetryPolicy();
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
builder.Services.AddHealthChecks().AddDbContextCheck<PaymentDbContext>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.UseSharedWebPipeline();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
