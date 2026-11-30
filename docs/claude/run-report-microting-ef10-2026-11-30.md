# Run report: EF Core 10 with the Microting MySQL provider (PD7, D10, 2026-11-30)

Prompt: `docs/claude/overnight-prompt-microting-ef10-2026-11-30.md` (Desktop's D10). Phi's form answer PD21 (sheet
`2026-11-30e`, 12:04): **run now**, merge on green. Run by Claude Code on 2026-11-30, about 12:55–13:30
(Europe/Paris), autonomously, third of three runs (after D12 and D9). Branch `chore/ef-core-10-microting`.

**Result:** the app runs on **EF Core 10.0.15** with **`Microting.EntityFrameworkCore.MySql` 10.0.14** instead of
Pomelo 9.0.0. **No schema change** (P3 had nothing to classify). Every test suite green; the app runs locally for every
dev role with no API errors; the public track read's SQL is unchanged apart from EF Core 10's parameter names.

## Checklist

- [x] 0.1 Live state: `main` = `origin/main` = `80e7a91` when the branch was cut (D12's PR 27 had merged), later
      rebased onto `cf03803` (D9 merged) before pushing; tree clean; `dotnet --version` 10.0.302
- [x] 0.2 Branch, baseline (`main`: build clean, 1822 unit, 344 integration, format clean; after D9: 1866 / 345)
- [x] P1 Provider swap, EF Core 10, EF3
- [x] P2 Migrations apply; no pending model changes
- [x] P3 Schema-change gate: nothing to classify
- [x] P4 App behaviour and SQL spot check
- [x] P5 Dependabot (EF2), Decisions Log, docs
- [x] Close: checks green, prompt filed, this report, PR

## Packages (`dotnet list package --include-transitive`, before → after)

| Package | Before | After |
|---|---|---|
| `Pomelo.EntityFrameworkCore.MySql` | 9.0.0 | removed |
| `Microting.EntityFrameworkCore.MySql` | — | **10.0.14** (exact) |
| `Microsoft.EntityFrameworkCore` (Application) | `9.*` → 9.0.23 | `10.0.*` → 10.0.15 |
| `Microsoft.EntityFrameworkCore.Design` (API) | `9.*` → 9.0.23 | `10.0.*` → 10.0.15 |
| `Microsoft.EntityFrameworkCore.Relational` (transitive) | 9.0.23 | 10.0.15 |
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | `9.*` → 9.0.23 | `10.0.*` → 10.0.15 |
| `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` | 9.0.23 | 10.0.15 |
| `MySqlConnector` | 2.6.2 (direct security pin) | 2.6.2 (transitive, Microting's minimum; pin removed, EF3) |

`dotnet restore`: **no NU1107, no NU1608, no NU warning at all.** `dotnet list package --vulnerable
--include-transitive`: no vulnerable package in any project. No 11.x package anywhere.

**Microting 10.0.14's nuspec (net10.0):** `Microsoft.EntityFrameworkCore.Relational` `[10.0.14, 10.0.999]`,
`MySqlConnector` `2.6.2` (meaning ≥ 2.6.2, **no upper bound**). So the pre-approved MySqlConnector 3.0.x update (PD15)
doesn't conflict with the provider. MIT licence; repository `github.com/microting/Pomelo.EntityFrameworkCore.MySql`.

**The fork's README migration notes** (read 2026-11-30): the assembly name and C# namespaces were renamed from
`Pomelo.EntityFrameworkCore.MySql` to `Microting.EntityFrameworkCore.MySql`; update references and `using` statements.
**Neither applied here:** the repo had no `using Pomelo…` line, and everything it uses (`UseMySql`, `MySqlServerVersion`,
`MySqlModelBuilderExtensions.AutoIncrementColumns`, `MySqlPropertyBuilderExtensions.UseMySqlIdentityColumn`, the
`MySql:CharSet` / `MySql:ValueGenerationStrategy` annotations) is in the `Microsoft.EntityFrameworkCore` namespace in
both packages. The fork's "EF Core 10 migration guide" lists `ExecuteUpdate` setter changes; the build raised none for
this code.

## P1. Provider swap (commit `chore(persistence): move to EF Core 10 with the Microting MySQL provider`)

- csproj changes as in the table; the security-pin comment now explains why the MySqlConnector pin went (EF3) and
  keeps the `System.Data.SqlClient` pin.
- **One EF Core 10 obsoletion:** `GlobalCatalogFilterTests` used `IReadOnlyEntityType.GetQueryFilter()` (CS0618, "Use
  GetDeclaredQueryFilters() instead"). It now reads `e.GetDeclaredQueryFilters()` and asserts the same thing: every
  filter's expression mentions `DeletedAt` and nothing mentions `StudioId` or a tenant. `GetDeclaredQueryFilters()`
  also returns EF Core 10's named filters, so the check is at least as strict as before.
- The two comments that named Pomelo (`DatabaseServerVersion.cs`, `TableNamingTests.cs`) now name the provider
  accurately.
- Build: 0 warnings, 0 errors. Unit: 1822 passed (unchanged count).

## P2. Migrations and the model

- **Integration suite: 344 / 344 passed** on EF Core 10 (the fixture applies every migration with `MigrateAsync()` to a
  fresh MySQL 8.4 Testcontainer). After rebasing onto D9: **345 / 345**.
- `TheModel_HasNoChangesTheMigrationsDoNotCapture` passed.
- `dotnet ef migrations has-pending-model-changes --project SynthCrate.Infrastructure --startup-project SynthCrate.API`:
  **"No changes have been made to the model since the last migration."** (dotnet-ef 10.0.5 against runtime 10.0.15; it
  warns that the tool is older, harmless.)
- No designer or snapshot file needed a change (they compile as they are). The snapshot's `ProductVersion` stays
  `9.0.23` until the next migration is generated; EF doesn't treat that as a model change.

## P3. Schema-change gate

Nothing to classify: no pending model changes, so no throwaway migration, no SQL, no `AdoptEfCore10` migration.
**Classification: no DDL, no annotation change.**

## P4. Behaviour beyond the suite

Ran the app with the run skill against the local MySQL (3307) on the EF Core 10 branch (before the D9 rebase), with
`Microsoft.EntityFrameworkCore.Database.Command` logging at Information:

| Role | Checked | Result |
|---|---|---|
| anonymous | charts top-100, public track list, genres, a missing track (`/api/v1/tracks/no-such-track`) | 200, 200, 200, 404 |
| creator | create a release and a track (writes), read back releases, the track, its provenance, its AI detection, moderation notices, upload quota, `artists/me`; UI `/creator/tracks` and the track page (screenshots looked at) | all 200; the new draft shows "Waiting for audio" |
| listener | notifications; a creator route | 200; 403 (policy, correct) |
| admin | moderation reports, flags, AI-detection status, AI generators, platform stats, a creator's track | all 200 |

Driver smoke (`/`, `/charts/top-100`) and `/discover`: 200, no console errors. **API log over the whole check: 0 Error
or Fatal entries, no 5xx.** The only recurring warning is pre-existing: `SitemapRegenerationJob` retries because R2 isn't
configured locally (`NullR2Service.UploadAsync`), unrelated to EF.

Upload wasn't exercised (needs R2, as the prompt allowed). The local database keeps one draft release and track
("EF10 check release" / "EF10 check track") from this check; it's dev data.

**SQL spot check, `GetPublicTrackHandler`** (`GET /api/v1/tracks/{slug}` with an unknown slug: the visible-track query
with its four includes, then the D11b taken-down `EXISTS` query). Captured from `main` (EF Core 9, a throwaway worktree,
removed afterwards) and from the branch (EF Core 10). The two captures are **identical except the parameter name**:

```text
EF Core 9:   ... AND (`t`.`Slug` = @__query_Slug_0)      -- both queries
EF Core 10:  ... AND (`t`.`Slug` = @query_Slug)
```

Same tables (`tracks`, `releases`, `artists`, `track_provenances`, `ai_generators`), same joins (two INNER JOINs on
soft-delete-filtered subqueries, two LEFT JOINs), same `WherePubliclyVisible` predicate, same `LIMIT 1`. Local seed data
only; no PII in either capture.

**Help:** no Help change (no user-visible behaviour). **Benchmark:** a supported data-access stack (EF Core 10 LTS on
.NET 10 LTS) is the baseline for a production web app.

## P5. Dependabot and records (commit `docs(persistence): record the EF Core 10 move`)

- `.github/dependabot.yml`: ignore semver-major updates of `Microsoft.EntityFrameworkCore*` and
  `Microting.EntityFrameworkCore.MySql` (EF2), with a comment like PD9's.
- Decisions Log: "PD7 done" (provider version, MySqlConnector range), EF1, EF2, EF3.
- `docs/claude/database.md`: a "Stack" paragraph (EF Core 10, Microting 10.0.14, MySqlConnector range,
  `GetDeclaredQueryFilters()`). `backend.md` never named Pomelo.
- `git grep -i pomelo` outside history docs and run reports: only lineage wording ("the Microting fork of Pomelo",
  "Pomelo 9.0.0 pulled 2.4.0" in the removed-pin explanation) and older Decisions Log rows. No package reference, no
  `using`, no current instruction names Pomelo.

## Deviations

1. **Branch cut before D9 merged.** D10 started from `80e7a91` while D9's PR was in CI, and was rebased onto `cf03803`
   (D9 merged) before pushing; nothing was pushed before the rebase. All backend checks were re-run on the rebased tree
   (1866 unit, 345 integration, format clean). The P4 app check and SQL capture ran before the rebase; D9 doesn't touch
   persistence or that query.
2. **Frontend checks.** This branch changes no frontend file; `tsc -b`, lint, Vitest and Playwright are `main`'s
   (green on PR 27's merge locally and on every PR since) and run again in the PR's required "Frontend" check.

## After merge

- PRs 12 and 13 (Dependabot EF Core 10.0.15 from 9.0.23): **don't close by hand**; Dependabot should close them now that
  `main` resolves 10.0.15. Their state is recorded in the handoff.

## Known gaps

- `dotnet-ef` global tool is 10.0.5 (runtime 10.0.15); update with `dotnet tool update -g dotnet-ef` when convenient.
- The snapshot's `ProductVersion` reads 9.0.23 until the next migration is added.

## Verify locally

```bash
git checkout main && git pull --ff-only
dotnet restore SynthCrate.slnx                      # no NU1107 / NU1608
dotnet list SynthCrate.slnx package --include-transitive | grep -E "Microting|EntityFrameworkCore |MySqlConnector"
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build    # Docker running
dotnet ef migrations has-pending-model-changes --project SynthCrate.Infrastructure --startup-project SynthCrate.API
git grep -n -i "Pomelo.EntityFrameworkCore" -- '*.csproj' '*.cs'      # nothing
```
