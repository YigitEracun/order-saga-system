using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Payment.API.Contracts;
using Payment.Infrastructure.Persistence;

namespace Payment.API.Controllers;

[ApiController]
[Route("api/payments")]
public class PaymentsController : ControllerBase
{
    private readonly PaymentDbContext _dbContext;

    public PaymentsController(PaymentDbContext dbContext) => _dbContext = dbContext;

    /// <summary>
    /// Shows what happened to the payment of one order. Useful in the demo to prove
    /// the money side agrees with the saga state.
    /// </summary>
    [HttpGet("{orderId:guid}")]
    public async Task<ActionResult<PaymentResponse>> GetByOrderId(Guid orderId, CancellationToken cancellationToken)
    {
        var payment = await _dbContext.Payments
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrderId == orderId, cancellationToken);

        if (payment is null)
            return NotFound(new { error = $"No payment found for order {orderId}." });

        return Ok(new PaymentResponse(payment.Id, payment.OrderId, payment.Amount,
            payment.Status.ToString(), payment.FailureReason, payment.ProcessedAtUtc));
    }
}
