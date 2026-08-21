using MassTransit;
using Order.Infrastructure.Sagas;
using Shared.Contracts.Events;

namespace Order.API.Sagas;

/// <summary>
/// The orchestrator. This class is the whole point of the project: it is the single
/// place that knows the order of the steps, what to do when one fails, and how to
/// undo work that was already done.
///
/// Flow:
///   Submitted -> AwaitingStockReservation -> AwaitingPayment -> Completed
///                          |                        |
///                          |                        +-- payment declined
///                          |                                 |
///                          +-- no stock -> Failed            +--> Compensating -> Failed
///
/// Nothing here calls another service directly - it only publishes messages and waits.
/// That is what keeps the services independent of each other.
/// </summary>
public class OrderStateMachine : MassTransitStateMachine<OrderState>
{
    private readonly ILogger<OrderStateMachine> _logger;

    // ---- States ----
    public State AwaitingStockReservation { get; private set; } = null!;
    public State AwaitingPayment { get; private set; } = null!;
    public State Compensating { get; private set; } = null!;
    public State Completed { get; private set; } = null!;
    public State Failed { get; private set; } = null!;

    // ---- Events the saga reacts to ----
    public Event<OrderSubmitted> OrderSubmitted { get; private set; } = null!;
    public Event<StockReserved> StockReserved { get; private set; } = null!;
    public Event<StockReservationFailed> StockReservationFailed { get; private set; } = null!;
    public Event<PaymentCompleted> PaymentCompleted { get; private set; } = null!;
    public Event<PaymentFailed> PaymentFailed { get; private set; } = null!;
    public Event<StockReleased> StockReleased { get; private set; } = null!;

    public OrderStateMachine(ILogger<OrderStateMachine> logger)
    {
        _logger = logger;

        // Persist the state as its readable name ("AwaitingPayment") instead of an int,
        // so the database rows and the API response are easy to read.
        InstanceState(x => x.CurrentState);

        // Every event carries the OrderId, and the OrderId IS the saga correlation id.
        // This is what ties six separate messages from three services to one order.
        Event(() => OrderSubmitted, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => StockReserved, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => StockReservationFailed, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => PaymentCompleted, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => PaymentFailed, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => StockReleased, x => x.CorrelateById(m => m.Message.OrderId));

        // ---------------------------------------------------------------
        // Start: an order was submitted, ask Inventory to reserve the stock.
        // ---------------------------------------------------------------
        Initially(
            When(OrderSubmitted)
                .Then(context =>
                {
                    context.Saga.CustomerId = context.Message.CustomerId;
                    context.Saga.TotalAmount = context.Message.TotalAmount;
                    context.Saga.SubmittedAtUtc = DateTime.UtcNow;

                    LogTransition(context.Saga.CorrelationId, "Submitted", nameof(AwaitingStockReservation),
                        "order submitted, requesting stock reservation");
                })
                .Publish(context => new StockReservationRequested(
                    context.Saga.CorrelationId, context.Message.Items))
                .TransitionTo(AwaitingStockReservation));

        // ---------------------------------------------------------------
        // Waiting for the answer from Inventory.
        // ---------------------------------------------------------------
        During(AwaitingStockReservation,
            When(StockReserved)
                .Then(context =>
                {
                    context.Saga.StockReservedAtUtc = DateTime.UtcNow;
                    LogTransition(context.Saga.CorrelationId, nameof(AwaitingStockReservation), nameof(AwaitingPayment),
                        "stock reserved, requesting payment");
                })
                .Publish(context => new PaymentRequested(context.Saga.CorrelationId, context.Saga.TotalAmount))
                .TransitionTo(AwaitingPayment),

            // No stock: nothing has been changed anywhere yet, so there is nothing to
            // undo. The saga can fail immediately without any compensating action.
            When(StockReservationFailed)
                .Then(context =>
                {
                    context.Saga.FailureReason = context.Message.Reason;
                    context.Saga.FailedAtUtc = DateTime.UtcNow;
                    LogTransition(context.Saga.CorrelationId, nameof(AwaitingStockReservation), nameof(Failed),
                        "stock reservation failed: " + context.Message.Reason);
                })
                .Publish(context => new OrderFailed(context.Saga.CorrelationId, context.Message.Reason))
                .TransitionTo(Failed));

        // ---------------------------------------------------------------
        // Waiting for the answer from Payment.
        // ---------------------------------------------------------------
        During(AwaitingPayment,
            When(PaymentCompleted)
                .Then(context =>
                {
                    context.Saga.PaidAtUtc = DateTime.UtcNow;
                    context.Saga.CompletedAtUtc = DateTime.UtcNow;
                    LogTransition(context.Saga.CorrelationId, nameof(AwaitingPayment), nameof(Completed),
                        "payment completed, order shipped");
                })
                .Publish(context => new OrderShipped(context.Saga.CorrelationId))
                .TransitionTo(Completed),

            // Payment declined AFTER stock was already reserved. This is the case that
            // needs a compensating transaction: the reservation must be given back,
            // otherwise those units stay locked forever.
            When(PaymentFailed)
                .Then(context =>
                {
                    context.Saga.FailureReason = context.Message.Reason;
                    LogTransition(context.Saga.CorrelationId, nameof(AwaitingPayment), nameof(Compensating),
                        "payment failed: " + context.Message.Reason + " - releasing reserved stock");
                })
                .Publish(context => new StockReleaseRequested(context.Saga.CorrelationId))
                .TransitionTo(Compensating));

        // ---------------------------------------------------------------
        // Undoing the stock reservation. Only when Inventory confirms with
        // StockReleased is the order really finished as failed - this way the saga
        // never reports "failed" while stock is still locked somewhere.
        // ---------------------------------------------------------------
        During(Compensating,
            When(StockReleased)
                .Then(context =>
                {
                    context.Saga.FailedAtUtc = DateTime.UtcNow;
                    LogTransition(context.Saga.CorrelationId, nameof(Compensating), nameof(Failed),
                        "stock released, order failed");
                })
                .Publish(context => new OrderFailed(
                    context.Saga.CorrelationId,
                    context.Saga.FailureReason ?? "Payment failed."))
                .TransitionTo(Failed));

        // ---------------------------------------------------------------
        // Late or duplicated messages arriving after the saga is already done.
        // Ignoring them keeps the saga from throwing on a redelivered message.
        // ---------------------------------------------------------------
        During(Completed, Failed,
            Ignore(OrderSubmitted),
            Ignore(StockReserved),
            Ignore(StockReservationFailed),
            Ignore(PaymentCompleted),
            Ignore(PaymentFailed),
            Ignore(StockReleased));

        // Note: Finalize() is deliberately NOT used. Finalizing would delete the saga
        // row, and then GET /api/orders/{id} could no longer show how the order ended.
        // Keeping the row is what makes the demo (and any later audit) possible.
    }

    /// <summary>One structured log line per state transition, keyed by CorrelationId.</summary>
    private void LogTransition(Guid correlationId, string from, string to, string reason)
    {
        _logger.LogInformation(
            "SAGA {CorrelationId}: {FromState} -> {ToState} ({Reason})",
            correlationId, from, to, reason);
    }
}
