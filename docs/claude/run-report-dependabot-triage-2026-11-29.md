# Run report: Dependabot triage (D2, 2026-11-29)

Branch `docs/dependabot-triage-2026-11-29`, from local `main` `8b5d0de`. Prompt:
`docs/claude/overnight-prompt-dependabot-triage-2026-11-29.md` (Desktop's D2, run right after D3 at Phi's request).
**Report only.** Deliverable: `docs/claude/dependabot-triage-2026-11-29.md`.

## Live state (0.1)

- `main` = `8b5d0de` (D3 worked on `chore/small-fixes-2026-11-29` and never moved it); 30 ahead of `origin/main`.
- `git ls-remote origin 'refs/pull/*/head'`: PRs #2–#17 at exactly the heads in the prompt's §1.1; `gh pr list`
  shows all 16 open. #1 and #18 are Phi's merged PRs (ignored).
- The PR heads were fetched read-only as local refs `refs/remotes/pr/<n>` to read their diffs (deleted at the end).

## Checklist

- [x] #2 npm minor/patch group
- [x] #3 @hookform/resolvers 7
- [x] #4 NuGet minor/patch group
- [x] #5 msw 3
- [x] #6 @microsoft/signalr 11
- [x] #7 jsdom 31
- [x] #8 MediatR 15
- [x] #9 @testing-library/jest-dom 8
- [x] #10–#13 EF Core 10 (each alone, then together)
- [x] #14 Microsoft.Extensions.Caching.StackExchangeRedis 11
- [x] #15 Microsoft.Extensions.Configuration.Abstractions 11
- [x] #16 MySqlConnector 3
- [x] #17 Serilog.AspNetCore 11

## Baseline on `main` `8b5d0de`

| Check | Result |
|---|---|
| `dotnet build -c Release` | 0 warnings, 0 errors |
| Unit / integration | 1822 / 337 passed |
| `tsc -b` / lint | clean / 0 errors, 7 warnings |
| Vitest | 1425 passed (140 files) |
| `pnpm build` | OK |
| Playwright (Vite on 5095 without `VITE_DEV_AUTO_SIGNIN`, `PLAYWRIGHT_BASE_URL`) | 172 passed (86 chromium-light, 86 chromium-dark), 9.3 min |

## Assumptions (choices made to keep going; not Decisions Log material)

- **Worktrees instead of switching the main checkout.** D2 ran in two git worktrees from `main`:
  `../wt-dependabot` (on `docs/dependabot-triage-2026-11-29`; NuGet PRs and the report) and `../wt-dependabot-fe`
  (detached at `main`; npm PRs), so D3's last Playwright runs and the D2 checks could run at the same time. Each PR
  still got its own `tmp/dependabot-<n>` branch from `main`, deleted after its results were recorded.
- **Playwright only where the e2e suite loads the package:** the baseline, #2 (includes `@axe-core/playwright`,
  `react-router-dom`, `lucide-react`), #3 (`@hookform/resolvers`, app runtime) and #6 (`@microsoft/signalr`, app
  runtime). Skipped for #5 msw, #7 jsdom, #9 jest-dom: the e2e suite mocks the API with `page.route` (87 calls) and
  imports none of them (`git grep` in `frontend/e2e`), so a run can't tell anything about them.
- **No lockfile reuse:** each npm PR's version was set in `package.json` and `corepack pnpm install` regenerated the
  lockfile against current `main`, as the prompt says. After each PR the worktree went back to `main` and
  `pnpm install --frozen-lockfile`.
- **Main's Playwright config in the worktree** still has the old `webServer` (`pnpm dev` on 5173, reuse an existing
  server); it was satisfied by the unrelated app on 5173 while the tests used `PLAYWRIGHT_BASE_URL`. D3's SF3 removes
  that dependency on its own branch.

## Results per PR

NuGet (each: package line edited, `dotnet restore`, Release build, unit, integration):

| PR | Restore | Build | Unit | Integration |
|---|---|---|---|---|
| #4 | clean | 0 warnings | 1822 | 337 |
| #8 | clean | 0 warnings | 1822 | 337 |
| #10 | clean | 2 warnings (CS0618) | 1822 | **54/337** (`MissingMethodException`) |
| #11 | NU1608 | 6 warnings | 1822 | **55/337** |
| #12 | clean | 2 warnings (CS0618) | 1822 | **54/337** |
| #13 | NU1608 | 4 warnings (MSB3277) | 1822 | 337 (test output kept EF 9) |
| #10–#13 together | NU1608 | 6 warnings | 1822 | **55/337** |
| #14 | clean | 0 warnings | 1822 | 337 |
| #15 | clean | 0 warnings | 1822 | 337 |
| #16 | clean | 0 warnings | 1822 | 337 |
| #17 | clean | 0 warnings | 1822 | 337 |

npm (each: version set in `package.json`, `corepack pnpm install`, `tsc -b`, lint, Vitest, `pnpm build`; Playwright
per the assumption above):

| PR | Install | tsc | Lint | Vitest | Build | Playwright |
|---|---|---|---|---|---|---|
| #2 | clean | clean | 0 errors | 1425 | OK | **146/172** (26 axe `label-content-name-mismatch`) |
| #3 | clean | clean | 0 errors | 1425 | OK | 172/172 |
| #5 | clean | **55 errors** (TS2353) | 0 errors | **1424/1425** | **fails** | skipped |
| #6 | clean | clean | 0 errors | 1425 | OK | 172/172, plus a live hub check |
| #7 | clean | clean | 0 errors | 1425 | OK | skipped |
| #9 | clean | clean | 0 errors | 1425 | OK | skipped |

Live check for #6: API from the main checkout (`start.sh`, `WEB_PORT=5094`), its Vite replaced by one from the npm
worktree with `@microsoft/signalr` 11.0.0 and `VITE_DEV_AUTO_SIGNIN=true`; `driver.mjs smoke` against it: both pages
200, no console errors; the API log shows `POST /hubs/notification/negotiate` 200 and `GET /hubs/notification` 101.
Servers stopped afterwards with `stop.sh`.

Verdicts, reasons and sources: `dependabot-triage-2026-11-29.md`.

## Throwaway fix tried (discarded)

All on `tmp/*` branches, never committed, deleted afterwards:

- **#5:** `PlatformReferralPage.test.tsx`, `Reflect.get(target, prop, receiver)` → `Reflect.get(target, prop, target)`
  in the Navigator proxy: that file 34/34 with msw 3. (The `receiver` parameter would then be unused; a real change
  would rename it `_receiver` or drop it.) The 55-file `onUnhandledRequest` rename was **not** tried: it's over the
  prompt's 3-file limit. Recorded as the required change instead, with the evidence that msw 3 ignores the old name.
- **#2:** three source files:
  ```diff
  # frontend/src/shared/components/UserMenu.tsx
  -        aria-label="User menu"
           <UserChip compact={compact} />
  +        <span className="sr-only">User menu</span>
  # frontend/src/features/social/components/ConnectionRow.tsx
  -              aria-label={`Get ${label} verification code`}
  +              aria-label={`Get verification code for ${label}`}
  # frontend/src/features/public/components/PublicCreatorPage.tsx
  -                          aria-label={`${data.name} on ${label}`}
  ```
  With PR #2's bumps: `tsc` clean; Vitest 1422/1425 (3 exact-name queries); the four affected e2e specs 108/110
  (`artist-social-tab.spec.ts:79` looks the button up by its old name). No axe violation left.

## Final self-check

- [x] Nothing pushed; no PR merged, approved, commented on or closed. `git rev-list --count origin/main..main` = 30.
- [x] No `tmp/*` branch left (`git branch --list 'tmp/*'` empty). The read-only PR refs `refs/remotes/pr/*` were
      deleted, and both worktrees deregistered (the report branch stays). Leftover outside the repo:
      `../wt-dependabot-fe` still holds 3 native `.node` files (rolldown, tailwind oxide, lightningcss): hard links
      into the pnpm store whose ACL doesn't let this user delete them. Changing that ACL would change the store's
      copies, so they were left; safe to delete as an administrator.
- [x] Secret scan: the pre-commit hook can't see a worktree's git dir (it scanned 0 bytes for both commits), so the
      same gitleaks image was run from the main checkout over `main..docs/dependabot-triage-2026-11-29`: 2 commits,
      no leaks.
- [x] `main` still `8b5d0de`; `docs/dependabot-triage-2026-11-29` clean after its two commits.
- [x] A verdict for every open PR (#2–#17), with sources.
- [x] No secret or licence key anywhere (no MediatR key added; `.env` values never read).
- [x] No Decisions Log entry (no decision taken); choices made to keep going are under "Assumptions".
- Help: no Help change (nothing merged; no user-visible change).

## Verify commands (for Phi)

```bash
git log --oneline main..docs/dependabot-triage-2026-11-29
git branch --list 'tmp/*'                 # empty
git rev-list --count origin/main..main     # 30
# Reproduce one verdict, e.g. the EF Core 10 failure (throwaway branch; don't commit):
git checkout -b tmp/ef10 main
sed -i 's/"Microsoft.EntityFrameworkCore" Version="9.\*"/"Microsoft.EntityFrameworkCore" Version="10.*"/' SynthCrate.Application/SynthCrate.Application.csproj
dotnet build SynthCrate.slnx -c Release && dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # ~283 MissingMethodException
git checkout -- . && git checkout main && git branch -D tmp/ef10
```
