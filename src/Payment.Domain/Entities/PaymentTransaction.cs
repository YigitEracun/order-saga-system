namespace Payment.Domain.Entities;

public enum PaymentStatus
{
    Completed = 1,
    Declined = 2
}

/// <summary>
/// The record of one payment attempt for one order.
///
/// Named "PaymentTransaction" rather than "Payment" because the root namespace is
/// already called Payment - a class with the same name would fight with it.
/// </summary>
public class PaymentTransaction
{
    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public decimal Amount { get; private set; }
    public PaymentStatus Status { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTime ProcessedAtUtc { get; private set; }

    private PaymentTransaction() { }

    private PaymentTransaction(Guid orderId, decimal amount, PaymentStatus status, string? failureReason)
    {
        Id = Guid.NewGuid();
        OrderId = orderId;
        Amount = amount;
        Status = status;
        FailureReason = failureReason;
        ProcessedAtUtc = DateTime.UtcNow;
    }

    public static PaymentTransaction Completed(Guid orderId, decimal amount)
        => new(orderId, amount, PaymentStatus.Completed, null);

    public static PaymentTransaction Declined(Guid orderId, decimal amount, string reason)
        => new(orderId, amount, PaymentStatus.Declined, reason);
}
