# Overnight master prompt: Dependabot PRs #2–#17 triage, report only (D2, 2026-11-29)

**Requester:** Phi · **Origin:** Desktop task queue `claude-shared\handoffs\desktop-queue-2026-11-29.md`, item D2.
PR list and diffs read by Desktop from the app repo's git refs at 2026-11-29 19:45; web facts searched the same
evening (§1.3). · **Mode:** fully autonomous, no user present. Never stop to ask. STOP only where a rule says STOP; a
STOP on one PR skips that PR only.
**The deliverable is a report.** Nothing is merged, pushed, approved, commented on or closed. Phi decides.
**Run order:** runs **after** `desktop-prompt-small-fixes-2026-11-29.md`, without waiting for Phi. Independent of it:
every check branches from `main` `8b5d0de`, never from `chore/small-fixes-2026-11-29`.
**Assumed (decided, don't reopen):** global catalog + ownership guards (Decisions Log 2026-11-24).

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git rev-parse --short main                         # 8b5d0de
git status --short                                 # empty, or only the small-fixes run's state on its own branch
git ls-remote origin 'refs/pull/*/head' | sort -t/ -k3 -n   # PRs 2–17 heads as in §1.1
```
`main` must still be `8b5d0de` (the small-fixes run works on its own branch and never moves `main`). If a PR head in
§1.1 has a different SHA, Dependabot rebased it: use the new head and note it. If a PR is gone (closed or merged),
note it and skip it.

### 0.2 Git
```bash
git checkout main
git checkout -b docs/dependabot-triage-2026-11-29      # report branch (resume if it exists)
```
Each PR is checked on a throwaway local branch `tmp/dependabot-<n>` from `main` (§2), deleted after its results are
recorded. Never push any branch. Never run `gh pr merge|review|comment|close`. Read-only GitHub calls (`gh pr view`,
`gh pr diff`, `gh pr checks`) are fine if `gh` is available; otherwise use the git refs.

### 0.3 Baseline on `main` (record counts; if anything is red, record it and STOP the run)
```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
cd frontend && corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint \
  && corepack pnpm test && corepack pnpm build
```
Playwright: run the suite once on `main` with `PLAYWRIGHT_BASE_URL` pointing at a Vite started **without**
`VITE_DEV_AUTO_SIGNIN` (see `SKILL.md` e2e gotcha; port 5098), and record counts. Re-run it only for frontend PRs.

### 0.4 Run report
`docs/claude/run-report-dependabot-triage-2026-11-29.md` with a checklist (one line per PR), the baseline, and one
section per PR. The main deliverable is `docs/claude/dependabot-triage-2026-11-29.md` (§3).

---

## 1. Facts

### 1.1 The PRs (from `refs/pull/<n>/head` at 19:45; all based on `origin/main`, which is 30 commits behind local `main`)
| PR | Head | Change | Files |
|---|---|---|---|
| #2 | `24844fd` | frontend minor-and-patch group, 7 updates | `frontend/package.json`, `pnpm-lock.yaml` |
| #3 | `6e1f289` | `@hookform/resolvers` 5.9.1 → 7.0.9 | same |
| #4 | `ca8714a` | NuGet minor-and-patch group, 4 updates | `SynthCrate.Infrastructure.csproj` |
| #5 | `eb843ee` | `msw` 2.15.0 → 3.0.7 | frontend |
| #6 | `4125b33` | `@microsoft/signalr` 10.0.11 → 11.0.0 | frontend |
| #7 | `4db9fd3` | `jsdom` 30.1.1 → 31.0.1 | frontend |
| #8 | `b242b97` | `MediatR` 14.3.0 → 15.0.0 | `SynthCrate.Application.csproj` |
| #9 | `f60be52` | `@testing-library/jest-dom` 7.0.1 → 8.0.0 | frontend |
| #10 | `dd25eee` | `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 9.0.23 → 10.0.15 | Infrastructure |
| #11 | `8bf78b0` | `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 9.0.23 → 10.0.15 | Infrastructure |
| #12 | `8e8eef0` | `Microsoft.EntityFrameworkCore` 9.0.23 → 10.0.15 | Application |
| #13 | `c29eb73` | `Microsoft.EntityFrameworkCore.Design` 9.0.23 → 10.0.15 | API |
| #14 | `dca951b` | `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.15 → 11.0.0 | Infrastructure |
| #15 | `28871ae` | `Microsoft.Extensions.Configuration.Abstractions` 10.0.15 → 11.0.0 | Application |
| #16 | `e48b9fc` | `MySqlConnector` 2.6.1 → 3.0.0 | Infrastructure |
| #17 | `ca63d8d` | `Serilog.AspNetCore` 10.0.0 → 11.0.0 | API |

(#1 and #18 are Phi's own merged PRs, not Dependabot.) An archived Dependabot branch for `Stripe.net` 53.2.0 exists
under the `archive` remote with no open PR: ignore it; Stripe is dormant.

### 1.2 Repo state that matters
- `global.json`: SDK 10.0.302, roll-forward `latestFeature`; every project targets `net10.0`.
- EF Core packages are `9.*` (Application, API `.Design`); the provider is `Pomelo.EntityFrameworkCore.MySql` 9.0.0;
  `MySqlConnector` 2.6.1; `MediatR` 14.3.0; `Serilog.AspNetCore` 10.0.0.
- Frontend: `msw` ^2.15.0, `@hookform/resolvers` ^5.9.1 (with `react-hook-form` ^7.92.0, `zod` ^4.6.7),
  `@microsoft/signalr` ^10.0.11, `jsdom` ^30.1.1, `@testing-library/jest-dom` ^7.0.1, `vitest` ^5.1.1.

### 1.3 Web facts Desktop found (2026-11-29). Re-check each one at run time and cite your own sources in the report.
- **EF Core 10 vs Pomelo (#10–#13).** A write-up from October 2026 says Pomelo 9.0.0 is still the latest Pomelo
  release, allows only EF Core Relational 9.0.x, and has no EF Core 10 build, nightly feeds included. The two options
  it gives are keeping all EF Core and Identity packages on 9.0.x (which works on net10.0), or switching to the
  `Microting.EntityFrameworkCore.MySql` 10.0.x fork; suppressing the warning crashes at startup
  (startdebugging.net, 2026-10). The Microting fork renamed its assembly and namespaces from Pomelo to Microting
  (github.com/microting/Pomelo.EntityFrameworkCore.MySql). Expect #10–#13 to fail restore (NU1107) or warn (NU1608).
  **Switching providers is a decision for Phi, not this run:** report it as an option, don't try it.
  **Support status:** InfoQ reports that .NET 8 and .NET 9 reached end of support on 10 November 2026. EF Core
  follows the .NET release it ships with, so verify on Microsoft's EF Core support page whether EF Core 9 (what the
  repo runs) is now out of support, and put the answer at the top of the EF Core decision in the report.
- **MediatR (#8).** MediatR moved to a dual licence (RPL-1.5 and commercial) from v13.0, with a free Community edition
  for companies under $5M revenue among others. The repo is **already on 14.3.0**, so the licence question predates
  #8; v15 reads a licence key from `MEDIATR_LICENSE_KEY` or `LUCKYPENNY_LICENSE_KEY` (nuget.org MediatR 15.0.0).
  Report: what v15 changes in code, what happens without a key (warning log? failure?), and that the licence itself is
  a Finance/Legal question. Never add a key.
- **.NET 11 (#14, #15, #6, #17).** .NET 11 shipped 10 November 2026 as an STS release; .NET 10 stays the LTS
  (devblogs.microsoft.com, InfoQ). Check whether each 11.x package supports `net10.0` (its nuspec dependency groups)
  and whether taking it drags other `Microsoft.Extensions.*` or ASP.NET Core packages to 11.x.
- **MySqlConnector 3 (#16).** No change log found by Desktop. Read the official release notes
  (mysqlconnector.net or the GitHub releases) and check Pomelo 9.0.0's declared MySqlConnector range.

---

## 2. Method per PR (same steps every time)

1. `git checkout -b tmp/dependabot-<n> main`.
2. Apply the **package change only**, not the PR's lockfile (it was generated against `origin/main`):
   - NuGet: set the version in the same `.csproj` line the PR changes (`git diff origin/main...<head>` shows it).
   - npm: set the same version in `frontend/package.json`, then `corepack pnpm install` (no `--frozen-lockfile`) to
     regenerate the lockfile against current `main`.
   - Group PRs (#2, #4): apply every bump in the group; list them in the report.
3. Read the package's release notes / change log between the two versions; list breaking changes that touch code in
   this repo (`git grep` the affected APIs and name the files).
4. Run the checks for the layer:
   - NuGet: `dotnet restore` (record NU warnings and errors verbatim), build, unit, integration.
   - npm: `tsc -b`, lint, Vitest, `pnpm build`, and Playwright (both projects) against a no-flag Vite.
5. If a check fails, try **at most** an obvious, local fix (≤ 30 minutes, ≤ 3 files, no new package, no change in
   behaviour) to learn what a merge would need. Record the diff in the report, then **discard it**. Never commit fixes
   on `tmp/*`.
6. Verdict: **merge** (green as is), **merge with changes** (name them), **hold** (blocked by something named, e.g.
   Pomelo, a licence decision), or **close** (superseded or not wanted, with the reason). Add a risk level
   (low/medium/high) and whether it can be merged independently or must go with others (#10–#13 move together).
7. `git checkout docs/dependabot-triage-2026-11-29 && git branch -D tmp/dependabot-<n>`.

Notes:
- PRs targeting the same EF stack (#10–#13) must also be tried **together** once, on `tmp/dependabot-ef10`.
- `@hookform/resolvers` 7 (#3): check its peer ranges against `react-hook-form` ^7.92 and `zod` ^4.6.
- `msw` 3 (#5): check the handler API and Node/test-environment requirements against the test setup in
  `frontend/src/test/` (or wherever `setupServer` lives).
- `jsdom` 31 (#7) and `jest-dom` 8 (#9): check Vitest 5 compatibility.
- `@microsoft/signalr` 11 (#6): check client/server protocol compatibility with the net10.0 server
  (`SynthCrate.API` SignalR hubs).
- Serilog.AspNetCore 11 (#17): check its `Microsoft.Extensions.*` dependency floor on net10.0.

---

## 3. The report Phi reads: `docs/claude/dependabot-triage-2026-11-29.md`
1. **One table first:** PR · package · from → to · verdict · risk · blocker or required change · checked (build/tests).
2. **Recommended merge order** for the "merge" verdicts (smallest risk first; groups last).
3. **Decisions for Phi** (each with options and a recommendation, no decision taken): EF Core 10 (stay on 9.x vs the
   Microting fork vs wait for Pomelo); MediatR licence (Finance/Legal; stay on 14.x vs take 15 vs replace MediatR,
   with an honest cost note); anything else the run turns up.
4. One section per PR: change log summary (paraphrased, cited), affected files, command results (counts), the
   throwaway fix diff if any, verdict.
5. Sources list (URLs read, with the date).
Keep the table to what a person can act on in five minutes.

---

## 4. Decisions, do not touch, constraints

### 4.1 Decisions taken by this run
None. If the run finds it must choose something to continue (e.g. how to pin a transitive package to test a PR),
record the choice in the run report under "Assumptions", not in the Decisions Log.

### 4.2 Do not touch
| What | Why |
|---|---|
| Merging, approving, commenting on, closing or pushing any PR or branch | The deliverable is a report; Phi decides. |
| `main`, `chore/small-fixes-2026-11-29` | Checks run on throwaway branches from `main`. |
| `chore/extraction`, commit `c2508a9` | Public repo; never push or reference them. |
| CD | Stays disabled. |
| Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing, Stripe) | Dormant by decision. |
| Switching EF provider (Pomelo → Microting) | A decision for Phi; report it, don't try it. |
| Licence keys of any kind | Never add one to a file or the environment. |
| `.env`, Vault, secrets | Never read or print values. |

### 4.3 Constraints (restated)
No new packages beyond the PR's own bump (and its regenerated lockfile, discarded with the branch). RTK Query for all
data, no `useEffect` for data fetching (no app code changes expected). TypeScript strict, no `any`; explicit C#
types. MediatR + FluentValidation, validators on every endpoint, `.RequireAuthorization` on every endpoint,
`OwnershipGuard` + 404 tests: unchanged by this run (report if a bump would break any of them). Never log PII, no IPs
in clear, no secrets in source, Serilog structured logs only. Build and test after each PR; a red PR never carries
over to the next (each starts from `main`).

### 4.4 Do not build blind
- Moving to the Microting provider, or to EF Core 10: spec only, in the report's "Decisions for Phi".
- Replacing MediatR: list candidates and the rough size of the change (count handlers and behaviours with
  `git grep -c "IRequestHandler<"`), nothing more.

### 4.5 Help and benchmark
No Help change: no user-visible behaviour changes (nothing is merged). Benchmark note: staying on supported release
lines is the standard; report each package's support status where the vendor publishes it (EF Core 9 first, §1.3).

---

## 5. Close

### 5.1 Final self-check
- [ ] No branch pushed; no PR merged, approved, commented or closed (`git log origin/main..main` unchanged, still 30).
- [ ] No `tmp/dependabot-*` branch left (`git branch --list 'tmp/*'` empty).
- [ ] `main` still `8b5d0de`; `git status` clean on `docs/dependabot-triage-2026-11-29`.
- [ ] The report has a verdict for every open PR in §1.1, with sources.
- [ ] No secret or licence key anywhere.

### 5.2 Deliverables
1. On `docs/dependabot-triage-2026-11-29`: `docs/claude/dependabot-triage-2026-11-29.md`,
   `docs/claude/run-report-dependabot-triage-2026-11-29.md`, and this prompt moved to
   `docs/claude/overnight-prompt-dependabot-triage-2026-11-29.md`. Commits:
   `docs(dependabot): triage PRs 2-17 with verdicts and evidence` and `docs(dependabot): run report`.
2. No Decisions Log entry (no decision taken). If the run had to assume something, it's in the run report.
3. Refresh `claude-shared\handoffs\handoff-2026-11-29.md` once for both runs (small fixes + this): new branches and
   heads, `main` unchanged, what Phi needs to decide. Append `claude-shared\log.md` lines (real clock time).
