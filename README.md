# Cross-the-Road Game Engine

A backend service for a step-based "cross-the-road" style game built with .NET 8, ASP.NET Core, SignalR, MediatR, and optional Redis persistence.

---

## Quick Start

### Without Docker (in-memory storage)

```bash
dotnet run --project src/TechTask.Api
```

The API starts on `http://localhost:5000`. Startup warnings are logged for missing Redis configuration.

### With Docker (Redis-backed)

```bash
docker-compose up --build
```

API is available at `http://localhost:8080`. Redis is used for both storage and the SignalR backplane automatically.

Docker verification:

```bash
docker-compose up --build
curl http://localhost:8080/games/00000000-0000-0000-0000-000000000000
```

The request should return `404`, confirming that the API container is reachable and Redis-backed startup completed.

### Run Tests

```bash
dotnet test
```

---

## Architecture

The solution follows a layered Clean Architecture:

```
src/
├── TechTask.Domain          # Pure business logic — entities, domain events, services
├── TechTask.Application     # Use case orchestration
├── TechTask.Infrastructure  # Persistence implementations (In-Memory, Redis)
└── TechTask.Api             # ASP.NET Core host — REST, SignalR hub, MediatR handlers

tests/
├── TechTask.Domain.Tests       # Unit tests (OutcomeEngine, MathService, Game state machine, InMemoryGameRepository)
└── TechTask.Integration.Tests  # Full game flow via WebApplicationFactory + SignalR client; idempotency, validation, concurrency
```

### Domain Layer

- **`Game`** — Aggregate root. Holds the immutable sequence, current step, status, and multiplier. `Advance()` and `CashOut()` enforce the state machine and raise domain events. Both throw `InvalidOperationException` on invalid transitions.
- **`OutcomeEngine`** — Generates the full lane sequence upfront at game start using a seeded (or random) RNG. The sequence is never modified after creation.
- **`MathService`** — Computes the per-step multiplier and runs the Monte Carlo simulation.
- **Domain events** (`StepAdvancedEvent`, `GameOverEvent`, `CashedOutEvent`) — implement MediatR's `INotification`. Raised by the aggregate, dispatched by the application layer.

### Application Layer

- **`GameService`** — Coordinates `StartGame`, `MoveForward`, and `CashOut` use cases. Acquires the per-game lock before any mutation, persists state, dispatches domain events via `IPublisher`, then releases the lock.

### Infrastructure Layer

- **`InMemoryGameRepository`** — `ConcurrentDictionary` for storage, `SemaphoreSlim` per game for locking.
- **`RedisGameRepository`** — `StackExchange.Redis` for storage (JSON), raw Lua `SET NX PX` / unlock script for distributed locking.
- **DI wiring** — `AddGameServices()` checks `Redis:ConnectionString`. Redis is used if set; otherwise falls back to in-memory with a startup warning.

### API Layer

- **`POST /games`** — Creates a game (REST). Requires `playerId`, bet amount, and risk level. Returns the game ID and initial state.
- **`GET /games/{id}`** — Reads current game state (REST).
- **`GameHub`** (SignalR, `/hubs/game`) — Supports `StartGame`, `JoinGame`, `MoveForward`, and `CashOut`. Calls `GameService`, verifies player ownership, and handles errors. Broadcasting is delegated to MediatR event handlers.
- **Event handlers** (`StepAdvancedEventHandler`, `GameOverEventHandler`, `CashedOutEventHandler`) — receive domain events from MediatR and push them to the correct SignalR group via `IHubContext<GameHub>`.

---

## Event-Driven Design (MediatR)

Game actions follow a clean publish/subscribe flow:

```
GameHub.MoveForward(gameId)
  └─► GameService.MoveForwardAsync()
        ├─ game.Advance()              ← raises StepAdvancedEvent or GameOverEvent
        ├─ repository.SaveAsync()      ← state persisted before events are dispatched
        └─ publisher.Publish(event)    ← MediatR dispatches in-process
              └─► StepAdvancedEventHandler
                    └─ hubContext.Clients.Group(...).SendAsync("StepResult", ...)
```

**Why this matters:**
- `GameService` has no dependency on SignalR. It knows nothing about `IHubContext`. It only publishes domain events.
- Additional consumers (audit log, analytics, wallet deduction) attach as new `INotificationHandler` implementations without touching existing code — open/closed principle in practice.
- The hub becomes a pure command dispatcher with no broadcasting logic.

---

## Real-Time Communication (SignalR)

### Client → Server

| Method | Parameters | Description |
|---|---|---|
| `StartGame` | `{ playerId, betAmount, riskLevel, targetRtp?, seed?, lanes? }` | Create a game over SignalR, subscribe the caller to its group, and emit `GameStarted` |
| `JoinGame` | `gameId: Guid, playerId: string` | Subscribe to an existing game after ownership is verified |
| `MoveForward` | `gameId: Guid, playerId: string, actionId: string?` | Advance one lane after ownership is verified. Pass an `actionId` for retry-safe idempotency (see below). |
| `CashOut` | `gameId: Guid, playerId: string, actionId: string?` | Cash out after ownership is verified. Same idempotency rules. |

### Server → Client

| Event | Payload | Dispatched by |
|---|---|---|
| `GameStarted` | `{ gameId, playerId, betAmount, totalLanes, riskLevel, targetRtp, status }` | `GameHub.StartGame` / `GameHub.JoinGame` |
| `StepResult` | `{ gameId, step, outcome, multiplier, currentPayout, status }` | `StepAdvancedEventHandler` |
| `GameOver` | `{ gameId, step, payout: 0 }` | `GameOverEventHandler` |
| `CashoutResult` | `{ gameId, step, multiplier, payout }` | `CashedOutEventHandler` |
| `Error` | `string` | `GameHub` (direct, caller only) |

### Action Idempotency

`MoveForward` and `CashOut` accept an optional client-supplied `actionId`. The game keeps a **bounded FIFO cache (cap 64)** of successfully processed action ids and rejects re-runs of any id in the cache as a silent no-op (no second mutation, no re-broadcast), even if other actions have been processed in between. A normal game produces ~21 actions (20 advances + cashout), so 64 leaves comfortable headroom; the cap bounds memory if a misbehaving or malicious client floods unique ids. Eviction is FIFO: the oldest entry is dropped first.

Clients should generate a fresh GUID per intended action and replay the same id on transient retries (network blip, client reconnect). To recover the previous response after a no-op, the client reads `GET /games/{id}` or rejoins via `JoinGame`. This is the most important production gap closed for a money game — a duplicated `MoveForward` will no longer advance twice.

`actionId` is intentionally optional: tests and trusted callers that don't need retry safety can omit it.

### Hub Error Handling

Every `GameHub` method funnels exceptions through a single `SendErrorAsync` helper:

- Known, safe exceptions (`InvalidOperationException` for invalid state transitions, `KeyNotFoundException` for missing games, `UnauthorizedAccessException` for player-id mismatch, `TimeoutException` for Redis lock acquire timeout) are forwarded to the caller as a SignalR `Error` event with their original message.
- Unknown exceptions are logged with full stack and downgraded to a generic `"Temporary server error. Please retry."` so internal details aren't leaked over the wire.
- `OperationCanceledException` is deliberately *not* caught — connection cancellation shouldn't be translated into a fake error message.

This gives clients a stable, narrow error contract regardless of which layer raised the exception.

### Health Endpoint

`GET /health` returns 200 OK when the process is healthy. When Redis is configured, the endpoint additionally probes `IConnectionMultiplexer.IsConnected`. The docker-compose API service runs this endpoint as its container healthcheck.

### Redis SignalR Backplane

When `Redis:ConnectionString` is configured, SignalR uses Redis pub/sub as a backplane. This allows multiple API instances to coordinate group broadcasts across nodes — a player connected to instance A will still receive events that originate on instance B.

The `ConnectionMultiplexer` is created with `AbortOnConnectFail = false`: brief Redis unavailability at startup does not crash the process, and the multiplexer reconnects in the background. Operations issued during a disconnect buffer briefly and surface a `RedisConnectionException` if the outage persists.

---

## Payout Model

**Multiplier formula:**

```
multiplier(n) = targetRtp / (1 - collisionProbability)^n
```

This is mathematically sound: for any step `n` the player cashes out at,

```
E[payout] = P(survive n steps) × bet × multiplier(n)
           = (1-p)^n × bet × (targetRtp / (1-p)^n)
           = bet × targetRtp
```

The expected return is exactly `targetRtp × bet` regardless of which step is chosen.

A player may also cash out before the first move. That zero-step cashout uses the initial multiplier `1.0`, so it returns the original bet before any risk is taken.

**Example** (Low risk `p=0.10`, RTP=0.95):

| Step | Multiplier |
|------|-----------|
| 1 | ×1.056 |
| 5 | ×1.609 |
| 10 | ×2.717 |
| 15 | ×4.588 |

**Risk levels:**

| Level | Collision Probability |
|---|---|
| Low | 10% |
| Medium | 20% |
| High | 30% |

---

## RTP Validation (Monte Carlo)

`MathService.RunMonteCarloSimulation` simulates 1,000,000 games where the player cashes out at a uniformly random step (1–20). The observed RTP converges to within ±1% of the target. The simulation is deterministic when a seed is provided.

The simulation reuses the same domain probability and multiplier logic as real games. `targetRtp` is also part of the seeded generation input, so the configured game RTP is stored with the game and participates in deterministic outcome generation.

The unit test `MonteCarloSimulation_ObservedRtpConvergesWithinOnePcOfTarget` verifies this for all three risk levels.

Seeded 1,000,000-round sample (`seed: 12345`, `targetRtp: 0.95`, cashout step uniformly distributed from 1 to 20):

| Risk | Target RTP | Observed RTP | Deviation |
|---|---:|---:|---:|
| Low | 0.950000 | 0.947929 | 0.218% |
| Medium | 0.950000 | 0.945969 | 0.424% |
| High | 0.950000 | 0.948238 | 0.185% |

---

## State Management & Concurrency

- Simultaneous moves are prevented by a per-game lock acquired before any mutation (semaphore in-memory, Lua `SET NX` in Redis).
- Each game stores `playerId`; SignalR actions must present the matching player ID before the game can be joined, advanced, or cashed out. In a production system this value should come from authenticated claims rather than client-supplied input.
- Each game stores a monotonic `version`. Mutation saves use compare-and-save semantics: the repository only writes if the persisted version matches the version read before mutation. This protects against stale writers if a distributed Redis lock expires during a long operation.
- State is always persisted **before** domain events are dispatched, and event dispatch runs after the per-game lock is released so SignalR/backplane delays do not extend the critical section.
- Domain methods explicitly reject invalid state transitions (`Advance` after GameOver, `CashOut` after GameOver, etc.). A zero-step cashout is valid and returns the original bet.
- The outcome sequence is generated once and stored as an immutable array — it cannot be altered during play.
- **End-of-road auto-cashout.** If the player advances onto the final lane safely, the game transitions to `CashedOut` automatically and emits both `StepAdvancedEvent` and `CashedOutEvent`. Without this, the player would be left in `Active` with no further valid `Advance` and forced to issue a separate `CashOut` for a payout already mathematically determined.
- **Lock ownership is tracked by the caller, not the repository.** `GameService` records a local `lockHeld` flag set only after `AcquireAndGetAsync` returns successfully, so a `WaitAsync` cancellation can never trigger a spurious `Release` on a semaphore the caller doesn't own.
- **Atomic initial Redis save.** The first persistence of a new game writes the JSON payload and version key together via `MSET`. A non-atomic two-step write could leave the version key missing on crash and brick all subsequent compare-and-save attempts.

### Retention & Cleanup

`InMemoryGameRepository` removes a game's semaphore from its lock dictionary the moment the game reaches a terminal state (`CashedOut` or `GameOver`). Without this, every finished game would leave a `SemaphoreSlim` resident for the lifetime of the process. The prune happens after the lock is released; a late waiter that slips in between release and removal gets an orphaned semaphore but is harmless — its mutation hits `EnsureActive()` and rejects.

The game **state** dictionary (`_store`) is intentionally **not** pruned here. In a real deployment the operational store is a database (Postgres, Redis with `EXPIRE`, etc.), and retention is a property of that store, not application code:

- **Relational DB** — terminated games are archived by a scheduled job and deleted from the hot table (often via partition drop).
- **Redis as primary** — `EXPIRE` set on the game key, with the TTL chosen to satisfy regulatory replay/dispute windows.
- **Audit / ledger store** — a separate, immutable, long-retention copy holds the full game record (bet, seed, sequence, every action, payout) for years; the operational store can be aggressively pruned because the ledger is the source of truth.

Adding cleanup to the in-memory store today would require choosing a retention window or a TTL mechanism without a real persistence layer to back it — work that belongs with the database/Redis migration rather than the in-memory dev fallback. The lock dictionary is different: its entries are pure runtime resources with no business meaning, so pruning them is unambiguous.

### Operational Concerns

- **Rate limiting.** `POST /games` and other HTTP endpoints are protected by a global fixed-window limiter (`Microsoft.AspNetCore.RateLimiting`), partitioned by client IP. Limits are config-driven via the `RateLimit` section (defaults: 30 req / 10s, no queueing). Exceeding the window returns `429 Too Many Requests`. The limiter resolves `IOptions<RateLimitOptions>` per request rather than capturing values at startup, so test fixtures (and future runtime config reloads) can override via `services.Configure<RateLimitOptions>` without fighting app-config build order.
- **Distributed tracing.** A small custom Serilog enricher (`TraceIdEnricher`) lifts `Activity.Current.TraceId` and `SpanId` onto every log event. ASP.NET Core starts a root activity per request automatically, so `TraceId` flows into every log line without per-call wiring — useful when correlating across services in the Stage 3 split (Notification, Wallet, Audit).
- **Container hardening.** The Dockerfile drops to the non-root `app` user provided by the `mcr.microsoft.com/dotnet/aspnet:8.0` base image. The container healthcheck calls `/health` so docker-compose / orchestrators only mark the API ready once Redis (when configured) is reachable.
- **CORS.** Currently `AllowAnyOrigin / AllowAnyMethod / AllowAnyHeader` for development convenience. **For production, narrow to the known frontend origins** — leaving wide-open CORS in front of authenticated endpoints expands the CSRF/CSWSH surface.
- **API versioning.** A single version exists today, so URLs are unprefixed (`/games`). When a breaking shape change is needed, the policy is to keep `/games` (treated implicitly as `v1`) and add `/v2/games` — existing clients are unaffected and migration is opt-in.
- **No Serilog bootstrap logger.** Serilog's `CreateBootstrapLogger()` produces a `ReloadableLogger` that gets frozen on host build. `WebApplicationFactory` runs the entry point once per test factory, and a second freeze on the same instance throws `"The logger is already frozen"`. We forgo the few microseconds of pre-host bootstrap logging to keep the test harness deterministic; logging via `app.Logger` / `ILogger<T>` works as soon as the host is built.

### Redis Lua Scripts

The Redis-side logic lives in `GameRedisScripts` (`TechTask.Infrastructure.Repositories`):

- **`Unlock`** — token-checked `DEL`. A caller releases the lock only if its token matches the stored value, so a stale or impersonating caller can't unlock someone else's lock after a TTL expiry.
- **`Save`** — atomic two-key write (`game:{id}` and `game:{id}:version`) with TTL, used for the very first save of a new game.
- **`SaveIfVersion`** — compare-and-save. Writes both keys only if the stored version matches the caller's expected version. Returns `1` on success, `0` on mismatch — the .NET side raises `InvalidOperationException` on `0`.

Each script runs atomically on the Redis server: no other client's commands can interleave while the script executes. That's the whole reason we use scripts — `GET` then two `SET`s as separate round-trips would let another writer slip in. Splitting state into `game:{id}` and `game:{id}:version` keeps the version comparison a single string equality check (no JSON parsing in Lua), and the script wrapper guarantees the two keys never get out of sync.

#### Future optimization — `LoadedLuaScript` pre-registration

Currently every save goes through `IDatabase.ScriptEvaluateAsync(string, ...)`. `StackExchange.Redis` hashes the source on the client, sends `EVALSHA`, and falls back to `EVAL` only if Redis answers `NOSCRIPT` (i.e. the server doesn't have the script cached yet). Once cached, every subsequent call is `EVALSHA` — fast.

For very high-volume deployments or environments where Redis might `SCRIPT FLUSH` aggressively, you can take it a step further:

1. Pre-compile each script via `LuaScript.Prepare(GameRedisScripts.SaveIfVersion)` once at startup.
2. Eagerly `LoadAsync(IServer)` against every primary node in the connection multiplexer to seed the script cache.
3. Keep the resulting `LoadedLuaScript` instances and call them via `db.ScriptEvaluateAsync(loaded, ...)`, which always uses the cached SHA without the source-fallback path.

This eliminates the one-time NOSCRIPT round-trip per Redis node and gives you typed parameter binding (`new { gameKey, versionKey, payload, ttlMs }` vs positional `KEYS`/`ARGV` arrays). For the assessment scope it's not needed — the current `EVALSHA` cache built into the client covers the common case — but it's the natural next step under load.

### Event Delivery & Recovery

SignalR delivery is best-effort: if a client disconnects or the process crashes after state is persisted but before an event is observed, the client can recover by reconnecting and calling `GET /games/{id}` or `JoinGame(gameId, playerId)` to retrieve the latest state. A production implementation would add an outbox table/stream so state changes and outbound events are persisted atomically and retried by a background dispatcher.

---

## Scalability Evolution Path

The current architecture is intentionally designed to evolve:

### Stage 1 — Current: Single instance
In-memory storage, no backplane. Suitable for development and low-traffic deployments.

### Stage 2 — Horizontal scaling (multi-instance)
Enable Redis (`Redis:ConnectionString` in config):
- **RedisGameRepository** handles shared state and distributed locking across instances.
- **Redis SignalR backplane** ensures group broadcasts reach clients regardless of which instance they're connected to.

No code changes required — only configuration.

### Stage 3 — High scale / microservices
At very high user counts, the service would be split:

| Service | Responsibility |
|---|---|
| Game Engine | Game logic, outcome generation, state |
| Notification Service | WebSocket connections (SignalR) |
| Wallet Service | Bet deduction, payout crediting |
| Audit/Ledger Service | Immutable compliance record |

**Kafka** replaces MediatR's in-process `IPublisher` for cross-service communication:
- `game.events` topic consumed by Notification, Wallet, and Audit services in parallel.
- **Kafka is chosen over RabbitMQ** because gaming is a regulated industry: Kafka retains events permanently, enabling replay for dispute resolution, compliance audits, and analytics — RabbitMQ deletes messages after consumption.
- The **Outbox pattern** guarantees at-least-once delivery: domain events are written atomically with state, then a background worker reliably publishes to Kafka — eliminating data loss if the service crashes between save and publish.
- **Event Sourcing** becomes attractive at this stage: game state is derived by replaying events rather than stored directly, giving a full audit trail for free.

**Managed SignalR** (Azure SignalR Service or Pusher) offloads the cost of maintaining thousands of persistent WebSocket connections per instance.

The current MediatR handlers already define the correct interface (`INotificationHandler<T>`). Migrating to Kafka means replacing the in-process publisher with a Kafka producer — event handler contracts remain unchanged.

---

## Design Decisions & Trade-offs

| Decision | Rationale |
|---|---|
| Outcome sequence stored as array | Simple, cheap, avoids re-generating per step |
| Multiplier derived from RTP formula | Mathematically provable fairness |
| `playerId` stored with game state | Prevents a caller who only knows a game ID from joining or mutating another player's game |
| Per-game locking (not global) | High concurrency for many simultaneous games |
| Versioned compare-and-save | Rejects stale mutations even if a Redis lock expires unexpectedly |
| Redis lock via raw Lua | No extra dependency; atomic SET NX + token-checked DEL |
| In-memory fallback | Zero-config dev experience without Redis |
| SignalR `StartGame` plus REST `POST /games` | Satisfies the required REST endpoint while also supporting the documented real-time start-game interaction |
| Best-effort SignalR delivery with state recovery | Keeps the assessment implementation small; clients recover from missed events by re-reading game state |
| `Game.Restore` static factory | Allows Redis deserialization without reflection hacks; constructor-raised events are discarded so restoration doesn't re-fire `GameStartedEvent` |
| MediatR domain events for **all** lifecycle stages | `GameStartedEvent`, `StepAdvancedEvent`, `GameOverEvent`, `CashedOutEvent` are uniformly published — no hub-direct broadcasts. The hub adds the caller to the game's group **before** invoking `StartGameAsync` so the broadcast reaches them. |
| State persisted before events dispatched | Handlers always see consistent, durable state |
| Caller-tracked lock ownership (`lockHeld` flag) | Avoids spurious `Release` on a non-acquired semaphore if `WaitAsync` is cancelled; works without AsyncLocal flow assumptions |
| Atomic two-key Redis save via `MSET` | Crash between game-key and version-key writes would otherwise leave a game permanently unmutatable |
| Terminal-state lock prune in `InMemoryGameRepository` | Bounded memory: finished games no longer accumulate semaphores. State store retention is deferred to the future DB/Redis layer. |
| Single `StartGameRequest.Validate()` | Both `POST /games` and `GameHub.StartGame` go through the same validator, eliminating drift between REST and SignalR entry points |
| Optional `actionId` for idempotency, bounded FIFO cache (cap 64) | Remembers the full set of recent action ids so a retry of any prior action — not just the most recent — is rejected. The cap bounds memory against a flooding client; a normal game uses far fewer than 64 ids. |
| Hub-wide `SendErrorAsync` funnel | Single helper translates known safe exceptions (`InvalidOperationException`, `KeyNotFoundException`, `UnauthorizedAccessException`, `TimeoutException`) to the SignalR `Error` event with their message and downgrades unknown ones to a generic retry message + structured log. Stable client contract; no internal details leak. |
| `IOptions<RateLimitOptions>` resolved per request | Decouples limit values from app-config build order so test fixtures override reliably via `services.Configure<RateLimitOptions>`. |
| No Serilog bootstrap logger | `CreateBootstrapLogger` + `WebApplicationFactory` re-runs collide on the freeze step. Skipping it costs only the few microseconds before the host is built. |
| Auto-cashout at end-of-road | Reuses existing `CashedOut` status rather than introducing a new terminal state — fewer surface changes, same payout math. Client receives both `StepResult` and `CashoutResult` so existing handlers fire naturally. |
| Per-save Redis TTL via Lua | Bounds key growth without a separate cleanup job. Refreshing on each save means active games never expire and terminated games age out after `KeyTtlHours` of silence. |
| `AbortOnConnectFail = false` | Brief Redis unavailability at startup no longer crashes the process; the multiplexer reconnects in the background. |
| Custom `RedisHealthCheck` over a package dependency | One small file, no extra NuGet — sufficient for `IConnectionMultiplexer.IsConnected`. |
| `GameOptions` lives in `TechTask.Application` | Domain configuration, not infrastructure; keeps the Application layer self-contained and removes an Infrastructure dependency from layers that only need the option shape. |
| Built-in `Microsoft.AspNetCore.RateLimiting` partitioned by client IP | No extra dependency, fixed-window per IP is sufficient for the assessment surface; limits are config-driven so ops can retune without redeploying code. |
| Custom Serilog `TraceIdEnricher` over `Serilog.Enrichers.*` packages | One file, zero NuGet, pulls directly from `Activity.Current` — survives the Stage 3 split where downstream services need W3C trace correlation. |
| Single API version with explicit `/v2/*` migration policy | Avoids URL noise while only one shape exists; keeps a clear, low-friction path when a breaking change forces a second version. |
| Swagger XML doc comments via `GenerateDocumentationFile` | Comments on controller actions surface in `/swagger` automatically — no extra annotation libraries. |
| `partial class Program` | Exposes entry point for `WebApplicationFactory` in integration tests |

---

## Configuration

```json
{
  "Game": {
    "DefaultTargetRtp": 0.95,
    "MaxLanes": 20
  },
  "Redis": {
    "ConnectionString": "",
    "KeyTtlHours": 168
  },
  "RateLimit": {
    "PermitLimit": 30,
    "WindowSeconds": 10,
    "QueueLimit": 0
  }
}
```

Set `Redis:ConnectionString` (or `Redis__ConnectionString` env var) to enable Redis storage, distributed locking, and the SignalR backplane simultaneously.

`Redis:KeyTtlHours` (default 168 = 7 days) is applied to both the game JSON and version keys on every save. Active games are kept alive by ongoing mutations; terminated games naturally expire after the TTL window with no further activity, bounding storage growth without an explicit cleanup job.
