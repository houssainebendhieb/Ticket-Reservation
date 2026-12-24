
---

## Tech stack

- **ASP.NET Core** (.NET 10) — Web API
- **Entity Framework Core** + **SQL Server** — data access & migrations
- **RabbitMQ** — message broker (Docker)
- **xUnit** + `WebApplicationFactory` — integration/concurrency tests

---

## The 5 backend concepts

| Concept | Where it's implemented |
|---|---|
| **Concurrency** | 20 parallel booking requests on the same seat → exactly 1 succeeds |
| **Locking** | `SELECT ... WITH (UPDLOCK, ROWLOCK)` inside a transaction serializes requests |
| **Messaging** | RabbitMQ queues: `booking.created`, `booking.expiry`, `booking.expired` |
| **Idempotency** | `Idempotency-Key` header + `IdempotencyRecords` table (key + body hash) |
| **Reliability** | Durable queues, persistent messages, manual acks, TTL + Dead-Letter Queue |

---

## How it works

### Booking flow
1. Client sends `POST /api/bookings` with an `Idempotency-Key` header.
2. If the key was already processed → **replay** the original response (same key + same body hash).
   Same key + different body → `422 Unprocessable Entity`.
3. Otherwise: start a transaction, lock the seat row (`UPDLOCK, ROWLOCK`),
   verify it's `Available`, insert the booking (`Held`) + idempotency record.
4. Commit. Publish `BookingCreated` and a delayed `BookingExpiry` (TTL = 10 min).
5. Return `200` immediately — payment/email are processed **asynchronously** by a worker.

### Seat expiry
- A message is published to `booking.expiry` with **TTL = 10 minutes**.
- If the user pays in time → booking becomes `Paid`; the expiry worker sees `Paid` and **ignores** it.
- If unpaid after 10 min → the message **dead-letters** to `booking.expired` → worker sets
  booking `Expired` and releases the seat (`Available`).

### Concurrency guarantee
- **Pessimistic lock** (`UPDLOCK, ROWLOCK` + transaction) serializes requests for the same seat.
- **Filtered unique index** on `Bookings(SeatId) WHERE Status IN (Held, Paid)` is the final
  safety net — even if the lock is bypassed, the DB refuses a second active booking.

---

## Test results

Concurrency test — 20 parallel requests for the same seat:

| Version | Result |
|---|---|
| Naive (no lock, no catch) | `1×200, 19×500` (unhandled unique-index violation) |
| + try/catch | `1×200, 19×409` (clean conflict) |
| + pessimistic lock | `1×200, 19×409`, losers **wait** then see `Held` |
| **DB state** | always **1 booking**, seat `Held` — **0 oversells** |

---

## How to run

```bash
# 1. Start RabbitMQ
docker run -d --name rabbitmq -p 5672:5672 -p 15672:15672 rabbitmq:3.13-management-alpine

# 2. Apply migrations
dotnet ef database update

# 3. Run the API
dotnet run

# 4. Run the concurrency test
dotnet test