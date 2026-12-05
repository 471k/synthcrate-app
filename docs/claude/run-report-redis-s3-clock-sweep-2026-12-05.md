# Run report: StackExchange.Redis 3.5.0, AWSSDK.S3 4.1.4, the Clock sweep fix, the TODO refresh (D46, 2026-12-05)

Prompt: `docs/claude/overnight-prompt-redis-s3-clock-sweep-2026-12-05.md` (Desktop's D46). Run by Claude Code on
2026-12-05, autonomously. Go-ahead: PD79–PD81 (a). Parts C and D have no go-ahead and stay local.

This report sits on Part A's branch as its records commit. Part B's PR, Part C's root cause and local proof, and Part D's
diff are in `claude-shared\handoffs\code-report-redis-s3-clock-sweep-2026-12-05.md`, written after them.

| Part | Branch | Outcome when this report was written |
|---|---|---|
| §0 | — | state matched; six merged branches deleted with `-d` (PD81) |
| A | `chore/deps-redis-2026-12-05` | bump committed (`49aa33a`), full suite green; PR next |
| B | `chore/deps-s3-2026-12-05` | runs from the updated `main` after A merges |
| C | `fix/clock-sweep-redis-2026-12-05` | local only |
| D | consultation `docs/todo-refresh-2026-12-05` | local only |

## 0. Live state and PD81

Every line of §0 matched: tree clean on `main`; `main` = `origin/main` = `f27c6a6`; open PRs #56 and #63, both
Dependabot; consultation clean at `220432d`. `git fetch --prune` dropped the two remote branches GitHub had already
deleted and showed Dependabot's branch for #63.

PD81 (a), safe deletes only, none refused:

| Repo | Branch | Was |
|---|---|---|
| app | `docs/ddex-followups-2026-12-05` | `ca1bb87` |
| app | `feat/route-splitting-2026-12-05` | `09d327f` |
| app | `fix/taken-down-release-edits-2026-12-05` | `cf53cd9` |
| app | `feat/route-prefetch-2026-12-05` | `71afeb9` |
| app | `chore/deps-safe-2026-12-05` | `76dac28` |
| consultation | `docs/todo-reconcile-2026-12-05` | `2d3fbcb` |

## Part A. StackExchange.Redis 3.4.35 → 3.5.0 (PD79 a)

Both references bumped (`SynthCrate.Application.csproj:14`, `SynthCrate.Infrastructure.csproj:22`), nothing else. The
build was clean with no code change.

### 3.5.0 upgrade notes against the app

From the 3.5.0 release notes (GitHub release, 2026-12-02), checked against live source:

| Note | Touches the app? |
|---|---|
| `HashSlot("key")` can become ambiguous (CS0121) on C# 12 and earlier | No. Every project targets net10.0 (C# 14, where `[OverloadResolutionPriority]` applies), and the app never calls `HashSlot` |
| New interface members (`IConnectionMultiplexer.HashSlot(RedisChannel)`, Redis 8.12 methods on `IDatabase`/`IDatabaseAsync`/`IServer`) | No. Nothing implements these interfaces by hand; unit and integration tests fake them with `Substitute.For<…>()`, which picks the new members up |
| New enum value `ConnectionFailureType.Reauthentication` | No. There is no `switch` over `ConnectionFailureType` |
| Experimental Redis 8.12 APIs behind `SER011` | Not used |
| Sentinel follows the replicas sentinel lists | No Sentinel; one endpoint from `Redis:ConnectionString` |
| `READONLY` reply triggers an immediate role re-read | Single primary, no replicas |
| Transactions with primary-only work go to the primary under `PreferReplica` | No `CreateTransaction`, no `PreferReplica` |
| Replicas answering `LOADING` are taken out of selection | No replicas |
| A failed subscribe is retried from the heartbeat while its connection stays up | Yes, indirectly: the SignalR Redis backplane is the app's only pub/sub. An improvement; the restart check below shows the four hubs resubscribe as before |

Connection setup (`InfrastructureServiceExtensions.cs`) is unchanged: `ConnectionMultiplexer.Connect(… ",abortConnect=false")`
for the app, `AddStackExchangeRedisCache` and the SignalR backplane with its `ConnectionFactory` and
`RedisConnectionWait`. `OpenTelemetry.Instrumentation.StackExchangeRedis` 1.18.0-beta.3 and the two Microsoft packages
built and ran against 3.5.0 (binary compatibility is unchanged per the notes).

### Integration classes that touch Redis

`grep -rl Redis tests/SynthCrate.IntegrationTests` lists 11 classes, all green on 3.5.0. Only the first talks to a real
Redis (the suite and CI have none otherwise, as `AiDetectionJobTests` notes), which is why the live smoke below matters:

| Class | Tests | Redis |
|---|---|---|
| `RedisAiDetectionQuotaIntegrationTests` | 7 | real (`redis:7-alpine` via Testcontainers) |
| `PlayEndpointTests` | 12 | in-memory replay store with the Redis store's rules |
| `NotificationPreviewLinkTests` | 23 | in-memory replay store (production: `RedisNotificationPreviewReplayStore`, `SET NX`) |
| `AiDetectionJobTests` | 9 | in-memory quota double with the Redis store's rules |
| `ExchangeRateEndpointTests` | 4 | substituted `IConnectionMultiplexer` |
| `AiDetectionWiringTests` | 4 | substituted |
| `RemovedTemplateRoutesTests` | 1 | substituted |
| `PokCredentialResolutionIntegrationTests` | 2 | substituted `IDatabase` |
| `BillingRateLimitingTests` | 3 | substituted |
| `CspReportRateLimitingTests` | 1 | substituted |
| `RateLimiterAsyncOnlyTests` | 2 | substituted |

### Live smoke against the local Redis container

The run skill's `start.sh` on the branch; the API's client name in `CLIENT LIST` read `SE.Redis-v3.5.0.53051`.

| Check | Result |
|---|---|
| Rate limit: `public-read` (120 a minute, keyed by client address), 125 calls to `GET /api/v1/charts/top-100` on the API | 120 × 200, then 5 × 429 with `Retry-After: 50`; the counter key `rl:public-r…` was in the container |
| Play path: `Plays:IngestionEnabled` turned on for that process only, with a throwaway token key and pepper (environment of one shell, never written or printed) | `POST /plays/start` on "EF10 check track" gave a token; `complete` twice with the same event id, then once with a new event id and the same token: all 202 (by design), and `play_events` held exactly two rows, `BelowThreshold` then `TokenReplay`. The single-use token key `plays:token:…` was in Redis |
| `docker restart synthcrate_redis` with the API running (the restart took 0.97 s) | `GET /api/v1/charts/top-100` answered 200 0.31 s after `docker restart` returned (first poll); `/health/ready` Healthy; the rate-limit counter resumed (7 after the next calls); `PUBSUB CHANNELS` showed all four hubs' backplane channels, and the multiplexers were back |
| API log | The restart logged four `Error` lines from `RedisHubLifetimeManager`, "Connection to Redis failed." (`SocketClosed … /Subscription`), one per hub. The same restart on `main` (3.4.35) logged the same four lines and answered after 0.46 s. Startup warnings: the same four on both versions (EF value comparer, `ForwardedHeaders:TrustedProxyCidr`, dev sign-in, MediatR licence). **No new warnings** |
| UI | `driver.mjs smoke`: `/` and `/charts/top-100` 200, no console errors |

`stop.sh` at the end; the containers stayed up.

### Suite on the branch

| Suite | Result |
|---|---|
| Unit | 2067 |
| Integration | 497 |
| Vitest | 1707 |
| Playwright (`PLAYWRIGHT_PORT=5180`) | 246 |
| `test:csp` | 14 |
| `check:bundle` | 296.3 KB of 325 KB |
| Lint | 0 errors, 7 warnings |
| `dotnet format --verify-no-changes` | clean |

## Records (this commit)

- Decisions Log: **PD79** (Part A's line; Part B adds its line in its own PR) and **PD80**.
- Deviation: the three rows before them (PW4, PD75, PD77) had three cells under a four-column header, with no "By" cell.
  They now have one (`Claude Code (D43, found by PW1)`; `Phi (option a); Claude Code (D45)`; `Phi (option a of PW-Q1);
  Claude Code (D45)`). I wrote PD75 and PD77 in D45; no other row changed.
- **No Help change** (version bump, nothing users see).

## Known gaps

- Redis Sentinel, replicas and TLS to Redis aren't exercised locally; production uses a single managed endpoint, and none
  of the behaviour notes apply to that shape.
- The play check excluded rather than counted plays (1 s of listening); counting goes through the same replay store.

## Verify locally

```bash
git switch chore/deps-redis-2026-12-05
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
bash .claude/skills/run-synthcrate-app/start.sh
for i in $(seq 1 125); do curl -s -o /dev/null -w '%{http_code}\n' http://localhost:5078/api/v1/charts/top-100; done | sort | uniq -c
docker restart synthcrate_redis; curl -s -o /dev/null -w '%{http_code}\n' http://localhost:5078/api/v1/charts/top-100
docker exec synthcrate_redis redis-cli CLIENT LIST | grep -o 'SE.Redis-v[0-9.]*' | sort -u
bash .claude/skills/run-synthcrate-app/stop.sh
```
