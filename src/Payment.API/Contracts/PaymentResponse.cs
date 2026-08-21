namespace Payment.API.Contracts;

/// <summary>What GET /api/payments/{orderId} returns.</summary>
public record PaymentResponse(
    Guid Id,
    Guid OrderId,
    decimal Amount,
    string Status,
    string? FailureReason,
    DateTime ProcessedAtUtc);
