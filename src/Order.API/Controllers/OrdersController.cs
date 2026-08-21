using FluentValidation;
using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Order.API.Contracts;
using Order.Domain.Entities;
using Order.Infrastructure.Persistence;
using Shared.Contracts.Events;
using Shared.Contracts.Models;

namespace Order.API.Controllers;

[ApiController]
[Route("api/orders")]
public class OrdersController : ControllerBase
{
    private readonly OrderDbContext _dbContext;
    private readonly IPublishEndpoint _publishEndpoint;
    private readonly IValidator<CreateOrderRequest> _validator;
    private readonly ILogger<OrdersController> _logger;

    public OrdersController(
        OrderDbContext dbContext,
        IPublishEndpoint publishEndpoint,
        IValidator<CreateOrderRequest> validator,
        ILogger<OrdersController> logger)
    {
        _dbContext = dbContext;
        _publishEndpoint = publishEndpoint;
        _validator = validator;
        _logger = logger;
    }

    /// <summary>
    /// Creates an order and starts the saga.
    ///
    /// The interesting part is what does NOT happen: the order row is saved and the
    /// OrderSubmitted event is published in ONE database transaction, thanks to the
    /// MassTransit transactional outbox. Publish() does not talk to RabbitMQ here, it
    /// writes a row into the outbox table; SaveChangesAsync commits both together and
    /// only then does MassTransit deliver the message.
    ///
    /// Without that, a crash between "order saved" and "event published" would leave
    /// an order that nobody ever processes (the dual-write problem).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CreateOrderResponse>> Create([FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);

            return ValidationProblem(ModelState);
        }

        var order = new Order.Domain.Entities.Order(
            request.CustomerId,
            request.Items.Select(i => new OrderItem(i.ProductId, i.ProductName, i.Quantity, i.UnitPrice)));

        _dbContext.Orders.Add(order);

        await _publishEndpoint.Publish(new OrderSubmitted(
            order.Id,
            order.CustomerId,
            order.Items.Select(i => new OrderItemDto(i.ProductId, i.ProductName, i.Quantity, i.UnitPrice)).ToList(),
            order.TotalAmount), cancellationToken);

        // Commits the order, its items and the outbox message in one transaction.
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Order accepted. OrderId={OrderId} CustomerId={CustomerId} Total={Total}",
            order.Id, order.CustomerId, order.TotalAmount);

        var response = new CreateOrderResponse(order.Id, order.TotalAmount, "Submitted");

        // 202 rather than 201: the order exists, but its fate is not decided yet.
        return AcceptedAtAction(nameof(GetById), new { id = order.Id }, response);
    }

    /// <summary>
    /// Returns the order together with the current saga state, which is the real
    /// answer to "what happened to my order?".
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderDetailsResponse>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var order = await _dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

        if (order is null)
            return NotFound(new { error = $"Order {id} not found." });

        var saga = await _dbContext.OrderSagaStates
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.CorrelationId == id, cancellationToken);

        // The saga row appears a moment after the order is saved, because the outbox
        // delivers OrderSubmitted only after the transaction commits.
        var sagaState = saga?.CurrentState ?? "Submitted";

        return Ok(new OrderDetailsResponse(
            order.Id,
            order.CustomerId,
            order.TotalAmount,
            order.CreatedAtUtc,
            sagaState,
            saga?.FailureReason,
            saga?.StockReservedAtUtc,
            saga?.PaidAtUtc,
            saga?.CompletedAtUtc,
            saga?.FailedAtUtc,
            order.Items.Select(i => new OrderItemResponse(i.ProductId, i.ProductName, i.Quantity, i.UnitPrice))
                .ToList()));
    }
}
