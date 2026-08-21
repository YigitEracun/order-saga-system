using MassTransit;

namespace Order.Infrastructure.Sagas;

/// <summary>
/// The saga instance - one row per order, holding everything the state machine
/// needs to make its next decision.
///
/// It lives in the Infrastructure layer because it is a persistence model: this is
/// the row MassTransit reads and writes in PostgreSQL. The behaviour that drives it
/// (OrderStateMachine) lives in Order.API.
///
/// Persisting this instead of keeping it in memory is what makes the saga survive a
/// restart: if Order.API crashes while waiting for a payment, the row is still there
/// and the answer is picked up when the service comes back.
/// </summary>
public class OrderState : SagaStateMachineInstance
{
    /// <summary>The order id. It is the correlation id of the whole flow.</summary>
    public Guid CorrelationId { get; set; }

    /// <summary>Current state name, for example "AwaitingPayment". Stored as text.</summary>
    public string CurrentState { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }
    public decimal TotalAmount { get; set; }

    /// <summary>Filled in when the order fails, so the API can explain what went wrong.</summary>
    public string? FailureReason { get; set; }

    public DateTime SubmittedAtUtc { get; set; }
    public DateTime? StockReservedAtUtc { get; set; }
    public DateTime? PaidAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime? FailedAtUtc { get; set; }
}
