namespace Order.Domain.Entities;

/// <summary>
/// The customer's order: who ordered what, for how much.
///
/// Note what is NOT here: there is no Status column. The saga instance is the single
/// source of truth for where the order stands. Keeping a second status here would
/// mean two places that can disagree with each other, which is exactly the kind of
/// bug distributed systems are famous for. The read endpoint joins the two instead.
/// </summary>
public class Order
{
    private readonly List<OrderItem> _items = new();

    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public decimal TotalAmount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<OrderItem> Items => _items;

    private Order() { }

    public Order(Guid customerId, IEnumerable<OrderItem> items)
    {
        Id = Guid.NewGuid();
        CustomerId = customerId;
        CreatedAtUtc = DateTime.UtcNow;

        _items.AddRange(items);

        // The total is calculated here, never taken from the client - a caller must
        // not be able to decide what their own order costs.
        TotalAmount = _items.Sum(i => i.UnitPrice * i.Quantity);
    }
}
