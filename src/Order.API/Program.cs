using FluentValidation;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Order.API.Sagas;
using Order.Infrastructure.Persistence;
using Order.Infrastructure.Sagas;
using Shared.Infrastructure.Http;
using Shared.Infrastructure.Idempotency;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Messaging;

var builder = WebApplication.CreateBuilder(args);

// ---------- Logging ----------
builder.Host.UseSharedSerilog("Order.API");

// ---------- Persistence ----------
builder.Services.AddDbContext<OrderDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("OrderDatabase")));

builder.Services.AddIdempotency<OrderDbContext>();

// ---------- Validation ----------
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

// ---------- Messaging ----------
builder.Services.AddMassTransit(x =>
{
    // The transactional outbox. This is what makes "save the order" and "publish
    // OrderSubmitted" atomic: Publish() writes to the outbox table inside the same
    // transaction as the order, and a background delivery service pushes it to
    // RabbitMQ afterwards. See the README section on the dual-write problem.
    x.AddEntityFrameworkOutbox<OrderDbContext>(o =>
    {
        o.UsePostgres();

        // Enables the outbox for anything published through a scoped IPublishEndpoint,
        // which is what the controller uses.
        o.UseBusOutbox();

        // How often the delivery service looks for unsent messages.
        o.QueryDelay = TimeSpan.FromSeconds(1);
    });

    // The saga itself, persisted in PostgreSQL rather than in memory - so a restart
    // in the middle of a flow does not lose the order.
    x.AddSagaStateMachine<OrderStateMachine, OrderState>()
        .EntityFrameworkRepository(r =>
        {
            r.ExistingDbContext<OrderDbContext>();

            // Row-level locking (SELECT ... FOR UPDATE) so two events for the same
            // order can never be applied to the saga at the same time.
            r.UsePostgres();
        });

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
builder.Services.AddHealthChecks().AddDbContextCheck<OrderDbContext>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.UseSharedWebPipeline();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
