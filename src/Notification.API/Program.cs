using MassTransit;
using Notification.API.Consumers;
using Notification.API.Services;
using Shared.Infrastructure.Http;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Messaging;

var builder = WebApplication.CreateBuilder(args);

// ---------- Logging ----------
builder.Host.UseSharedSerilog("Notification.API");

builder.Services.AddScoped<EmailSender>();

// ---------- Messaging ----------
// Notification is deliberately stateless: it has no database at all.
//
// That also means it has no processed_messages table, so the shared idempotency
// filter is not used here. Sending the same notification twice is harmless, and
// adding a database purely for deduplication would contradict the whole point of
// keeping this service stateless. The retry policy is still applied.
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<OrderShippedConsumer>();
    x.AddConsumer<OrderFailedConsumer>();

    x.AddConfigureEndpointsCallback((_, __, cfg) => cfg.UseDefaultRetryPolicy());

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
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseSharedWebPipeline();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
