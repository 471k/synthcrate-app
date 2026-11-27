# Overnight master prompt: pre-run cleanup before the risk-areas run (2026-11-27)

**Requester:** Phi · **Origin:** decisions form 2026-11-27 (Decisions Log, entries dated 2026-11-27) · **Mode:** fully autonomous, no user present. Take the most reasonable reading, record it in the run report, never stop to ask, except where a rule below says STOP.
**Assumed tenancy model:** global catalog + ownership guards (Decisions Log, 2026-11-24). **Assumed soft-delete method:** non-tenant `DeletedAt` global filter (2026-11-27). Do not change either.
**Verified against live source** (`chore/extraction`, HEAD `686d527`, 2026-11-27) with `git grep` and `ls`; counts below are from that checkout.

**Purpose.** Six small, mechanical changes that are cheapest now (no data, nothing deployed) and that the risk-areas run should not have to carry: (P1) dead impersonation remnants in the frontend, (P2) unique artist slug, (P3) snake_case table names with a regenerated baseline, (P4) package advisories, (P5) two compiler warnings, (P6) doc updates. No feature work.

## 0. Before anything

### 0.1 Git: checkpoint, then branch or resume
Run exactly this, inside `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`:

```bash
git status --short
# if non-empty: commit a checkpoint (never stash):
git add -A && git commit -m "chore: checkpoint before pre-run cleanup"
# main must already contain the extraction (it was squash-merged, so compare content, not ancestry):
git cat-file -e main:SynthCrate.slnx || { echo "ABORT: main has no extraction"; exit 1; }
git diff --quiet main chore/extraction -- . ':(exclude)docs' || echo "FLAG: main differs from chore/extraction outside docs"
git checkout main
git branch --list chore/pre-run-cleanup | grep -q . && git checkout chore/pre-run-cleanup || git checkout -b chore/pre-run-cleanup
```
- If the first check fails (the squash merge has not happened), **write the reason to `docs/claude/run-report-pre-run-cleanup-2026-11-27.md` on the current branch and STOP.** Do not branch from `chore/extraction`.
- If the diff check prints FLAG, list the differing files in the run report and continue only if they are all docs or config the squash could have touched; otherwise STOP.
- If the branch already exists, resume: read the run report's progress section and continue from the first unchecked phase. Never recreate it.

### 0.2 Baseline (record in the run report before changing anything)
`dotnet build SynthCrate.slnx -c Release` (count warnings by code), unit and integration tests (Docker must be running), `cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test`. Expected from the extraction run: 1,577 unit, 230 integration, 1,391 frontend (128 files). If a baseline number is lower or any suite is red, record it and continue; **never edit a test to make a count match.**

## 1. Decisions already made / open decisions

| Decision | Source |
|---|---|
| Impersonation stays removed; spec only (`backlog-impersonation-2026-11-27.md`) | Phi 2026-11-27 |
| `SubscriptionRequiredException` and its 402 mapping **stay** | Phi 2026-11-27 |
| Referral redemption stays gone; `Referrals` stays dormant | Phi 2026-11-27 |
| Soft delete = non-tenant `DeletedAt` filter | Phi 2026-11-27 |
| `artists.slug` unique, soft-deleted slugs stay reserved | Phi 2026-11-27 |
| Table names snake_case, baseline regenerated | Phi 2026-11-27 |
| Advisories fixed in this run with explicit, flagged bumps | Phi 2026-11-27 |

**Open, decide as written and flag in the run report (never guess further):**
1. *Scope of "snake_case everywhere".* Applies to app tables, ASP.NET Identity tables and `DataProtectionKeys` (explicit map in P3). **Excluded:** the `hangfire_*` tables (the `HangfireSchema` migration is the library's own script, kept byte-identical) and `__EFMigrationsHistory`. **Column names are out of scope** (not decided).
2. *Advisory fix when a package pins the vulnerable version.* If the fix needs a direct `PackageReference` override or conflicts with Pomelo 9.0.0, apply the smallest override that restores a clean build and flag it; if it breaks the build or tests, revert it and record why (P4).
3. `pendingReferralCode` in `frontend/src/features/auth/authSlice.ts` is a live referral remnant (33 test files set it). **Report its consumers; do not remove it.** It is Phi's call with the Referrals module.

## 2. Do not touch (with reasons)

- Dormant modules (Billing, Payments, PromoCodes, Referrals), `IDormantStudioContext`, any `StudioId`: monetization rekeys them later.
- `SubscriptionRequiredException`, its mapping in `ExceptionMiddleware` and its test: kept by decision.
- `OwnershipGuard` and every `IgnoreQueryFilters()` call: unrelated; the 23 no-op calls are a separate cleanup.
- The SQL body of `HangfireSchema`: must stay byte-identical to the library script.
- Help content, manual, tours: no user-visible change in this run (stated per phase).
- `docs/infra/cd.yml.inherited`, `k8s/`, CI workflows: E3.
- Package list, except the bumps P4 flags. **No new package** (this includes `EFCore.NamingConventions`: P3 uses a plain loop).
- Anything that turns a feature switch on, or writes outside the repo.

## 3. Constraints (restated every time)

No new npm/NuGet packages without flagging them. No `useEffect` for data fetching (approved exceptions are listed in `docs/claude/frontend.md`). TypeScript strict, no `any`. Explicit C# types. MediatR + FluentValidation, no logic in endpoints. Every endpoint `.RequireAuthorization()` with the right policy. Ownership enforcement via `OwnershipGuard` (global catalog; no tenancy). Never log PII; Serilog structured logs only. Tests ship with every change. Never weaken or delete a test to get green: a deleted test needs its subject to be gone, recorded in the run report.

## 4. Phases

Commit once per phase on the branch, message `chore(pre-run): P<n> <what>`. After each phase run the full build and the suites it touches; fix before moving on.

### P1: Dead impersonation remnants (frontend only)
**Current state (verified):** no backend impersonation code. Frontend leftovers:
- `frontend/src/features/platform/platform.types.ts` lines ~309-330: `ImpersonationTokenResponse`, `ImpersonationSessionResponse`, `ImpersonationSessionPageResponse`.
- Test fixtures building `impersonation: null`, `impersonationScopeError`, `impersonationSessionExpired`, `studioSuspended` (11 test files each; `uiSlice` has no such fields, the fixtures hide it behind `as any`), and `tenantId` in 3 test files.
- `AdminStudioSum…` tag types: 2 non-test files, 2 test files (check `platformApi.ts` `tagTypes` and its one other consumer).

**Target:** delete the three types if `git grep` finds no non-test consumer; remove the stale keys from fixtures (do not touch fixture intent); remove an `AdminStudio*` tag only if nothing provides or invalidates it. **Do not** remove `pendingReferralCode` (open decision 3): list every consumer in the run report.
**Tests:** `pnpm exec tsc -b`, `pnpm lint`, `pnpm test` green; the frontend count may change only because fixtures changed, not because tests were removed (state the count).
**Help sync:** no Help change (zero user surface: types and test fixtures only).
**Benchmark note:** none; housekeeping.

### P2: Unique artist slug
**Current code** (`SynthCrate.Infrastructure/Persistence/Configurations/ArtistConfiguration.cs`, lines 34-35):
```csharp
builder.HasIndex(a => a.Slug)
       .HasDatabaseName("ix_artists_slug");
```
`StudioConfiguration` already has `.IsUnique()` on its slug index.
**Target:** `.IsUnique()` on `ix_artists_slug`. Soft-deleted rows keep their slug (the unique index covers them; do not filter it). Verify `ArtistSlugHelper` and `UpdateArtistCommand` normalise to the same casing the database compares (MySQL collation is case-insensitive by default); if they do not, fix normalisation and say so. Both writers (`UpdateArtistCommand` and `POST /api/v1/auth/register/creator`) must turn a duplicate-key failure (MySQL error 1062 via `DbUpdateException`) into the **same** error the code check already returns, never a 500; in the creator-signup path the existing "delete the user again if the profile can't be saved" compensation must still run.
**Migrations:** applied in the regenerated baseline (P3), not as a separate migration.
**Tests:** unit: the duplicate-key mapping; integration (real MySQL): two concurrent saves of one slug yield exactly one success and one clean conflict; a soft-deleted artist's slug cannot be taken by another; creator signup with a taken slug leaves no orphan user.
**Help sync:** no Help change (the error a user sees for a taken address is unchanged).
**Benchmark note:** public handles are unique and permanent on Bandcamp, SoundCloud and Beatport artist pages; reserved slugs also protect SEO redirects.

### P3: snake_case tables and a regenerated baseline
**Current state (verified):** `InitialBaseline` has 34 tables, mixed: snake_case (`artists`, `exchange_rates`, `help_search_logs`, `notification_logs`, `plans`, `plan_prices`, `promo_codes`, `referral_*`, `social_account_links`, `studios`, `subscription*`, `traffic_*`) and PascalCase (`AspNetUsers` and the other Identity tables, `DataProtectionKeys`, `AuditLogEntries`, `ConductReports`, `FeedbackMessages`, `FeedbackReports`, `PortfolioImages`, `Reviews`, `SavedPortfolioImages`, `StudioCredentialRefs`, `UserOnboardingStates`). Hangfire tables are `hangfire_*`. No raw SQL names tables in non-migration `.cs` files (`git grep` for `FromSqlRaw|ExecuteSql*|information_schema` returned nothing). `AppDbContext.cs`:
```csharp
protected override void OnModelCreating(ModelBuilder builder)
{
    base.OnModelCreating(builder);
    builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
```
**Target:**
1. A small internal helper (`SynthCrate.Infrastructure/Persistence/TableNaming.cs`): `ToSnakeCase(string)` inserts `_` at each lower-or-digit to upper boundary and lowercases, idempotent on names already snake_case. No new package.
2. At the end of `OnModelCreating`, loop `builder.Model.GetEntityTypes()`, skip owned types and entities mapped to views, and `SetTableName(TableNaming.ToSnakeCase(entity.GetTableName()!))`. Explicit `ToTable("…")` calls stay valid.
3. Identity and data-protection tables get an explicit map, not the naive conversion: `AspNetUsers→users`, `AspNetRoles→roles`, `AspNetUserRoles→user_roles`, `AspNetUserClaims→user_claims`, `AspNetUserLogins→user_logins`, `AspNetUserTokens→user_tokens`, `AspNetRoleClaims→role_claims`, `DataProtectionKeys→data_protection_keys`. Apply it before the loop.
4. Regenerate the baseline (no database exists anywhere): preserve the `Up`/`Down` bodies of `20261126004023_HangfireSchema.cs` first (`git show`); delete both migrations and their Designers and the snapshot; `dotnet ef migrations add InitialBaseline`; then `dotnet ef migrations add HangfireSchema` and replace its `Up`/`Down` with the preserved bodies verbatim. Use the repo's existing EF tooling (`tools/`, `dotnet tool list`); if `dotnet-ef` is not available, STOP this phase, record it, and continue with P4-P6. Constraint, index and FK names follow EF defaults from the new table names: do not rename them by hand.
5. Include the unique `ix_artists_slug` from P2 in the regenerated baseline.
6. Grep `docs/`, `k8s/`, `load-tests/`, `frontend/` and CI files for old table names (SQL snippets, runbooks, alert queries) and update docs and runbook text; report anything outside docs without editing it.
**Do not build blind:** column naming convention (not decided).
**Tests:** `MigrationDiscoveryTests` green (the model matches the migrations); a unit test for `ToSnakeCase` (PascalCase, digits, already snake, single word); an integration test that reads `information_schema.tables` for the test database and asserts every table matches `^[a-z][a-z0-9_]*$` except names starting `hangfire_` and `__EFMigrationsHistory`; all existing suites green.
**Help sync:** no Help change (zero user surface).
**Note for Phi, put in the run report:** any local MySQL database or Docker volume created from the old baseline must be dropped and recreated before running the app.
**Benchmark note:** none; internal convention.

### P4: Package advisories (NU1902/NU1903)
**Current state:** `MySqlConnector 2.4.0` (a transitive dependency of `Pomelo.EntityFrameworkCore.MySql 9.0.0`, the only direct database package in `SynthCrate.Infrastructure.csproj`) and `System.Data.SqlClient 4.4.0` (transitive; find the parent) raise NU1902/NU1903.
**Target:** find the parent of each with `dotnet list package --include-transitive` and the advisory's patched version with `dotnet list package --vulnerable --include-transitive`. Apply the smallest fix that clears the warning, in this order: (a) a parent package bump, (b) a direct `PackageReference` to the patched version. **Every bump or added reference is a flagged package change: list package, from-version, to-version, advisory id and reason in the run report.** Never use `NoWarn` to hide an advisory. If the fix breaks the build or any test, revert it and record the advisory as still open with the reason.
**Tests:** full build shows zero NU1902/NU1903 (or the reverted ones named); all suites green; integration suite exercises MySQL end to end, which is the real check for a connector bump.
**Help sync:** no Help change (zero user surface). **Benchmark note:** none.

### P5: Two compiler warnings
- `ASPDEPR005` in `SynthCrate.API/Extensions/ForwardedHeadersOptionsBuilder.cs`: replace the deprecated API with the replacement the compiler message names.
- `CS0618` in `tests/SynthCrate.UnitTests/RateLimiting/RedisFixedWindowRateLimiterTests.cs`: replace the obsolete API the same way.
If the replacement is not a one-line equivalent that keeps the behaviour (for forwarded headers: the trusted-proxy behaviour that `Program.cs` documents), leave it and report. **Tests:** the existing `ForwardedHeaders` and rate-limiter tests stay green. **Help sync:** none (zero user surface).

### P6: Docs
1. `docs/claude/overnight-prompt-risk-areas-2026-11-24.md`: (a) replace the stale first paragraph ("The SynthCrate application repo does not exist yet") with one line saying the repo exists, extraction `686d527`, pre-run cleanup done; (b) in the "Before you launch" list mark the soft-delete line as **recorded 2026-11-27** with the method; (c) **add to P1 Tests** (and to the phase's definition of done) an integration test "a suspended creator cannot create or edit tracks or releases or upload" (needs `CreatorProfile.SuspendedAt` from P1.2; the Decisions Log requires it); (d) update the gate list wording only where a gate now passes. Append a dated revision note; do not rewrite anything else.
2. `docs/claude/database.md`: the snake_case section, the `ix_artists_slug` line (now unique), and the table list if it names old tables. `docs/claude/architecture.md`: append Decisions Log rows for each phase done, "By" = Claude (pre-run cleanup).
3. Run report: `docs/claude/run-report-pre-run-cleanup-2026-11-27.md` with the baseline and final numbers, per-phase result, flagged package bumps, the P1 consumer list for `pendingReferralCode`, open-decision outcomes and anything skipped.

## 5. Tests per layer (summary)
Unit: `ToSnakeCase`, duplicate-key mapping. Integration: concurrent slug write, soft-deleted slug reserved, signup compensation, table-name pattern, migration discovery. Frontend: tsc, lint, vitest; no new screens, so no new loading/error/empty states.

## 6. Final self-check (all must be true, else record the failure)
Clean `dotnet build SynthCrate.slnx -c Release` with warning counts by code compared to baseline (target: NU1902/NU1903/ASPDEPR005/CS0618 gone or named); unit and integration suites green; `pnpm exec tsc -b && pnpm lint && pnpm test` green; no do-not-touch drift (`git diff main --stat` lists nothing under `docs/infra/`, `k8s/`, `.github/`, dormant modules, Help); no PII in logs or the run report; `git grep -n "SubscriptionRequiredException"` still shows the class, mapping and test; **no new package except the flagged P4 changes**; Help: no change, stated per phase.

## 7. Final deliverable
Files written or updated: the P1 frontend files, `ArtistConfiguration.cs`, the slug writers, `TableNaming.cs`, `AppDbContext.cs`, the regenerated migrations and snapshot, package files (flagged), the two warning files, the tests above, and the docs in P6. Commit per phase; final commit `docs(pre-run): run report and risk-areas prompt refresh`. Do not merge, push or open a PR.
