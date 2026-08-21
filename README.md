# Order System — Distributed Saga Orchestration on .NET 9

A small e-commerce order flow split across four independent services, built to show
how a business transaction is completed **across service boundaries** when there is
no shared database and no distributed transaction to fall back on.

This is a portfolio project. The goal is not to ship to production, it is to
implement the patterns correctly and make them easy to see running:

- **Saga pattern** (orchestration, using a MassTransit state machine)
- **Event-driven communication** over RabbitMQ
- **Compensating transactions** (undoing work that already succeeded)
- **Idempotent consumers** (surviving at-least-once delivery)
- **Transactional outbox** (solving the dual-write problem)
- **Retry policies and dead letter queues**

---

## 1. Architecture overview

Four ASP.NET Core services, each with its own PostgreSQL database, talking to each
other only through RabbitMQ. No service ever calls another service directly.

| Service | Responsibility | Database |
|---|---|---|
| **Order.API** | Accepts orders and **orchestrates the saga** | `order_db` |
| **Inventory.API** | Reserves and releases stock | `inventory_db` |
| **Payment.API** | Simulates charging the customer | `payment_db` |
| **Notification.API** | Sends the "email" (logs it) | *none — stateless* |

The full diagram, including the state machine, is in
[`docs/architecture.puml`](docs/architecture.puml). It contains two diagrams:
the component view and the saga state transitions.

```
Submitted
  └─ publish StockReservationRequested ──▶ AwaitingStockReservation
                                              │
        StockReserved ─────────────────────────┼──▶ AwaitingPayment
        StockReservationFailed ────────────────┘        │
                        (no compensation needed)         │
                                                         │
        PaymentCompleted ────────────────────────────────┼──▶ Completed  (OrderShipped)
        PaymentFailed ───────────────────────────────────┘
                        └─ publish StockReleaseRequested ──▶ Compensating
                                                                │
                                             StockReleased ─────┴──▶ Failed  (OrderFailed)
```

### Project layout

```
OrderSystem.sln
├── src/
│   ├── Order.API / Order.Domain / Order.Infrastructure          ← the saga lives here
│   ├── Inventory.API / Inventory.Domain / Inventory.Infrastructure
│   ├── Payment.API / Payment.Domain / Payment.Infrastructure
│   ├── Notification.API                                          ← consumers only
│   ├── Shared.Contracts        ← event/message contracts, zero dependencies
│   └── Shared.Infrastructure   ← idempotency filter, correlation logging, error handling
├── tests/
│   └── Order.Saga.Tests        ← the saga flows, verified without any infrastructure
├── docker/postgres/init-databases.sql
├── docker-compose.yml
└── docs/architecture.puml
```

Each service follows Clean Architecture layering: `Domain` (entities and rules),
`Application` (use cases — a folder inside each API project), `Infrastructure`
(EF Core, persistence) and `API` (controllers, consumers, composition root).

`Shared.Contracts` deliberately has **no NuGet dependencies at all**. A contracts
library that dragged in EF Core or MassTransit would force every consumer of those
contracts into the same technology choices.

---

## 2. Why a saga, and not a two-phase commit?

The flow "reserve stock → take payment → ship" touches three databases owned by
three services. A single ACID transaction across all three would require a
distributed transaction (2PC / XA), and that is a bad fit here for three reasons:

1. **It blocks.** 2PC holds locks in every participant until the coordinator says
   commit. One slow payment provider would hold inventory rows locked for everyone.
2. **The coordinator is a single point of failure.** If it dies between prepare and
   commit, participants are stuck in doubt, still holding their locks.
3. **The participants usually cannot support it anyway.** A real payment gateway is
   an HTTP API, not an XA resource. You cannot "roll back" a charge — you can only
   issue a refund, which is a *new* transaction.

A saga accepts this reality: the flow is a sequence of **local** transactions, each
committing immediately in its own database, and every step has a matching
**compensating action** that semantically undoes it. There is no global rollback —
there is a deliberate sequence of forward and backward steps.

The trade-off is that the system is **eventually consistent**: for a short moment
stock is reserved for an order that will end up cancelled. That is why `POST /api/orders`
returns `202 Accepted` rather than `201 Created` — the order exists, but its outcome
is not decided yet.

**Orchestration over choreography.** In choreography each service would listen for
the previous service's event and decide what to do next, which spreads the business
flow across four codebases and makes "what happens when payment fails?" impossible to
answer without reading all of them. Here one class — `OrderStateMachine` — owns the
whole flow, so the process is readable in one place. The cost is that Order.API
becomes a central component, which is an acceptable price for this much clarity.

---

## 3. Why database-per-service?

Every service owns its own schema and no other service may touch it. Inventory
cannot `JOIN` on orders; it has to ask for what it needs through a message.

- **Independent deployability.** Adding a column to `payments` cannot break Order.API,
  because Order.API cannot see that table.
- **The service owns its rules.** If any service could write to `products`, the stock
  invariants in `Product.Reserve()` would be worthless — someone would eventually
  bypass them with a direct `UPDATE`.
- **It forces honest boundaries.** A shared database quietly turns "microservices"
  into a distributed monolith, where the real coupling lives in the schema.

The cost is exactly what the rest of this project is about: no cross-service
transactions and no cross-service joins, which is why the saga exists.

> **Practical note:** the `docker-compose.yml` runs **one** PostgreSQL container with
> three separate databases inside it. The isolation that matters — separate schemas,
> separate connection strings, no shared tables — is fully preserved, while a demo
> machine does not have to run three database containers. In production these would be
> three separate instances.

---

## 4. Why the outbox pattern?

When Order.API accepts an order it has to do two things:

1. `INSERT` the order into its own database
2. publish `OrderSubmitted` to RabbitMQ

These are two different systems, so they cannot share a transaction. This is the
**dual-write problem**, and both naive orderings are broken:

- **Save first, then publish** — if the process crashes in between, the order exists in
  the database but no saga ever starts. The customer sees an order that silently never
  progresses.
- **Publish first, then save** — if the save fails, a saga starts reserving stock and
  charging a card for an order that does not exist.

The **transactional outbox** removes the second system from the critical path.
`_publishEndpoint.Publish(...)` does not talk to RabbitMQ; it writes a row into an
`OutboxMessage` table in the *same* database. `SaveChangesAsync()` then commits the
order, its items and the outbox row in **one local transaction**. A background
delivery service in MassTransit picks up unsent rows and pushes them to the broker,
retrying until it succeeds.

The result: either both happened or neither did. Delivery becomes "at least once"
instead of "maybe", which is exactly the guarantee the idempotency filter below is
built to handle.

Enabled in [`Order.API/Program.cs`](src/Order.API/Program.cs) with
`AddEntityFrameworkOutbox<OrderDbContext>(o => { o.UsePostgres(); o.UseBusOutbox(); })`.

### Idempotency — the other half of that guarantee

Because delivery is at-least-once, every consumer must tolerate seeing the same
message twice. That is handled generically, not per consumer:
`IdempotencyFilter<TMessage>` in `Shared.Infrastructure` runs around **every**
consumer in every stateful service. It checks `(MessageId, MessageType)` against a
`processed_messages` table and skips anything already handled.

One detail worth pointing out: the dedup row is staged in the change tracker
**before** the consumer runs, so the consumer's own `SaveChangesAsync()` commits the
business change and the dedup row together. Marking the message afterwards, in a
separate transaction, would leave a window where the work was done but the message
was not marked — and a redelivery would do it twice.

Notification.API is the deliberate exception: it is stateless and has no database, so
it has no dedup table. Logging the same notification twice is harmless, and adding a
database purely for deduplication would defeat the point of keeping it stateless.

### Retries and dead letter queues

Every receive endpoint uses an exponential retry policy (3 attempts, ~1s / 2s / 4s).
Transient problems — a database blip, a service restarting — resolve themselves.
When all attempts fail, MassTransit moves the message to the endpoint's
`<queue-name>_error` queue, which you can inspect in the RabbitMQ management UI at
<http://localhost:15672>. Nothing is ever silently dropped.

---

## 5. How to run

**Requirements:** Docker Desktop. Nothing else — no local .NET or PostgreSQL needed.

```bash
docker compose up --build
```

First start takes a few minutes while the images build. The APIs run their EF Core
migrations on boot, and Inventory seeds a catalogue of 8 products.

| What | Where |
|---|---|
| Order.API (Swagger) | <http://localhost:5001/swagger> |
| Inventory.API (Swagger) | <http://localhost:5002/swagger> |
| Payment.API (Swagger) | <http://localhost:5003/swagger> |
| Notification.API | <http://localhost:5004/swagger> |
| RabbitMQ management UI | <http://localhost:15672> — `guest` / `guest` |
| Seq (all logs, all services) | <http://localhost:8081> |

Every service also exposes `GET /health`.

To start clean (wipes the databases and re-seeds):

```bash
docker compose down -v
```

> **Windows / PowerShell users:** `curl` is an alias for `Invoke-WebRequest` in
> Windows PowerShell, which does not understand these flags. Use `curl.exe` instead of
> `curl` in the commands below, or run them from Git Bash / WSL.

### Following one order through the logs

Open Seq at <http://localhost:8081> and filter on the order id:

```
CorrelationId = 'PASTE-ORDER-ID-HERE'
```

You will see one continuous story across all four services, including a
`SAGA ...: AwaitingPayment -> Compensating` line for every state transition.

---

## 6. Demo scenarios

The seeded catalogue uses fixed product ids so these commands keep working after
every `docker compose down -v`:

| Product | Id | Price | Stock |
|---|---|---|---|
| Developer Laptop 16" | `a1000000-0000-0000-0000-000000000001` | 1899.00 | 12 |
| Wireless Mouse | `a1000000-0000-0000-0000-000000000002` | 39.90 | 250 |
| 1080p Webcam | `a1000000-0000-0000-0000-000000000006` | 79.90 | 5 |

See the whole list with:

```bash
curl http://localhost:5002/api/products
```

---

### Scenario A — the happy path

An order below the payment decline threshold goes all the way through.

```bash
curl -X POST http://localhost:5001/api/orders \
  -H "Content-Type: application/json" \
  -d '{
    "customerId": "c1000000-0000-0000-0000-000000000001",
    "items": [
      {
        "productId": "a1000000-0000-0000-0000-000000000002",
        "productName": "Wireless Mouse",
        "quantity": 2,
        "unitPrice": 39.90
      }
    ]
  }'
```

The response is `202 Accepted` with the new `orderId`. Wait a second, then ask what
happened to it:

```bash
curl http://localhost:5001/api/orders/PASTE-ORDER-ID-HERE
```

**Expected:** `"sagaState": "Completed"`. In the logs, Notification.API prints
`EMAIL SENT | ... Subject="Your order is on its way"`, and Payment.API confirms it:

```bash
curl http://localhost:5003/api/payments/PASTE-ORDER-ID-HERE
```

---

### Scenario B — out of stock (fails with no compensation)

First force the webcam out of stock:

```bash
curl -X POST http://localhost:5002/api/products/a1000000-0000-0000-0000-000000000006/set-stock \
  -H "Content-Type: application/json" \
  -d '{ "quantity": 0 }'
```

Then order one:

```bash
curl -X POST http://localhost:5001/api/orders \
  -H "Content-Type: application/json" \
  -d '{
    "customerId": "c1000000-0000-0000-0000-000000000001",
    "items": [
      {
        "productId": "a1000000-0000-0000-0000-000000000006",
        "productName": "1080p Webcam",
        "quantity": 1,
        "unitPrice": 79.90
      }
    ]
  }'
```

**Expected:** `"sagaState": "Failed"` with a `failureReason` explaining the shortage.

**The point of this scenario:** the saga goes straight from
`AwaitingStockReservation` to `Failed`. It never enters `Compensating`, because
nothing was ever reserved — there is nothing to undo. Payment is never even asked:

```bash
curl http://localhost:5003/api/payments/PASTE-ORDER-ID-HERE   # 404, no payment exists
```

---

### Scenario C — payment declined (compensating transaction)

Payment.API declines any order at or above **5000** (`PaymentSimulation__DeclineAtOrAboveAmount`).
Three laptops cost 5697.00, so this order will reserve stock successfully and *then*
be declined.

Note the laptop stock before you start:

```bash
curl http://localhost:5002/api/products
```

Place the order:

```bash
curl -X POST http://localhost:5001/api/orders \
  -H "Content-Type: application/json" \
  -d '{
    "customerId": "c1000000-0000-0000-0000-000000000001",
    "items": [
      {
        "productId": "a1000000-0000-0000-0000-000000000001",
        "productName": "Developer Laptop 16\"",
        "quantity": 3,
        "unitPrice": 1899.00
      }
    ]
  }'
```

**Expected:** `"sagaState": "Failed"`, `failureReason` mentioning the decline threshold.

**The point of this scenario** is what happens in between. Watch the logs and you will
see the full sequence:

```
SAGA ...: Submitted -> AwaitingStockReservation
SAGA ...: AwaitingStockReservation -> AwaitingPayment   (stock reserved)
SAGA ...: AwaitingPayment -> Compensating               (payment failed - releasing reserved stock)
SAGA ...: Compensating -> Failed                        (stock released)
```

Now check the catalogue again — the laptop's `availableQuantity` is back to what it
was, and `reservedQuantity` is back to zero:

```bash
curl http://localhost:5002/api/products
```

That is the compensating transaction. Without it, those three laptops would stay
locked forever for an order that was never paid for.

Note also that the saga only reports `Failed` **after** Inventory confirms the release
with `StockReleased`. It never claims the order failed while stock is still held.

---

### Scenario D — stop a service and watch messages queue up

This shows why asynchronous messaging matters: a service being down delays the flow,
it does not break it.

```bash
docker compose stop payment-api
```

Place a normal order (Scenario A). Then:

```bash
curl http://localhost:5001/api/orders/PASTE-ORDER-ID-HERE
```

**Expected:** the saga is stuck at `"sagaState": "AwaitingPayment"`. Stock is already
reserved and the saga is patiently waiting.

Open <http://localhost:15672> → **Queues** and find the endpoint that consumes
`PaymentRequested`. Its **Ready** count is 1 — the message is safely sitting in
RabbitMQ, not lost. Now bring the service back:

```bash
docker compose start payment-api
```

Within seconds the queue drains, the saga moves to `Completed`, and Notification.API
logs the email. Nothing had to be retried by hand.

> **Bonus — dead letter queues:** to see the `_error` queues fill up, stop
> `postgres` instead. The consumers will fail all 3 retry attempts and MassTransit
> will move those messages to `<queue-name>_error`, visible in the same UI.

---

## 7. Technology stack

| Area | Choice |
|---|---|
| Runtime | .NET 9 / ASP.NET Core |
| Messaging | RabbitMQ + MassTransit 8 |
| Saga | `MassTransitStateMachine`, persisted with the EF Core saga repository |
| Outbox | MassTransit EF Core transactional outbox (`AddEntityFrameworkOutbox`) |
| Persistence | PostgreSQL 16, EF Core 9 (Npgsql), code-first migrations |
| Logging | Serilog — structured, `CorrelationId` on every line, console + Seq |
| Validation | FluentValidation |
| API docs | Swashbuckle / Swagger UI |
| Tests | xUnit + MassTransit test harness (in-memory transport) |
| Packaging | Docker + Docker Compose, health checks on every service |

### Running the tests

The saga's three flows are covered by tests that run the **real** `OrderStateMachine`
on MassTransit's in-memory transport — no PostgreSQL, no RabbitMQ, no Docker:

```bash
dotnet test
```

They assert the things that are easy to get wrong: that the happy path publishes
`OrderShipped`, that an out-of-stock order **never** publishes `StockReleaseRequested`,
and that a declined payment goes through `Compensating` before reaching `Failed`.

---

## Things deliberately left out

This is a demonstration of distributed transaction patterns, so a few things a real
system would need are intentionally missing: authentication and authorization, a real
payment gateway, a real email provider, pagination, rate limiting, and a saga timeout
for orders that get stuck waiting for a reply that never comes (MassTransit's
`Schedule` would handle that).

Migrations are applied at application startup, which is convenient for a demo but
would be a separate deployment step in production.
