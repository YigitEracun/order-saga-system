using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Order.API.Sagas;
using Order.Infrastructure.Sagas;
using Shared.Contracts.Events;
using Shared.Contracts.Models;
using Xunit;

namespace Order.Saga.Tests;

// Runs the real OrderStateMachine on the in-memory transport
// with an in-memory saga repository, so no Postgres or RabbitMQ is needed.
public class OrderSagaFlowTests
{
    private static ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddLogging()
            .AddMassTransitTestHarness(x =>
            {
                x.AddSagaStateMachine<OrderStateMachine, OrderState>().InMemoryRepository();
            })
            .BuildServiceProvider(true);

    private static OrderSubmitted NewOrder(Guid orderId, decimal total) =>
        new(orderId, Guid.NewGuid(),
            new List<OrderItemDto> { new(Guid.NewGuid(), "Test Product", 1, total) },
            total);

    [Fact]
    public async Task HappyPath_Reaches_Completed_And_Publishes_OrderShipped()
    {
        await using var provider = BuildProvider();
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var sagaHarness = harness.GetSagaStateMachineHarness<OrderStateMachine, OrderState>();
        var orderId = Guid.NewGuid();

        await harness.Bus.Publish(NewOrder(orderId, 100m));
        Assert.True(await harness.Published.Any<StockReservationRequested>());

        await harness.Bus.Publish(new StockReserved(orderId));
        Assert.True(await harness.Published.Any<PaymentRequested>());

        await harness.Bus.Publish(new PaymentCompleted(orderId));
        Assert.True(await harness.Published.Any<OrderShipped>());

        var instanceId = await sagaHarness.Exists(orderId, x => x.Completed);
        Assert.NotNull(instanceId);
    }

    [Fact]
    public async Task NoStock_Fails_Immediately_Without_Compensation()
    {
        await using var provider = BuildProvider();
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var sagaHarness = harness.GetSagaStateMachineHarness<OrderStateMachine, OrderState>();
        var orderId = Guid.NewGuid();

        await harness.Bus.Publish(NewOrder(orderId, 100m));
        Assert.True(await harness.Published.Any<StockReservationRequested>());

        await harness.Bus.Publish(new StockReservationFailed(orderId, "out of stock"));

        Assert.True(await harness.Published.Any<OrderFailed>());
        // Nothing was reserved, so no release must ever be asked for.
        Assert.False(await harness.Published.Any<StockReleaseRequested>());

        Assert.NotNull(await sagaHarness.Exists(orderId, x => x.Failed));
    }

    [Fact]
    public async Task PaymentFailure_Runs_Compensation_Then_Fails()
    {
        await using var provider = BuildProvider();
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var sagaHarness = harness.GetSagaStateMachineHarness<OrderStateMachine, OrderState>();
        var orderId = Guid.NewGuid();

        await harness.Bus.Publish(NewOrder(orderId, 9000m));
        Assert.True(await harness.Published.Any<StockReservationRequested>());

        await harness.Bus.Publish(new StockReserved(orderId));
        Assert.True(await harness.Published.Any<PaymentRequested>());

        await harness.Bus.Publish(new PaymentFailed(orderId, "amount above threshold"));

        // Compensating action must be requested.
        Assert.True(await harness.Published.Any<StockReleaseRequested>());
        Assert.NotNull(await sagaHarness.Exists(orderId, x => x.Compensating));

        await harness.Bus.Publish(new StockReleased(orderId));

        Assert.True(await harness.Published.Any<OrderFailed>());
        Assert.NotNull(await sagaHarness.Exists(orderId, x => x.Failed));
    }
}
