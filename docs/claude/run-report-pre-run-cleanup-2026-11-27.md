# Run report: pre-run cleanup (2026-11-27)

**Prompt:** `docs/claude/overnight-prompt-pre-run-cleanup-2026-11-27.md` · **Branch:** `chore/pre-run-cleanup` (from `main`
at `5193207`, the squash merge of `chore/extraction`, PR #1) · **Run by:** Claude Code, autonomous, as stage 3 of
`docs/claude/overnight-runbook-2026-11-27.md`.

## Progress

- [x] P1 Dead impersonation remnants (frontend): done, `611cd31`
- [x] P2 Unique artist slug: done, `5b6f00e` (its integration tests in `b4fd580`)
- [x] P3 snake_case tables and a regenerated baseline: done, `b4fd580`
- [x] P4 Package advisories (NU1902/NU1903): done, `ccde43c` (two flagged package pins)
- [x] P5 Two compiler warnings: done, `4c3c485`
- [x] P6 Docs: done, final commit `docs(pre-run): run report and risk-areas prompt refresh`

## 0. Before anything

### 0.1 Git

- `git status --short` was empty: no checkpoint commit needed.
- `main:SynthCrate.slnx` exists (the squash merge has happened).
- `git diff --quiet main chore/extraction -- . ':(exclude)docs'` printed nothing: no FLAG. (The whole tree is identical.)
- `chore/pre-run-cleanup` did not exist; created from `main`.

### 0.2 Baseline (before any change)

| Check | Result |
|---|---|
| `dotnet build SynthCrate.slnx -c Release --no-incremental` | 0 errors, 32 warnings |
| Warnings by code (distinct warnings; they sum to the 32) | NU1902 ×16, NU1903 ×8, ASPDEPR005 ×2, CS0618 ×6 |
| Unit (`tests/SynthCrate.UnitTests`) | 1,577 passed, 0 failed |
| Integration (`tests/SynthCrate.IntegrationTests`, Docker) | 230 passed, 0 failed |
| Frontend `tsc -b` | clean |
| Frontend `lint` | 0 errors, 7 warnings (all "Compilation Skipped: Use of incompatible library", React Compiler on react-hook-form pages) |
| Frontend `vitest` | 1,391 passed in 128 files |

All match the extraction run's numbers. `pnpm` is not on PATH on this machine; every `pnpm` step ran as
`corepack pnpm` (pnpm 12.21.0, already cached; nothing installed).

## P1: Dead impersonation remnants (frontend): done (`611cd31`)

- Deleted `ImpersonationTokenResponse`, `ImpersonationSessionResponse`, `ImpersonationSessionPageResponse` from
  `frontend/src/features/platform/platform.types.ts` (`git grep`: no consumer anywhere, test or not).
- Removed the `"ImpersonationSession"` entry from `platformApi.ts` `tagTypes`: nothing provides or invalidates it.
- **Kept** `"AdminStudioSummary"`: `cancelSubscription` (dormant Billing oversight) still invalidates it, so the
  prompt's rule ("only if nothing provides or invalidates it") keeps it. Nothing provides it, so the invalidation is a
  no-op today; `AdminStudioSummaryResponse` has no consumer either. Both are studio-keyed dormant code (do-not-touch
  list) and are left for the monetization rekey.
- Test fixtures: removed `impersonation: null` (27 files), `studioSuspended`, `impersonationScopeError`,
  `impersonationSessionExpired` (11 files each, including the three layout tests' override types and their two
  `renderLayout` calls each, which only ever passed `null`/`false`), and `tenantId` (2 fixtures in `router.test.tsx`).
  32 test files touched; no assertion or test changed. Kept the `authSlice.test.ts` assertion
  `expect(s).not.toHaveProperty("tenantId")` (an assertion, not a fixture) and the `store.ts` comment. Dropped an empty
  trailing "Support Impersonation" section header in `authSlice.test.ts`.
- The fixtures' `as any` casts stay: they also cover `refreshToken`, which the fixtures omit; removing them changes
  fixture typing beyond this phase.
- **`pendingReferralCode` consumers (open decision 3; not removed):**
  - `frontend/src/features/auth/authSlice.ts`: the `AuthState` field (l.14), `EMPTY` (l.19), `loadInitialState` (l.55),
    the `setPendingReferralCode` reducer (l.78-79) and its export (l.92).
  - No production code reads the field or dispatches `setPendingReferralCode`: the only dispatcher is its own test,
    `authSlice.test.ts` l.186-195 ("setPendingReferralCode stores and clears the code").
  - 32 test files mention `pendingReferralCode` (`git grep -l`, same count before and after this phase; the prompt
    said 33), almost all as `pendingReferralCode: null` in a preloaded auth state.
- Tests: `tsc -b` clean, lint 0 errors / 7 warnings (unchanged), vitest **1,391 passed in 128 files** (unchanged: no
  test added or removed).
- Help sync: no Help change (types and test fixtures only, zero user surface).

## P2: Unique artist slug: done (`5b6f00e`; integration tests in `b4fd580`)

- `ArtistConfiguration`: `ix_artists_slug` is now `.IsUnique()` and not filtered, so soft-deleted rows keep their slug.
  The name comes from the new constant `ArtistSlugHelper.SlugIndexName`. `Artist.Slug` is nullable and MySQL treats
  NULLs as distinct, so profiles without a slug (most seeded test rows) don't collide.
- **Live source differed from the Decisions Log.** The 2026-11-27 row says "`ArtistSlugHelper` already counts
  soft-deleted profiles as occupying a slug". It didn't: both checks (`ArtistSlugHelper.GenerateUniqueSlugAsync` and
  `UpdateArtistHandler`) filtered `a.DeletedAt == null`, so they treated a soft-deleted profile's slug as free. With
  the new unique index, every such reuse would then have hit a database error. I removed the `DeletedAt == null`
  condition from both checks. The `IgnoreQueryFilters()` call sites stay exactly where they were; they now do real
  work instead of being a no-op that restated the filter. The architecture.md row and the approved-usages table are
  corrected in P6.
- Normalisation: `SlugHelper.GenerateSlug` lowercases and keeps only `[a-z0-9-]`, and both writers run it, so the
  stored slug is always lowercase and MySQL's case-insensitive collation compares like with like. No change needed.
- Duplicate-key mapping: new `Application/Persistence/DuplicateKeyViolation.IsOn(DbUpdateException, indexName)`
  recognises MySQL's duplicate key (SQLSTATE 23000, "Duplicate entry … for key '…<index>'") through
  `System.Data.Common.DbException`, so Application stays free of the MySQL driver. An integration test checks it
  against the real driver exception.
  - `UpdateArtistHandler`: a duplicate on `ix_artists_slug` becomes the same `BusinessRuleViolationException`
    ("The slug '…' is already in use.", 422) as the pre-check, never the middleware's generic 409 or a 500. A
    duplicate on any other index is rethrown unchanged.
  - `RegisterCreatorHandler` (`POST /api/v1/auth/register/creator`) throws the same error. It is thrown inside the
    existing try, so the "delete the new account" compensation still runs.
  - **Reading I took:** sign-up has no user-chosen slug (the loop picks a free one), so "the same error the code check
    already returns" means the update path's slug error. A friendlier alternative for sign-up would be to retry with
    the next numbered slug. Not built: the error only appears when two people with the same name sign up at once.
- Tests (unit): `DuplicateKeyViolationTests` (6). `UpdateArtistHandlerTests` (5): taken slug, soft-deleted slug
  reserved, keeping its own slug, the unique-index race mapping, and a duplicate on another index not being reported
  as a slug conflict. `RegisterCreatorHandlerTests` (2): soft-deleted slug reserved, and the race mapping with account
  deletion. That makes 13 new unit tests.
- Tests (integration, real MySQL, `ArtistSlugUniquenessTests`, committed with P3 because they need the regenerated
  baseline's unique index):
  - two concurrent `PUT /api/v1/artists/{id}` of one slug give exactly one 200 and one 422 with the slug message, and
    only one row holds the slug;
  - a soft-deleted artist's slug can't be taken (422, the taker's slug unchanged);
  - the unique index covers soft-deleted rows, and the real driver exception is recognised;
  - a creator sign-up that loses the race (a save interceptor plays the concurrent sign-up) gets the slug error and
    leaves **no user row** for its email (real Identity store) and no profile, while the winner keeps the slug.
- Between the P2 and P3 commits, `MigrationDiscoveryTests.TheModel_HasNoChangesTheMigrationsDoNotCapture` was red:
  the model had the unique index and the migrations did not yet. That is what the prompt intends ("applied in the
  regenerated baseline (P3), not as a separate migration"). It is green from `b4fd580` on.
- Help sync: no Help change (the error for a taken address is unchanged).

## P3: snake_case tables and a regenerated baseline: done (`b4fd580`)

- `SynthCrate.Infrastructure/Persistence/TableNaming.cs` (internal) has three parts:
  - `ToSnakeCase`;
  - `MapFrameworkTables`, the explicit Identity and data-protection map from the prompt;
  - `ApplySnakeCase`, a loop over `builder.Model.GetEntityTypes()` that skips owned types, view-mapped entities and
    derived types.

  Both run at the end of `OnModelCreating`, the map first. No new package.
- Explicit table literals made snake_case where they also name something else, so the code says what the database has:
  - `PortfolioImageConfiguration.TableName`: `PortfolioImages` → `portfolio_images`. It also feeds the explicit PK
    name, now `pk_portfolio_images`.
  - The two `ToTable` calls in `AppDbContext`: `saved_portfolio_images`, `conduct_reports`.

  Every other constraint, index and FK name is EF's default from the new table names; none was renamed by hand.
- Baseline regenerated with `dotnet ef` 10.0.5 (global tool):
  1. Saved the old HangfireSchema file with `git show`, then deleted both migrations, their Designers and the snapshot.
  2. `dotnet ef migrations add InitialBaseline` → **`20261127170553_InitialBaseline`** (34 tables, all snake_case,
     unique `ix_artists_slug`).
  3. `dotnet ef migrations add HangfireSchema` → **`20261127170616_HangfireSchema`**. Its file was replaced with the
     saved one plus two doc-comment lines saying so. **The `Up`/`Down` bodies are byte-identical** to the old file
     (checked with `diff`, line endings aside).
  4. Removed the BOM EF wrote on the new `InitialBaseline.cs`: the old one had none (`dotnet format` CHARSET rule).
- New table names: `users`, `roles`, `user_roles`, `user_claims`, `user_logins`, `user_tokens`, `role_claims`,
  `data_protection_keys`, `audit_log_entries`, `conduct_reports`, `feedback_messages`, `feedback_reports`,
  `portfolio_images`, `reviews`, `saved_portfolio_images`, `studio_credential_refs`, `user_onboarding_states`. The
  tables that were already snake_case are unchanged. Excluded as decided: `hangfire_*`, `__EFMigrationsHistory`.
  Columns unchanged.
- `MigrationDiscoveryTests.EveryMigrationInTheAssembly_IsOneEfCoreSees` pinned the old migration id
  `20261126003949_InitialBaseline`. That migration no longer exists, so the pin now names
  `20261127170553_InitialBaseline`: same assertion, new subject.
- Tests:
  - Unit `TableNamingTests` (11): conversions including digits, already snake_case, single word, idempotence.
  - Integration `TableNamingIntegrationTests` (10): every model table is snake_case; the eight framework names; and
    `information_schema.tables` for the migrated test database matches `^[a-z][a-z0-9_]*$` except `hangfire_*` and
    `__EFMigrationsHistory`.
  - The model checks had to move to the integration project: the unit project uses the EF Core 10 InMemory provider,
    and Pomelo's EF Core 9 `UseMySql` throws `MissingMethodException` there.
- **Environment finding:** the integration suite does not use the docker-compose MySQL (`mysql:8.4`, not running
  during this run). It uses a **local Windows MySQL 8.0.34 service (`MySQL80`) on 127.0.0.1:3306** with
  `lower_case_table_names=1`, which stores every table name lowercased. So the database check compares the exclusions
  case-insensitively and also asserts that the expected new names exist (a lowercased old baseline would otherwise
  pass the pattern).
- P3.6 grep for old table names found nothing in `k8s/`, `load-tests/`, `frontend/`, `.github/`, `docker/` or
  scripts. In docs it found `docs/claude/database.md` (updated in P6) and two runbooks. The runbooks are **left
  unedited and reported here**, because the prompt's final self-check requires no diff under `docs/infra/`:
  - `docs/infra/backup-dr-runbook.md:107`: `SELECT COUNT(*) FROM PortfolioImages;` should become `portfolio_images`.
  - `docs/infra/pok-go-live-runbook.md:59`: `FROM StudioCredentialRefs` should become `studio_credential_refs`.
- **Note for Phi:** any local MySQL database or Docker volume created from the old baseline must be dropped and
  recreated before running the app (the runbook's stage 4 does this for the local database).
- Help sync: no Help change (zero user surface).

## P4: Package advisories (NU1902/NU1903): done (`ccde43c`)

**Flagged package changes.** Neither parent has a release with the fix: Pomelo.EntityFrameworkCore.MySql 9.0.0 and
Hangfire.MySqlStorage 2.0.3 are the latest on nuget.org. So the prompt's step (b) applies: a direct
`PackageReference` override in `SynthCrate.Infrastructure.csproj`, in its own commented `ItemGroup`, at the first
patched version.

| Package | From | To | Advisory | Parent chain | Reason |
|---|---|---|---|---|---|
| `MySqlConnector` | 2.4.0 | **2.6.1** | GHSA-473q-m89c-ghf8 (moderate): account password disclosed to a man-in-the-middle in zero-configuration TLS mode | `Pomelo.EntityFrameworkCore.MySql` 9.0.0 (and `Hangfire.MySqlStorage` 2.0.3 needs ≥ 1.0.0) | First patched version; no Pomelo release pulls it |
| `System.Data.SqlClient` | 4.4.0 | **4.8.6** | GHSA-8g2p-5pqh-5jmc / CVE-2022-41064 (moderate, patched 4.8.5); GHSA-98g6-xh36-x2p7 / CVE-2024-0056 (high, patched 4.8.6) | `Hangfire.MySqlStorage` 2.0.3 → `Dapper` 1.50.5 | First version patched for both; no Hangfire.MySqlStorage release changes Dapper |

- No `NoWarn`. No conflict with Pomelo 9.0.0 (it requires MySqlConnector ≥ 2.4.0). `dotnet list package
  --vulnerable --include-transitive`: no vulnerable package in any project.
- Full rebuild (`--no-incremental`): NU1902 and NU1903 gone (32 → 8 warnings: ASPDEPR005 ×2, CS0618 ×6). Unit 1,601
  and integration 244 green. The integration suite runs every MySQL test through MySqlConnector 2.6.1, which is the real
  check for the connector bump.
- Pins to remove later: both pins should go once their parent ships the fix (comment in the csproj says so).
- Help sync: no Help change (zero user surface).

## P5: Two compiler warnings: done (`4c3c485`)

- `ASPDEPR005` (2 warnings, one line) in `SynthCrate.API/Extensions/ForwardedHeadersOptionsBuilder.cs`:
  `options.KnownNetworks.Add(new IPNetwork(parsed.BaseAddress, parsed.PrefixLength))` became
  `options.KnownIPNetworks.Add(parsed)`, the replacement the compiler names; `parsed` was already a
  `System.Net.IPNetwork`. It is a one-line equivalent. The trusted-proxy behaviour is unchanged, and
  `ForwardedHeadersTests` (9, integration) are green.
- `CS0618` (6 warnings) in `tests/SynthCrate.UnitTests/RateLimiting/RedisFixedWindowRateLimiterTests.cs`: the
  StackExchange.Redis 3.4.35 exception constructors without `CommandFlags` became the overloads that take it
  (`CommandFlags.None`). The connection exceptions also pass `CommandStatus.Unknown` and their inner exception (or
  `null`), as the new overload's parameter list requires. Same exceptions thrown; the 20 rate-limiter tests are green.
- Full rebuild: **0 warnings, 0 errors.**
- Help sync: no Help change (zero user surface).

## P6: Docs: done (final commit)

1. `docs/claude/overnight-prompt-risk-areas-2026-11-24.md`, changed only as P6.1 lists, plus a dated revision note:
   - (a) the stale "What I read… the SynthCrate application repo does not exist yet" paragraph became one line: the
     repo exists, extraction `686d527` merged as PR #1, pre-run cleanup done on `chore/pre-run-cleanup`;
   - (b) the soft-delete line under "Before you launch" is marked **recorded 2026-11-27**, with the method
     (non-tenant `DeletedAt` filter);
   - (c) P1 Tests gains the integration test "a suspended creator cannot create or edit tracks or releases or upload"
     (needs `CreatorProfile.SuspendedAt`), and P1's definition of done names it;
   - (d) G1 and G2 carry a dated "passes" status line, and the header's G2 sentence notes the tenancy entry. G1's
     status spells out what its list already says: migrations are excluded. A dry run today found every `StudioId`
     hit on the list except the four migration files, whose names changed with the regenerated baseline.
2. `docs/claude/database.md`:
   - `data_protection_keys`;
   - the configuration example and the slug paragraph (`ix_artists_slug` unique, soft-deleted slugs reserved, the
     duplicate-key mapping);
   - the naming section, which replaces "inherited inconsistency" with the snake_case rule, the Identity map, the
     exclusions, columns out of scope and the Windows `lower_case_table_names` note;
   - the migrations section (new ids; an older database must be recreated).

   `docs/claude/architecture.md`:
   - the two approved-usages rows for the slug checks now say soft-deleted profiles count;
   - the 2026-11-27 slug, table-name and advisory rows are marked built/applied/done. The slug row carries a
     correction: it had claimed the helper already counted soft-deleted profiles;
   - five new Decisions Log rows (P1–P5), "By" = Claude (pre-run cleanup).

   Also fixed the stale migration name in `backend.md` (tree comment) and `conventions.md` (file-name example).
3. This run report.

Not edited, with the reason: the two `docs/infra` runbook SQL lines (P3 above; the self-check forbids `docs/infra`
drift), and the historical run reports and prompts that name the old migration ids (they record what was true then).

## Open decisions: outcomes

1. *Scope of snake_case*: applied as written. App, Identity and data-protection tables converted; `hangfire_*` and
   `__EFMigrationsHistory` excluded; columns untouched. One dormant table changed name with the rest
   (`StudioCredentialRefs` → `studio_credential_refs`); its code is untouched.
2. *Advisory fix when a package pins the vulnerable version*: neither parent has a fixed release, so both got the
   smallest direct `PackageReference` override (first patched version). No conflict with Pomelo 9.0.0, build clean,
   all suites green, nothing reverted. **Flagged:** `MySqlConnector` 2.4.0 → 2.6.1, `System.Data.SqlClient` 4.4.0 →
   4.8.6 (table in P4).
3. *`pendingReferralCode`*: reported, not removed. Consumers are listed under P1. Its only production presence is the
   `authSlice` field, initial state and reducer; nothing reads it or dispatches its setter outside its own test. Phi's
   call with the Referrals module.

## Final numbers (at the last commit)

| Check | Baseline | Final |
|---|---|---|
| `dotnet build SynthCrate.slnx -c Release --no-incremental` | 0 errors, 32 warnings | **0 errors, 0 warnings** |
| NU1902 / NU1903 / ASPDEPR005 / CS0618 | 16 / 8 / 2 / 6 | 0 / 0 / 0 / 0 |
| Unit | 1,577 | **1,601** (+24: 13 P2, 11 P3) |
| Integration | 230 | **244** (+14: 4 P2, 10 P3) |
| Frontend `tsc -b` | clean | clean |
| Frontend lint | 0 errors, 7 warnings | 0 errors, 7 warnings (unchanged) |
| Frontend vitest | 1,391 in 128 files | 1,391 in 128 files (fixtures only; no test added or removed) |
| `dotnet format --verify-no-changes` | n/a | clean |

No test was deleted or weakened. Two test edits that are not new tests:
- `MigrationDiscoveryTests` pins the new baseline id, because the old migration is gone.
- The rate-limiter tests use the non-obsolete Redis exception constructors (P5).

## Final self-check (prompt section 6)

| Item | Result |
|---|---|
| Clean Release build; warning counts by code compared to baseline; NU1902/NU1903/ASPDEPR005/CS0618 gone or named | **true**: 32 → 0, all four codes gone |
| Unit and integration suites green | **true**: 1,601 / 244 |
| `pnpm exec tsc -b && pnpm lint && pnpm test` green | **true** (run as `corepack pnpm`): 1,391 in 128 files |
| No do-not-touch drift (`git diff main --stat`: nothing under `docs/infra/`, `k8s/`, `.github/`, dormant modules, Help) | **true**: nothing under `docs/infra/`, `k8s/`, `.github/`, Help, or dormant-module production code. The only files under dormant-module folders are seven frontend **test files** (Billing, PromoCodes, Referral and Subscription pages), where P1 explicitly required removing the stale fixture keys. Their diff is those keys only (checked), with no assertion and no production line changed |
| No PII in logs or the run report | **true**: no log statement added; the new catch paths log nothing new. This report names no person except the requester, by first name as in every doc |
| `git grep -n "SubscriptionRequiredException"` still shows the class, the mapping and the test | **true**: `Domain/Exceptions/SubscriptionRequiredException.cs`, `ExceptionMiddleware.cs:59`, `ExceptionMiddlewareTests.cs:80` |
| No new package except the flagged P4 changes | **true**: the only manifest changed is `SynthCrate.Infrastructure.csproj` (the two P4 pins); `package.json` and `pnpm-lock.yaml` unchanged |
| Help: no change, stated per phase | **true**: P1–P6 each state "no Help change"; no user-visible change in this run |

## Skipped or deferred

- Nothing in P1–P6 was skipped. `dotnet-ef` was available, so P3 ran in full.
- Deferred by rule: the two `docs/infra` runbook table names (above).
- Left for later, by the prompt's do-not-touch list: the 23 no-op `IgnoreQueryFilters()` calls; the studio-keyed
  `AdminStudioSummary` tag and type.

## Verify locally

```bash
git checkout chore/pre-run-cleanup
dotnet build SynthCrate.slnx -c Release --no-incremental      # 0 warnings
dotnet test tests/SynthCrate.UnitTests -c Release --no-build   # 1,601
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # 244, needs MySQL on 127.0.0.1:3306 (credentials as in DatabaseFixture)
dotnet format SynthCrate.slnx --verify-no-changes
dotnet list SynthCrate.slnx package --vulnerable --include-transitive   # nothing vulnerable
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test      # 1,391 in 128 files
```

Branch is local only: not pushed, no PR (prompt section 7).
