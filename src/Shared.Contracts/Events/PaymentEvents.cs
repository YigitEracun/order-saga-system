namespace Shared.Contracts.Events;

/// <summary>Saga -> Payment: charge the customer for this order.</summary>
public record PaymentRequested(Guid OrderId, decimal Amount);

/// <summary>Payment -> Saga: the charge succeeded.</summary>
public record PaymentCompleted(Guid OrderId);

/// <summary>Payment -> Saga: the charge was declined.</summary>
public record PaymentFailed(Guid OrderId, string Reason);
