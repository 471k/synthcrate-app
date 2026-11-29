# Dependabot PRs #2–#17: triage (2026-11-29)

Report only: nothing was merged, approved, commented on, closed or pushed. Every PR was re-applied to local `main`
`8b5d0de` (its package change only; npm lockfiles regenerated against current `main`) on a throwaway branch, checked,
and the branch deleted. Prompt: `docs/claude/overnight-prompt-dependabot-triage-2026-11-29.md`. Run details:
`docs/claude/run-report-dependabot-triage-2026-11-29.md`.

**Baseline on `main`:** build 0 warnings; unit 1822; integration 337; `tsc -b` clean; lint 0 errors (7 warnings);
Vitest 1425; `pnpm build` OK; Playwright 172 (86 light + 86 dark).

## 1. The table

| PR | Package | From → to | Verdict | Risk | Blocker or required change | Checked |
|---|---|---|---|---|---|---|
| #4 | NuGet group: AWSSDK.S3, Resend, MySqlConnector, System.Data.SqlClient | 4.1.2→4.1.2.1, 0.27.0→0.29.0, 2.6.1→2.6.2, 4.8.6→4.9.1 | **Merge** | Low | None | build, unit 1822, integ 337 |
| #16 | MySqlConnector | 2.6.1 → 3.0.0 | **Merge** (after #4) | Medium | None found; read §4 #16 for the 3.0 breaking list, none of which this repo uses | build, unit 1822, integ 337 |
| #2 | npm group (7) | patch/minor | **Merge with changes** | Low | axe-core 4.14 now flags WCAG 2.5.3 "label in name" on 3 existing controls (26 e2e failures). Fix the 3 aria-labels first (§4 #2) | tsc, lint, Vitest 1425, build; e2e 146/172 |
| #3 | @hookform/resolvers | 5.9.1 → 7.0.9 | **Merge** | Low | None: the repo uses only `@hookform/resolvers/zod` (16 imports); v6/v7 broke the Effect and TypeBox resolvers only; peers `react-hook-form ^7.55`, `zod ^3.25 or ^4` match | tsc, lint, Vitest 1425, build, e2e 172 |
| #6 | @microsoft/signalr | 10.0.11 → 11.0.0 | **Merge** | Low | None. Checked live: the 11.0.0 client negotiated (200) and opened the WebSocket (101) to the .NET 10 notification hub, no console errors | tsc, lint, Vitest 1425, build, e2e 172, live hub |
| #7 | jsdom | 30.1.1 → 31.0.1 | **Merge** | Low | None (test-only) | tsc, lint, Vitest 1425, build |
| #9 | @testing-library/jest-dom | 7.0.1 → 8.0.0 | **Merge** | Low | None: v8 needs Vitest ≥ 5 (repo: ^5.1.1) and the repo already imports `@testing-library/jest-dom/vitest` | tsc, lint, Vitest 1425, build |
| #5 | msw | 2.15.0 → 3.0.7 (3.0.8 resolved) | **Merge with changes** | Medium | Rename `onUnhandledRequest` → `onUnhandledFrame` in 55 test files (tsc and `pnpm build` fail: 55 × TS2353), and fix one test's Navigator proxy. **Without the rename msw 3 silently falls back to `"warn"`**, so unmocked requests would stop failing tests | tsc 55 errors, Vitest 1424/1425, build fails |
| #8 | MediatR | 14.3.0 → 15.0.0 | **Hold** | Low (technical) | Phi: the MediatR licence decision (§3.2). Technically green | build, unit 1822, integ 337 |
| #10 | Microsoft.AspNetCore.DataProtection.EntityFrameworkCore | 9.0.23 → 10.0.15 | **Hold** | High | Pomelo 9 has no EF Core 10 build: 283 integration tests fail (`MissingMethodException`). Moves with #11–#13 (§3.1) | build, unit 1822, integ 54/337 |
| #11 | Microsoft.AspNetCore.Identity.EntityFrameworkCore | 9.* → 10.* | **Hold** | High | Same; NU1608 | build, unit 1822, integ 55/337 |
| #12 | Microsoft.EntityFrameworkCore | 9.* → 10.* | **Hold** | High | Same | build, unit 1822, integ 54/337 |
| #13 | Microsoft.EntityFrameworkCore.Design | 9.* → 10.* | **Hold** | High | Same. Its tests pass only because the test output unified on EF 9 (MSB3277); the API itself resolves EF 10.0.15 | build, unit 1822, integ 337 (misleading) |
| #14 | Microsoft.Extensions.Caching.StackExchangeRedis | 10.0.15 → 11.0.0 | **Close** (or hold) | Low | Green, but pulls five `Microsoft.Extensions.*` abstractions to 11.0.0 (.NET 11, STS) into a .NET 10 LTS app (§3.3) | build, unit 1822, integ 337 |
| #15 | Microsoft.Extensions.Configuration.Abstractions | 10.* → 11.* | **Close** (or hold) | Low | Same (§3.3) | build, unit 1822, integ 337 |
| #17 | Serilog.AspNetCore | 10.0.0 → 11.0.0 | **Close** (or hold) | Low | Same: it tracks `Microsoft.Extensions.Hosting` 11 (§3.3) | build, unit 1822, integ 337 |

"EF set": #10–#13 were also applied together (`tmp/dependabot-ef10`): restore NU1608, build 6 warnings, unit 1822,
integration 55/337 with the same `MissingMethodException`.

## 2. Recommended merge order (for the "merge" verdicts)

1. **#4** NuGet minor/patch group (also gives MySqlConnector 2.6.2, which the Microting provider needs later).
2. **#7** jsdom, **#9** jest-dom (test-only, independent).
3. **#3** @hookform/resolvers, **#6** @microsoft/signalr (app runtime, both checked end to end).
4. **#16** MySqlConnector 3.0.0 (after #4; it supersedes #4's MySqlConnector line, so expect a one-line conflict).
5. **#2** npm group, once the three aria-label fixes (§4 #2) are in.
6. **#5** msw, with the 55-file rename and the one test fix in the same change.

Dependabot PRs are based on `origin/main`, 30 commits behind local `main`; each will need a rebase (or Dependabot's
"recreate") after `main` is pushed. The verdicts here were measured against local `main`.

## 3. Decisions for Phi (options and a recommendation; nothing decided here)

### 3.1 EF Core 10 (#10–#13)

**Support status first:** EF Core 9, which the repo runs, has been **out of support since 10 November 2026**
(Microsoft's EF Core releases table: EF Core 9.0, target .NET 8, "supported until November 10, 2026"; EF Core 10.0
until November 10, 2028). .NET 8 and 9 ended the same day; .NET 10 is the LTS until November 2028. So staying on
EF Core 9 means no more security fixes for the data layer, while the app already runs on .NET 10.

**Why the PRs can't merge:** the provider, `Pomelo.EntityFrameworkCore.MySql` 9.0.0, declares
`Microsoft.EntityFrameworkCore.Relational [9.0.0, 9.0.999]` and has no EF Core 10 release. Its README now points EF
Core 10+ users to the Microting fork; the EF Core 10 tracking issue (#2007) is still open with no date. Measured
here: with EF Core 10 and Pomelo 9, 283 of 337 integration tests fail on the first database call with
`MissingMethodException: Method not found: 'System.String Microsoft.EntityFrameworkCore.Diagnostics.AbstractionsStrings.ArgumentIsEmpty(System.Object)'`.
Suppressing NU1608 would ship exactly that.

| Option | What it takes | Cost and risk |
|---|---|---|
| A. Stay on EF Core 9 + Pomelo 9 for now | Close or ignore #10–#13 | Nothing to do today, but the data layer is unsupported since 2026-11-10. Fine until launch traffic; not a long-term state |
| B. Move to `Microting.EntityFrameworkCore.MySql` 10.0.x + EF Core 10 (all four packages together) | Swap the provider package; rename `Pomelo.*` namespaces/usings to `Microting.*` (the fork renamed the assembly and namespaces; `UseMySql(connectionString, serverVersion)` is unchanged per its README); EF 10 code fixes (e.g. `GetQueryFilter()` is obsolete in EF 10, used in `tests/SynthCrate.IntegrationTests/Infrastructure/GlobalCatalogFilterTests.cs:40-41`); regenerate nothing, but run `TheModel_HasNoChangesTheMigrationsDoNotCapture` and the full suite; MySqlConnector ≥ 2.6.2 (so #4 first) | MIT licence. A fork maintained by one company rather than the Pomelo Foundation; the change is mechanical but touches every file that imports `Pomelo.*` and the migration designer files. A day of work plus a careful migration test on a copy of the data |
| C. Oracle's `MySql.EntityFrameworkCore` 10.0.x | Different provider and ADO driver (`MySql.Data`), different type mappings | GPL-2.0 with the Universal FOSS exception; a provider switch with real behaviour differences. Not recommended |
| D. Wait for an official Pomelo 10 | Nothing | Open-ended: no release since the maintainer's "soon" (October 2025) |

**Recommendation:** B, as its own planned change (not by merging these PRs), before launch; until then A. When B is
done, #10–#13 are superseded: close them.

### 3.2 MediatR licence (#8)

The licence question **predates #8**: the repo is already on MediatR 14.3.0, and MediatR has been dual-licensed
(RPL-1.5 or commercial, with a free Community edition for small companies) since v13. Taking 15.0.0 changes nothing
about that. Technically 15.0.0 is green here (build, unit 1822, integration 337). Its changes: it targets .NET 11 as
well as .NET 10 and drops .NET 8/9; `0` now disables the generic registration and timeout limits (this repo sets
neither). The licence key is read from `cfg.LicenseKey`, a key factory, or the `MEDIATR_LICENSE_KEY` /
`LUCKYPENNY_LICENSE_KEY` environment variables. Without a key, the README refers to "the license warning" (a log line
that can be filtered by category `LuckyPennySoftware.MediatR.License`); the project wiki (via a web search summary) says
enforcement is by log only, with no runtime effect. No key was added.

| Option | Cost |
|---|---|
| A. Stay on 14.3.0 | Same licence position as today; close #8 |
| B. Take 15.0.0 | Same licence position; small upgrade |
| C. Replace MediatR | 165 `IRequestHandler<>` implementations and 3 pipeline behaviours (`ValidationBehavior`, `AuditLogBehavior`, `PlanLimitBehavior`) in `SynthCrate.Application/Common/Behaviors/`. Candidates: a small in-house dispatcher (an interface plus DI scan, behaviours as decorators), or an MIT library such as `Mediator` (source-generated). Several days, mostly mechanical; every handler's signature changes |

Which licence applies (Community edition eligibility, or a paid licence) is a **Finance/Legal** question, not a code
one. **Recommendation:** get that answer first; hold #8 until then, then B if the licence is fine, otherwise C.

### 3.3 .NET 11 packages in a .NET 10 LTS app (#14, #15, #17)

All three build and pass on `net10.0`, but each pulls `Microsoft.Extensions.*` abstractions to 11.0.0 (resolved in the
API: `Caching.Abstractions`, `DependencyInjection.Abstractions`, `Logging.Abstractions`, `Options`, `Primitives`
for #14; `Configuration.Abstractions`, `Primitives` for #15; plus `Hosting.Abstractions` for #17). .NET 11 is an STS
release (supported to November 2028, same end date as .NET 10 LTS); the app's shared framework stays at 10.0, so the
app would run with some 11.0 assemblies beside the 10.0 framework.

**Recommendation:** stay aligned with the shared framework: close #14, #15 and #17 and add a Dependabot `ignore`
rule for major updates of `Microsoft.Extensions.*`, `Microsoft.AspNetCore.*` and `Serilog.AspNetCore` until the app
moves to a new .NET (a config change in `.github/dependabot.yml`, not made here). If Phi prefers the newest packages,
they are low risk to merge: tests are green.

### 3.4 Found by this run

- **WCAG 2.5.3 (Label in Name) fails on three controls today**, surfaced by axe-core 4.14 in #2: the header user
  menu button (aria-label "User menu", visible text is the user's name and role), the Social tab's "Get verification
  code" buttons (aria-label "Get Facebook verification code" doesn't contain the visible "Get verification code"),
  and the public creator page's social links (aria-label "Ana Kola on YouTube", visible "YouTube @anakola"). These
  are real accessibility bugs independent of the PR; the fix is small (§4 #2).
- `System.Data.SqlClient` is deprecated by Microsoft (use `Microsoft.Data.SqlClient`). It's only here to lift a
  vulnerable transitive copy from Dapper via Hangfire.MySqlStorage; 4.9.1 has no advisory. Nothing to do now.

## 4. Per PR

### #2 npm minor/patch group
Bumps: `lucide-react` ^1.76.0→^1.80.0 (1.83.0 resolved), `react-router-dom` 7.18.6→7.18.7, `@axe-core/playwright`
4.13.0→4.14.1, `@types/leaflet` 1.9.22→1.9.23, `@types/node` 26.6.6→26.6.10, `@types/react` 19.3.0→19.3.2,
`typescript-eslint` 8.73.0→8.74.0. Install clean, no peer warnings. `tsc` clean, lint 0 errors, Vitest 1425,
`pnpm build` OK. **Playwright 146/172: 26 failures (13 per project), all one axe rule,
`label-content-name-mismatch` (serious, WCAG 2.5.3 Label in Name),** which axe-core 4.14 reports and 4.13 didn't, on:
the header user-menu button (`UserMenu.tsx:24`, aria-label "User menu" hides the visible name and role), the Social
tab's "Get verification code" buttons (`ConnectionRow.tsx:149`, aria-label "Get Facebook verification code"), and
the public creator page's social links (`PublicCreatorPage.tsx:71`, aria-label "Ana Kola on YouTube").

Throwaway fix (3 source files, discarded): drop the user menu's aria-label and add a `sr-only` "User menu" after the
chip; aria-label `Get verification code for ${label}`; drop the link's aria-label so its name is the visible
platform and handle. Result: `tsc` clean; the four affected e2e specs 108 passed, 2 failed (the spec that looks up
"Get Facebook verification code" by name); Vitest 3 failed (exact-name queries in `UserMenu.test.tsx`,
`ConnectionRow.test.tsx`, `PublicCreatorPage.test.tsx`). So the merge needs the 3 source changes plus name updates
in 4 test files (`artist-social-tab.spec.ts:79` and the three unit tests). No axe violation remained. Verdict:
**merge with changes**, low risk; the fix is worth doing on its own (real WCAG 2.5.3 failures). Help: none of the
three is described by name in Help.

### #3 @hookform/resolvers 5.9.1 → 7.0.9
v6.0.0 (2026-10-19): the Effect resolver needs `effect@^4`. v7.0.0 (2026-10-31): the TypeBox resolver needs `typebox`
^1. Neither is used here: every import is `@hookform/resolvers/zod` (16 files). 7.0.9 peers: `react-hook-form
^7.55.0` (repo ^7.92.0), `zod ^3.25.0 || ^4.0.0` (repo ^4.6.7). All checks green, e2e 172/172. **Merge**, low.

### #4 NuGet minor/patch group
`AWSSDK.S3` 4.1.2→4.1.2.1 (no notes published; the AWS changelog returned 503), `Resend` 0.27.0→0.29.0 (0.28 adds
received-email filters; 0.29 swaps Svix for StandardWebhooks in `Resend.Webhooks`, public API unchanged, and drops
Newtonsoft.Json and Polly as transitive packages: the build shows nothing here used them), `MySqlConnector`
2.6.1→2.6.2 (adds a `SkipCertificateRevocationCheck` option), `System.Data.SqlClient` 4.8.6→4.9.1 (deprecated
package, kept only to lift Dapper's vulnerable transitive copy; 4.9.x has no advisory). Restore clean, build
0 warnings, unit 1822, integration 337. **Merge**, low.

### #5 msw 2.15.0 → 3.0.7
msw 3 is ESM-only, needs Node ≥ 22 (this machine: 24.22) and TypeScript ≥ 5.9 (repo ~6.0), moves handlers to
subpath exports (root imports still resolve here: no import errors), renames `onUnhandledRequest` to
`onUnhandledFrame`, stops managing cookies in Node and stops patching `setTimeout`. Here: `tsc` 55 × TS2353 (every
`setupServer().listen({ onUnhandledRequest: "error" })`), so `pnpm build` fails; Vitest 1424/1425. The one failure
is `PlatformReferralPage.test.tsx`: msw 3 reads `navigator.product`, and the test's Navigator proxy forwards the
proxy as the receiver, which jsdom rejects. Throwaway fix (1 file): `Reflect.get(target, prop, target)` in that
proxy → 34/34. **Runtime check:** msw 3.0.8's code only reads `onUnhandledFrame` and defaults it to `"warn"`, so
the old option is silently ignored. Verdict: **merge with changes** (the 55-file mechanical rename, the test
fix, then `tsc`), medium: easy to get wrong by merging the bump alone.

### #6 @microsoft/signalr 10.0.11 → 11.0.0
No SignalR or JS-client item in the ASP.NET Core 11 breaking-changes list; Microsoft's docs don't state cross-version
client/server compatibility, so it was checked live: API from `main` (.NET 10) plus a Vite serving the 11.0.0 client,
signed in as the demo creator: `POST /hubs/notification/negotiate` 200, `GET /hubs/notification` 101 (WebSocket),
driver smoke with no console errors. Vitest 1425 (incl. the four SignalR test files), e2e 172/172. **Merge**, low.

### #7 jsdom 30.1.1 → 31.0.1
31.0.0: optional canvas backend now `@napi-rs/canvas` (not used here), a new integrated CSS implementation (computed
styles may differ), and documents may come back partially parsed. Vitest 1425 green, so no test here depends on the
old CSS behaviour. Test-only. **Merge**, low.

### #8 MediatR 14.3.0 → 15.0.0
See §3.2. Restore clean, build 0 warnings, unit 1822, integration 337; `net10.0` dependency group present
(`Microsoft.Extensions.*.Abstractions` ≥ 10.0.0, so nothing is pulled to 11). **Hold** for the licence decision.

### #9 @testing-library/jest-dom 7.0.1 → 8.0.0
8.0.0 drops support for Vitest < 5 ("stay on v7 if you can't upgrade to Vitest 5"). The repo is on Vitest ^5.1.1 and
uses the `@testing-library/jest-dom/vitest` entry (`src/test/setup.ts:1`). Vitest 1425 green. **Merge**, low.

### #10–#13 EF Core 10
See §3.1. Each alone: restore NU1608 where `Relational` is lifted to 10.0.15 (#11, #13), build passes with `CS0618`
(`GetQueryFilter()` obsolete, `GlobalCatalogFilterTests.cs:40-41`) and for #13 MSB3277 version conflicts; integration
#10 54/337, #11 55/337, #12 54/337 (`MissingMethodException` in Pomelo), #13 337/337 only because the test output
kept EF 9.0.23. Together (`tmp/dependabot-ef10`): integration 55/337. **Hold** (all four together, after the
provider decision); close them once option B lands.

### #14, #15, #17 (.NET 11 / Serilog 11)
All green (build 0 warnings, unit 1822, integration 337). Resolved extra 11.0.0 packages are listed in §3.3.
Serilog.AspNetCore 11.0.0 lists no breaking change (v11 "updates for .NET 11.0"); its `net10.0` group needs
`Serilog.Extensions.Hosting` 11.0.0, which needs `Microsoft.Extensions.Hosting.Abstractions` 11.0.0.
`Microsoft.Extensions.Caching.StackExchangeRedis` 11.0.0 and `Configuration.Abstractions` 11.0.0 list `net10.0`
groups that require the 11.0.0 abstractions. **Close** (recommended) or merge if Phi prefers; low risk either way.

### #16 MySqlConnector 2.6.1 → 3.0.0
3.0.0 breaking list: drops the net6.0/net9.0 builds (net10.0 and net8.0 remain; this repo uses net10.0); removes the
experimental OpenTelemetry semantic conventions (not used here); `VARBINARY(16)` no longer read as `Guid` with
`GuidFormat=Binary16` (not used: no `GuidFormat` anywhere); a changed database is reselected on pooled connections;
XA transactions from `TransactionScope` default to SERIALIZABLE (Hangfire's storage sets `UseXaTransactions = false`,
`InfrastructureServiceExtensions.cs:317`); some schema-table columns changed from long to ulong (no `GetSchema` use).
Pomelo 9.0.0 declares `MySqlConnector >= 2.4.0` with no upper bound, so restore is clean. Build 0 warnings, unit
1822, integration 337 (real MySQL). **Merge** after #4, medium (a major version under an EF provider built against
2.x; the suite is the evidence).

## 5. Sources (read 2026-11-29)

- EF Core releases and support: https://learn.microsoft.com/en-us/ef/core/what-is-new/
- .NET support policy: https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core
- Pomelo README and EF Core 10 issue: https://github.com/PomeloFoundation/Pomelo.EntityFrameworkCore.MySql,
  https://github.com/PomeloFoundation/Pomelo.EntityFrameworkCore.MySql/issues/2007
- Microting fork: https://github.com/microting/Pomelo.EntityFrameworkCore.MySql,
  https://www.nuget.org/packages/Microting.EntityFrameworkCore.MySql
- Oracle provider: https://www.nuget.org/packages/MySql.EntityFrameworkCore
- MySqlConnector version history (2.6.2, 3.0.0): https://mysqlconnector.net/overview/version-history/
- MediatR: https://github.com/LuckyPennySoftware/MediatR/releases, https://www.nuget.org/packages/MediatR/15.0.0;
  the "log only, no runtime effect" statement comes from the project wiki's licence page as summarised by a web
  search (https://github-wiki-see.page/m/LuckyPennySoftware/MediatR/wiki/License-Key-Configuration), not read in full
- Serilog.AspNetCore 11: https://github.com/serilog/serilog-aspnetcore/releases,
  https://www.nuget.org/packages/Serilog.AspNetCore/11.0.0
- Microsoft.Extensions 11 packages: https://www.nuget.org/packages/Microsoft.Extensions.Caching.StackExchangeRedis/11.0.0,
  https://www.nuget.org/packages/Microsoft.Extensions.Configuration.Abstractions/11.0.0
- Resend .NET: https://github.com/resend/resend-dotnet/releases
- System.Data.SqlClient: https://www.nuget.org/packages/System.Data.SqlClient/4.9.1
- AWSSDK.S3 4.1.2.1: https://www.nuget.org/packages/AWSSDK.S3/4.1.2.1 (the AWS changelog returned 503)
- msw 3: https://github.com/mswjs/msw/releases, https://mswjs.io/docs/migrations/2.x-to-3.x
- @hookform/resolvers: https://github.com/react-hook-form/resolvers/releases,
  https://github.com/react-hook-form/resolvers/blob/v7.0.9/package.json
- @microsoft/signalr: https://registry.npmjs.org/@microsoft/signalr/11.0.0,
  https://learn.microsoft.com/en-us/aspnet/core/breaking-changes/11/overview,
  https://learn.microsoft.com/en-us/aspnet/core/signalr/supported-platforms
- jsdom: https://github.com/jsdom/jsdom/releases
- @testing-library/jest-dom: https://github.com/testing-library/jest-dom/releases
- Vitest 5 migration: https://vitest.dev/guide/migration/
- axe-core rule `label-content-name-mismatch`: from the Playwright output of #2 (rule id, help text, impact and nodes)
- Local evidence: the nuspec files of MediatR 15.0.0, Serilog.AspNetCore 11.0.0, Serilog.Extensions.Hosting 11.0.0,
  MySqlConnector 3.0.0 and Pomelo 9.0.0 in the NuGet cache; msw 3.0.8's `lib/` (the `onUnhandledFrame ?? "warn"` default)
