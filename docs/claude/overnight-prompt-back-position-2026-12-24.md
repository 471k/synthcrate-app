# Overnight prompt: Back returns to the right place, and browser tests on the built site (D67, 2026-12-24)

**Requester:** Phi, chat, 2026-12-24 14:38 ("Write a small separate prompt for the Back button bug, with some browser tests
run against the built site").
**Origin:** Code's finding in D62 and D63 (`run-report-theme-foundation-2026-12-23.md` §8). Desktop reproduced it on 2026-12-24 in a
scratch clone of `ab63c51` and tested the fix below there. Nothing was pushed.
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing pushed.
**Order:** before D64 (`desktop-prompt-theme-public-2026-12-24.md`), which changes the pages this protects.
**Scope:** one frontend hook, its tests, one Playwright config, one CI step. No C#, no migration, no package, no visible design.
**GitHub:** one branch, one PR; Code merges it itself under PD145 when §9 is clean, all 7 required checks are green on the PR
head, there is no conflict and no STOP. Never push to `main`, never force-push, no closing keyword followed by `#<number>`.
**Deploying:** not part of this run. CD stays disabled.

```bash
git status --short          # first. Dirty: commit `chore: checkpoint before back-position`, never a stash
git checkout main && git pull --ff-only && git checkout -b fix/back-position-2026-12-24
git config core.hooksPath .githooks
```
Leave the untracked `.claude/settings.local.json` out of every commit.

## 0. Live-state check (report and STOP if it differs)

```bash
git fetch --prune origin
git rev-parse --short origin/main     # ab63c51
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'   # Dependabot only (56, 83, 85 on 2026-12-24)
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline:** unit 2513, integration 713, Vitest 2018, Playwright 208, `test:csp` 18, lint 0 errors / 7 warnings, entry 303.7 KB.
Run the frontend suites once. Vite allows one dev server per project: stop a running one before Playwright.

## 1. Decisions

**Already made, keep:** D29-SF7 (fresh loads are keyed by path), PW1 (lazy routes), PD151 (`PlayerHost` in the router root),
PD145 (merging). Code's own decisions start at **PD176** (PD174 is reserved for D64).
**Record in the Decisions Log, nothing to build:** **PD175 (Phi, 2026-12-24, N65):** public visibility does not require a genre. The
rule stays at publishing (`Track.Publish`); `CatalogVisibility` doesn't change.
**Flag, never guess:** making the new CI step a separate required check (that changes branch protection; Phi decides).

## 2. The cause (reproduced)

React Router's `ScrollRestoration` scrolls to the saved position **once**, when the route renders. The list page is then still its
loading rows. A page can't scroll past its end, so the browser stops at the end of the short page. The tracks arrive, the page
grows, and nothing scrolls again. Trace on the built site, 1280×600, saved position 500:

```text
scrollTo(0, 500)  while the furthest possible position is 221   ->  221, and it stays there
```

| Case (Discover, saved at 500) | Before | With the fix |
|---|---|---|
| Built site, Back after a full load | 221, 10 of 10 | 500, 10 of 10 |
| Built site, API answer 400 ms late | 221, 5 of 5 | 500, 6 of 6 |
| **Dev server**, API answer 400 ms late | **221, 4 of 4** | 500, 6 of 6 |
| In-app Back after 63 s on the other page | 221 | 500 |
| In-app Back straight away | 500 | 500 |

**Two corrections to the finding.** It is not a built-site bug: the dev server only hides it, because there the modules load so
slowly that the mocked tracks arrive first. And it also hits in-app Back once RTK Query has dropped the list from its cache
(60 s by default), which is ordinary browsing: open a creator, read for a minute, go back.

## 3. The change

### Phase A. Restore once the page is tall enough

New file `frontend/src/app/useHoldRestoredScroll.ts`. This is the version tested; keep its behaviour, improve the wording:
```ts
export function useHoldRestoredScroll(readTarget: () => number | false | null) {
  const { key } = useLocation();
  useEffect(() => {
    const target = readTarget();
    if (typeof target !== "number" || Math.abs(window.scrollY - target) <= 1) return;
    const root = document.documentElement;
    const inputs = ["wheel", "touchstart", "pointerdown", "keydown"] as const;
    const restore = () => {
      if (root.scrollHeight - window.innerHeight < target) return;
      stop();
      window.scrollTo(0, target);
    };
    const observer = new ResizeObserver(restore);
    const timer = window.setTimeout(() => stop(), GIVE_UP_MS);   // 10_000
    function stop() {
      observer.disconnect();
      window.clearTimeout(timer);
      for (const type of inputs) window.removeEventListener(type, stop);
    }
    for (const type of inputs) window.addEventListener(type, stop, { passive: true });
    observer.observe(document.body);
    return stop;
  }, [key, readTarget]);
}
```
In `frontend/src/app/router.tsx`, `ScrollRestorationRoot` calls it; `ScrollRestoration` and its `getKey` stay as they are:
```ts
const readRestoredScroll = () => router.state.restoreScrollPosition;   // module level: a stable function
```
Rules it must keep, each with a test:
- It scrolls at most once per navigation, straight to the place. No stepwise scrolling while the page grows.
- **The visitor wins.** A wheel, touch, pointer or key press cancels it. Also cancel if the position moved by more than 1 px for
  any other reason (dragging the scrollbar fires none of those four).
- Nothing happens on a new page, on a hash link, or when the first restore already worked.
- It gives up after 10 s, and when the visitor leaves the page. If the list is shorter now, the browser's clamped position stays.
- No smooth scrolling (`prefers-reduced-motion` needs no special case).
- No `style`, no state, no re-render.

It is a DOM effect, not data fetching: add it to the approved `useEffect` list in `docs/claude/conventions.md`.

**Tests.** `useHoldRestoredScroll.test.tsx` (stub `ResizeObserver`, `scrollHeight`, `scrollTo`): one test per rule above.
`e2e/scroll-restoration.spec.ts`: keep today's test; add
1. the tracks answer 400 ms late on Back: ends at 500. **It must fail on today's code, on the dev server too:** show that in the report;
2. in-app Back after the cache expired (`page.clock`, forward 61 s): ends at 500;
3. a wheel scroll during the wait: the page stays where the visitor put it;
4. the same Back check on a chart and on a creator page.
Never use a fixed wait where a poll will do; "stays there" checks may wait, with a comment saying why.

**Benchmark.** Bandcamp, Beatport and every ordinary multi-page site get this from the browser. MDN describes the browser's own
restoring at `History.scrollRestoration`; a single-page app that takes it over has to match it. Confirm with a web search and cite.
**Partial** today (right only when the answer is cached), **Present** after.
**Help:** no Help change. Nothing in Help describes the Back button (check with a search for "back").

Commit: `fix(app): back returns to the place you left once the list has loaded`.

### Phase B. A few browser tests on the built site

The suite runs on the dev server only, so lazy chunks, the service worker and real load order are never exercised together.

- New `frontend/playwright.built.config.ts`: extends `playwright.config.ts`; its `webServer` is `vite preview --port 4173 --strictPort`
  (Vite's bin through `node`, like the dev config); it needs an existing `dist` and says so if there is none; `testMatch` lists
  the files by name.
- The files: `scroll-restoration`, `critical-path`, `public-header-footer`, `preview-player`. Desktop ran all four on the built site
  on 2026-12-24: 19 passed, about 30 s in total. Not `route-splitting` (its three tests look for dev module addresses) and not
  `public-page-breakpoints` (one test is about the dev server).
- `package.json`: `"test:e2e:built": "playwright test --config playwright.built.config.ts"`.
- `.github/workflows/ci.yml`, job "Frontend", after "E2E tests": a step "E2E tests on the built site" running `pnpm test:e2e:built`,
  using the `dist` that the build step made. Upload its report with the others on failure, under its own name. It is part of a job
  that is already required, so branch protection doesn't change.
- Read what `dist` was built with in CI first (`VITE_*` values). If a listed spec depends on a value CI doesn't set, report it.
- Keep it small: a new file joins only if it can catch something the dev server hides. Write that rule at the top of the config.

**Tests:** the run itself, twice in a row, locally and in CI. Report the added CI time; over 3 minutes, STOP.
**Benchmark:** not applicable (test setup). **Help:** no Help change.

Commit: `test(e2e): run the load-order specs on the built site`.

## 4. Do not touch

- `chore/extraction`, commit `c2508a9`: never pushed (public repo). CD disabled.
- `ScrollRestoration`'s `getKey`; RTK Query's cache time (a longer one would only hide this); the loading rows' heights.
- Colours, fonts, layouts (D64). `playwright.csp.config.ts`. The service worker (`public/sw.js`).
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing). `k8s/`. Dependabot PRs. Other CI jobs.

## 5. Do not build blind

Running the whole suite on the built site; `test:csp` in CI (needs Docker there); keeping lists in the cache longer; restoring the
scroll inside horizontally scrolling lists (D64 adds two of those: leave them at the start).

## 6. Constraints

- No new npm or NuGet package. RTK Query for all data; no `useEffect` for fetching (approved exceptions: `conventions.md`).
- TypeScript strict, no `any`. No C# in this run; if any seems needed, STOP. (Standing rules, not triggered: explicit types;
  MediatR and FluentValidation, a validator per endpoint; `.RequireAuthorization("<Policy>")` or an AllowAnonymous row;
  `OwnershipGuard` and a 404 integration test on owned writes and non-public reads.)
- No PII, IPs or addresses in logs; no secrets; no `console.log`; structured logs only.
- `router.tsx` is in the entry chunk: entry at most 304.5 KB.

## 7. After each phase

```bash
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle
pnpm exec playwright test e2e/scroll-restoration.spec.ts e2e/route-splitting.spec.ts e2e/preview-player.spec.ts
```
Never start a phase on a red build. PD65: one rerun for a known flake, then STOP.

## 8. Docs in the same change

`architecture.md` (Decisions Log; add to the D29-SF7 row's subject, don't rewrite the row); `frontend.md` (a short "Back and
scroll position" note, and the built-site suite where testing is described); `conventions.md` (the effect).

## 9. Final self-check

1. Clean build; full Vitest and Playwright; the built-site suite twice; `test:csp`; lint 0 errors; entry within §6;
   `dotnet format SynthCrate.slnx --verify-no-changes` clean with no C# diff.
2. The late-answer test failed before the fix and passes after, both on the dev server and on the built site.
3. `git diff --stat main`: only `frontend/`, `docs/claude/` and `ci.yml`. Nothing from §4.
4. No PII in logs, no `console.log`. "No Help change" stated for both phases, with the reason.

## 10. Deliverables

- Commits as named, plus `docs(claude): D67 decisions, notes and run report`.
- `docs/claude/overnight-prompt-back-position-2026-12-24.md` (this file, moved by Code) and
  `docs/claude/run-report-back-position-2026-12-24.md`: built, the before and after table measured again, deviations, open
  decisions, test counts, CI time added, Help surfaces, known gaps, local verify commands.
- `claude-shared\handoffs\code-instructions-desktop-<date>.md`, a refresh at the top of the newest handoff, `log.md` lines.
- Then run D64 if this merged.
