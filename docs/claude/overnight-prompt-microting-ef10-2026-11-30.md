# Overnight master prompt: EF Core 10 with the Microting MySQL provider (PD7, D10, 2026-11-30)

**Requester:** Phi · **Origin:** decision PD7 (form, 2026-11-30 00:43: "stay on EF Core 9 now; move to the Microting
provider as a planned change before launch"); Phi asked for the prompt on 2026-11-30 11:51. Evidence: the Dependabot
triage `docs/claude/dependabot-triage-2026-11-29.md` §3.1. Facts read by Desktop from `main` `7f23bdf` and the web on
2026-11-30 around 11:55. · **Mode:** fully autonomous, no user present. Never stop to ask. STOP rules are hard.
**Assumed (decided, don't reopen):** global catalog + ownership guards (2026-11-24); non-tenant `DeletedAt` filter
(2026-11-27). This run must not change either; the filter test proves it.
**GitHub (README rule 10):** branch + PR, merged only on green required checks, and only if Phi's form answer (sheet
`2026-11-30e`) says to run it now. No direct push to `main`, no force-push, no `--admin`; never a closing keyword followed
by `#<number>` in a commit message or PR body. Don't touch PRs 12 and 13 by hand: Dependabot closes them when `main`
moves past their versions.

**Why.** EF Core 9, which the repo runs, has been out of support since 10 November 2026 (the triage cites Microsoft's
EF Core releases table); EF Core 10 is supported until November 2028. Pomelo 9.0.0 accepts only EF Core 9; with EF
Core 10 it fails 283 of 337 integration tests (`MissingMethodException`). The Microting fork has EF Core 10 builds.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git rev-parse --short main; git rev-parse --short origin/main     # 7f23bdf 7f23bdf, or a later head from the PR 27 or private-bucket runs: record it and continue
git status --short                                                # empty
dotnet --version                                                  # a 10.0.x SDK
```

### 0.2 Git and baseline
`git checkout main && git pull --ff-only && git checkout -b chore/ef-core-10-microting` (resume if it exists).
Baseline: build (warnings by code), unit, integration (Docker), `dotnet format --verify-no-changes`. Red → STOP the run.
Record `dotnet list package --include-transitive` for the EF, Identity, DataProtection, MySqlConnector and Microting
packages before and after.

### 0.3 Run report
`docs/claude/run-report-microting-ef10-2026-11-30.md`: checklist P1–P5 + Close.

---

## 1. Facts

**Repo (`7f23bdf`):**
- `SynthCrate.Infrastructure.csproj`: `Pomelo.EntityFrameworkCore.MySql` 9.0.0; `Microsoft.AspNetCore.Identity.EntityFrameworkCore`
  `9.*`; `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 9.0.23; a security-pin group with
  `MySqlConnector` 2.6.2 (its comment: Pomelo 9.0.0 pulled MySqlConnector 2.4.0, GHSA-473q-m89c-ghf8).
- `SynthCrate.Application.csproj`: `Microsoft.EntityFrameworkCore` `9.*`. `SynthCrate.API.csproj`:
  `Microsoft.EntityFrameworkCore.Design` `9.*`.
- **Only two `.cs` files mention "Pomelo", both in comments**: `Persistence/DatabaseServerVersion.cs:8` and
  `tests/SynthCrate.UnitTests/Infrastructure/TableNamingTests.cs:8`. No `using Pomelo…` statement exists.
  `DatabaseServerVersion.MySql = new MySqlServerVersion(new Version(8, 4, 0))` is the one version literal;
  `UseMySql(connectionString, DatabaseServerVersion.MySql, …)` in `InfrastructureServiceExtensions.cs:38`,
  `AppDbContextFactory.cs:11`, and about ten integration-test fixtures.
- Migrations use provider APIs: `MySqlModelBuilderExtensions.AutoIncrementColumns` (11), `MySqlPropertyBuilderExtensions.UseMySqlIdentityColumn`
  (33), annotations `"MySql:CharSet"` (300) and `"MySql:ValueGenerationStrategy"` (3). Snapshot `ProductVersion` is `9.0.23`.
- `tests/SynthCrate.IntegrationTests/Infrastructure/GlobalCatalogFilterTests.cs:39-41` calls `GetQueryFilter()`,
  which the triage says is obsolete in EF Core 10.
- `.github/dependabot.yml` (nuget) ignores majors of `Microsoft.Extensions.*`, `Microsoft.AspNetCore.*`,
  `Serilog.AspNetCore` and (PR 26) `Stripe.net`. So Identity and DataProtection 10.x come only through this run.

**Web (2026-11-30):**
- `Microting.EntityFrameworkCore.MySql` on nuget.org: **10.0.14** (29 Oct 2026) is the latest EF Core 10 build;
  **11.0.0** (17 Nov 2026) targets `net11.0` only, needs EF Core Relational 11.0.x and MySqlConnector ≥ 3.0.0. **Use
  10.0.x; never 11.x** (the app stays on .NET 10 LTS).
- The fork's README: assembly name **and C# namespaces** renamed from `Pomelo.EntityFrameworkCore.MySql` to
  `Microting.EntityFrameworkCore.MySql`; update references and `using` statements. Read the README's full migration
  list at run time and record anything that applies.
- Check 10.0.14's nuspec for its EF Core Relational range and its **MySqlConnector range** (the triage says
  ≥ 2.6.2). PD15 pre-approved MySqlConnector 3.0.x; if 10.0.14 caps MySqlConnector below 3.0, record that in the
  Decisions Log row and in the handoff, because a later 3.0 PR would then conflict.

## 2. Decisions
- **Made:** PD7 (Phi): move to Microting with EF Core 10, as its own planned change. Run timing: the form answer
  (sheet `2026-11-30e`).
- **Taken by this run (Decisions Log rows, "Claude Code (EF Core 10, design choice)"):**
  - **EF1** Pin `Microting.EntityFrameworkCore.MySql` to an exact 10.0.x (the latest at run time, ≥ 10.0.14) and the
    EF Core packages to `10.0.*` (Application, API Design), Identity and DataProtection EF to 10.0.x.
  - **EF2** Dependabot (nuget) also ignores majors of `Microsoft.EntityFrameworkCore*` and
    `Microting.EntityFrameworkCore.MySql`, so EF 11 / Microting 11 aren't proposed while the app is on .NET 10.
  - **EF3** Remove the `MySqlConnector` security pin if Microting's own minimum already includes the fix
    (≥ 2.4.x patched); otherwise keep it and update its comment.
- **Open:** none. If anything in P3 needs a schema change, STOP (see P3).

## 3. Do not touch
| What | Why |
|---|---|
| The tenancy / soft-delete filters, `CatalogVisibility`, any query semantics | Decided; a provider swap must not change behaviour. |
| Merged migrations' `Up`/`Down` code | Never edit a merged migration. Designer files may change only if the rename forces it (P2). |
| Schema (columns, types, collations, indexes) | No schema change in this run (P3 rule). |
| PRs 12, 13 (and 27, 28) | Other runs or Dependabot own them. |
| `main` directly, force-push, `chore/extraction`, `c2508a9`, CD, dormant modules, secrets | Standing rules. |
| Packages other than the EF/Identity/DataProtection/provider set above (and MySqlConnector per EF3) | Flag any other change instead of making it. |

## 4. Constraints (restated)
No new packages beyond the provider swap and the EF set. TypeScript untouched. Explicit C# types; MediatR +
FluentValidation; `.RequireAuthorization`; `OwnershipGuard` + 404 tests: all must stay green, unchanged. Never log PII;
Serilog only; no secrets. Build and test after each phase; never stack on red.

---

## P1. Swap the provider and move EF to 10
- Replace `Pomelo.EntityFrameworkCore.MySql` with `Microting.EntityFrameworkCore.MySql` (EF1). Move
  `Microsoft.EntityFrameworkCore`, `.Design`, Identity EF and DataProtection EF to 10.0.x. Apply EF3.
- `dotnet restore`: zero NU1107/NU1608. Record any NU warning verbatim.
- Fix compile errors: namespace renames (likely few: there are no `using Pomelo` lines), EF 10 obsoletions
  (`GetQueryFilter()` → the EF 10 replacement; the test must still assert the same thing: every filter reads only
  `DeletedAt`). Update the two comments that name Pomelo.
- **Tests:** build clean (no new warnings by code); unit suite green.
- Commit: `chore(persistence): move to EF Core 10 with the Microting MySQL provider`.

## P2. Migrations still apply, and the model has no hidden change
1. Integration suite: the fixture applies every migration with `MigrateAsync()` to a fresh MySQL 8.4 database, so a
   green suite proves they still apply. Run it in full (expect 344).
2. `TheModel_HasNoChangesTheMigrationsDoNotCapture` (or the repo's equivalent pending-model-changes test) must pass.
   Also run `dotnet ef migrations has-pending-model-changes --project SynthCrate.Infrastructure --startup-project SynthCrate.API`
   if the EF 10 tools support it.
3. If the designer files or snapshot fail to compile because a type moved namespace, change only the `using` lines
   or fully qualified names in `*.Designer.cs` and the snapshot. Never touch a migration's `Up`/`Down`.
**Tests:** this phase is the test. Commit (only if files changed): `chore(persistence): migration designers compile against Microting`.

## P3. Schema-change rule (STOP gate)
If P2 reports pending model changes: generate a throwaway migration on a scratch branch (don't commit), read its SQL,
and classify every statement:
- only annotation/metadata changes with **no** DDL (e.g. `ProductVersion`, provider annotation renames): add one
  migration `AdoptEfCore10` with those changes, review that its `Up` is empty of DDL, and continue;
- any DDL (column type, collation, charset, index, default, identity change): **STOP the run.** Don't commit P1–P3
  beyond the branch; write the exact SQL into the run report for Phi. A data-layer schema change needs its own decision.
Record the classification either way.

## P4. Behaviour checks beyond the suite
- Run the app with the run skill against the local MySQL (3307): sign in as each dev role, open the catalog, a track page,
  the creator's tracks, the admin moderation queue and the AI detection page; upload is optional (needs R2). No 500s;
  record the API log's errors (none expected).
- Spot-check generated SQL for one heavy query (the public track read, `GetPublicTrackHandler`) with EF logging at
  Debug, before (on `main`, in a throwaway worktree) and after: same tables, joins and filters. Record both (no PII:
  local seed data only).
- **Help:** no Help change (no user-visible behaviour). **Benchmark:** staying on a supported data-access stack (EF
  Core 10 LTS on .NET 10 LTS) is the baseline for a production web app.

## P5. Dependabot and records
- `.github/dependabot.yml`: EF2 ignore rules, with a comment like PD9's.
- Decisions Log: EF1–EF3, plus "PD7 done" with the provider version and MySqlConnector range found.
- `docs/claude/database.md`: provider name and version; `docs/claude/backend.md` if it names Pomelo.
- `git grep -n -i pomelo` outside history docs and run reports: zero hits in code, csproj, current docs.
- Commit: `docs(persistence): record the EF Core 10 move`.

---

## 5. Do not build blind
- EF Core 11 / Microting 11: needs .NET 11 (STS); not while the app is on .NET 10 LTS.
- Microting's JSON plugins: not used here.

## 6. Close
1. Self-check:
   - [ ] Restore with no NU1107/NU1608; build with no new warnings; unit, integration (344), format green; Playwright
         both projects green (the e2e suite mocks the API, so this only guards against stray changes).
   - [ ] No schema change, or P3 stopped the run with the SQL recorded.
   - [ ] Filters test still proves `DeletedAt`-only filters.
   - [ ] No Pomelo reference left outside history docs; no 11.x package anywhere.
   - [ ] Help: "no Help change" recorded.
2. Move this prompt to `docs/claude/overnight-prompt-microting-ef10-2026-11-30.md` with the run report; push the branch;
   open the PR (body: why, versions, test counts, the P3 classification); merge on green per README rule 10, only if
   the form said "run now". Then check PRs 12 and 13: record whether Dependabot closed them; don't close them by hand.
3. Refresh the handoff (real time) and append `claude-shared\log.md` lines.
