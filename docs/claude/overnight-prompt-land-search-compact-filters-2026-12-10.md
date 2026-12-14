# Overnight prompt: land catalog search, nginx logs without IPs or queries, compact Discover filters (D54, 2026-12-10)

**Requester:** Phi, through the status page's Decisions tab, submitted 2026-12-10 13:56: G6 → **PD120**, N26 →
**PD121**, P6 → **PD122** (L4 → PD123 is spec work for Desktop, not this run); N30, submitted 2026-12-11 22:32 →
**PD124**. Origin: Code's
`claude-shared\handoffs\code-instructions-desktop-2026-12-09.md` §2. Facts read by Desktop from `main` `bc7adbe` and
the local branch `feat/catalog-search-2026-12-09` `7eb2447`, 2026-12-10 14:00 (read-only).
**Rev. 2, 2026-12-11 22:45:** A2 widened from search to the whole site (PD124).
**Rev. 3, 2026-12-12 00:10:** A2 also raises the whole server's error log to `crit` (N31 → **PD125**); the search-only
API location is dropped (no longer needed). Live state re-checked: `main` still `bc7adbe`, branch still `7eb2447`, D54
not yet run.
**Mode:** fully autonomous, no user present, **one session, non-stop**. Never stop to ask. A STOP ends **that part**
only: record why, push nothing for it, go on to the next part from the latest `main`.
**GitHub:**
- **Part A (PD120; PD124's nginx change rides in the same PR):** push Part C's existing branch with the A1–A2 commits on top, one PR, merge commit on the 7
  required checks, only if every local suite is green and no STOP hit Part A.
- **Part B (PD119**, "permission on merging … once green" for the remaining audit work, which included P6; PD122 now
  decides how): its own branch, one PR, merge commit on the 7 checks under the same condition.
- **Part C (consultation repo):** one PR, merged when GitHub shows it mergeable (no required checks there).
- Never push to `main` directly, never force-push, never write a closing keyword followed by `#<number>`. Nothing else
  on GitHub (Dependabot #56/#63 untouched; the consultation repo's leftover remote branch `docs/todo-2026-12-09` stays).
- **A new CodeQL alert on a part's PR → don't merge that part**; list the alert and go on.

**Deploying: not part of this run.** No production infrastructure exists, CD stays disabled
(`docs/infra/cd.yml.inherited`). Do not enable CD, create infrastructure or deploy anywhere.

```bash
git status --short          # first. Dirty → `chore: checkpoint before land-search` commit, never a stash
```

## What this run does

| Part | Item | Branch | Permission |
|---|---|---|---|
| A | Land D53 Part C (catalog search): split the slow axe test (A1), nginx logs with no IP or query, site-wide: a path-only access log and the error log at `crit` (A2), records (A3) | `feat/catalog-search-2026-12-09` (exists locally at `7eb2447`) | PD120, PD124, PD125 |
| B | Compact Discover filter bar (P6, B1); one brand mark at 399 px (N27, B2) | `feat/discover-compact-filters-2026-12-10` | PD119, PD122 |
| C | Consultation `TODO.md` §0 state line | `docs/todo-2026-12-10` (consultation repo) | PD119 |

**Not in this run:** N28 (the signed-out header's two-word links wrap at 320 px: needs a design choice), L4 (Desktop
writes the specs first, PD123), C1/L1/L3/N29 (the F12 audio worker and Finance), Q10 (Marketing/Legal), N23/N25/N8
(Phi's own items).

## Decisions

**Already made (don't reopen):**
- PD85 (2026-12-06): MySQL full-text behind one endpoint. Built in D53 Part C (DS1–DS8, D53-C9 to C14).
- **PD120** (2026-12-10): give `account-actions.spec.ts:300` room in the same PR as Part C, then merge on the 7 checks.
- **PD121** (2026-12-10): stop nginx writing the search text to its access log, in the prompt that lands search, as its
  own commit. Scope: the search API (`/api/v1/search`) and the search page (`/search`) only.
- **PD122** (2026-12-10): a compact filter bar that keeps a 3:1 boundary (no faded borders).
- PD65: one red test → one full rerun; still red → STOP that part.
- PD119: merging on green for the remaining audit work; deploying not actionable.

- **PD124** (2026-12-11, N30): **one path-only access-log format for the whole site, no IP.** Extends PD121 from search
  to every request; carried out in A2, in the same PR (PD120's merge on green covers it; PD119 for the rest).

- **PD125** (2026-12-12, N31): **the whole server's error log at `crit`.** nginx's error-line format can't be changed
  and every error-level line names the client address and quotes the request with its query. Accepted cost: nginx's
  one-line reason for a gateway failure (refused, timed out) is gone; the 502/504 still shows in the access log with
  its path and duration, and the API and health check log their side. Carried out in A2, same PR.

**Open:** none for this run.

---

## 0. Before anything (once)

### 0.1 Live-state check (STOP the whole run and report if it differs)
```bash
git status --short                                   # empty (.git/stale-*-desktop-2026-12-07 files may exist: ignore)
git fetch --prune origin
git rev-parse --short main origin/main               # both bc7adbe
git log --oneline -1 origin/main                     # "Merge pull request #73 from 471k/feat/discover-extras-2026-12-09"
git rev-parse --short feat/catalog-search-2026-12-09 # 7eb2447
git merge-base --is-ancestor bc7adbe feat/catalog-search-2026-12-09 && echo based-on-main
git ls-remote --heads origin feat/catalog-search-2026-12-09   # empty (never pushed)
gh pr list --state open                              # only Dependabot #56 and #63
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```

### 0.2 Baselines
- **Part A's baseline is D53 Part C's final run on `7eb2447`:** unit 2414, integration 672, Vitest 1897, Playwright 326,
  `test:csp` 16, lint 0 errors / 7 warnings (raw-palette ok), entry 299.7 KB of 325 KB. Don't rerun it before A1: A1
  exists because one test in it times out on this machine.
- **Part B's baseline** is Part A's final numbers after its merge, or, if A stopped, `bc7adbe`'s: 2385 / 649 / 1885 /
  320 / 15, entry 299.1 KB.
- Full suite = one after another, never side by side: build, unit, integration (Docker), `dotnet format
  --verify-no-changes`, `tsc -b`, lint (incl. the raw-palette guard), Vitest, Playwright both projects
  (`PLAYWRIGHT_PORT=5098`), `pnpm test:csp`, the entry-chunk budget.

### 0.3 Per part
Its own run report `docs/claude/run-report-<slug>-2026-12-10.md`; its own Decisions Log rows; at its end the full suite,
the self-check (§4), push, PR, the 7 checks, merge, post-merge CI and CodeQL (full SHA for `gh run list --commit`),
`git checkout main && git pull --ff-only`, `git branch -d <branch>`.

## 1. Constraints (every part)
No new npm or NuGet packages (flag, don't add). EF Core only; no new migration in this run (Part A carries D53's
`AddCatalogSearchIndexes`, reviewed in D53, unchanged). RTK Query for all data; no `useEffect` for data fetching (the
approved exceptions in `docs/claude/frontend.md` only). TypeScript strict, no `any`. C#: explicit types, no `var` for
non-obvious types; MediatR + FluentValidation, no logic in endpoints, a validator on every endpoint. Every endpoint
`.RequireAuthorization("<Policy>")` or an AllowAnonymous Exceptions row with its mitigation (`architecture.md:282`;
`/api/v1/search` already has its row from D53). `OwnershipGuard` + the 404 integration test on owned writes and
non-public reads (none added here). **Never log PII**: user id and request id only; never emails, names, IPs in clear,
tokens, search text; don't name anything that reaches a log call `…Password…` or `…Email…` (CodeQL reads names). No
secrets in source. Serilog structured logs only; no `console.log`. Tests ship with every change; build and test after
each phase; never stack a phase on a red build. 44 px targets; visibility classes last in `cn()`. **Help sync** in every
phase that changes a user surface, or "No Help change" stated. A wrong password is 422 in this API. Discover's density
guards stay (unfiltered ≥ 10, filtered ≥ 9 at 1280×900).

## 2. Do not touch (every part)
- Never push, merge or open PRs beyond what the GitHub lines above allow; never push `chore/extraction` or commit
  `c2508a9` (the repo is public); never push to `main` directly.
- CD stays disabled; no deploy, no infrastructure, no secret stores.
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment-provider plumbing) stay off.
- nginx outside A2; the CSP headers; `X-Robots-Tag` and the `$robots_tag` map.
- The search query, its ranking and its visibility rules (D53 DS2–DS6, D53-C9 to C12): Part A lands them as built.
- Account confirmation rules (AS3/AS4, PD117), genres' rules (PD110), the home page rails (PD94), filter hints (PD40).
- The phone Filters sheet on Discover (B1 changes the page-md/page-lg grid only); Sort's control (PD97).
- `.env`; local branches `chore/codeql-and-local-redis`, `chore/extraction`.

---

# Part A — land catalog search (PD120, PD121, PD124, PD125) · branch `feat/catalog-search-2026-12-09` (existing)

```bash
git checkout feat/catalog-search-2026-12-09          # 7eb2447, clean tree
```

### A1. Give `account-actions.spec.ts:300` room (PD120)

Current (`frontend/e2e/account-actions.spec.ts:299-338`, on `bc7adbe` and the branch alike):
```ts
// axe on the Account page and each action page, in each state a person sees, at a desktop and a phone width.
test("the Account page and the action pages pass axe at 1280 and 360", async ({ page }) => {
  const server = await accountServer(page);
  await page.setViewportSize({ width: 1280, height: 900 });
  await signInWithGoogle(page);

  for (const width of [1280, 360]) {
    await page.setViewportSize({ width, height: 800 });
    // … /account, then each ACTION_PATHS entry before and after the link, then the delete dialog,
    // then the no-sideways-scroll check: 8 axe runs per width, 16 in one 30 s test
  }
});
```
Target: **one test per width**, same steps, same assertions, same order.
```ts
for (const width of [1280, 360]) {
  test(`the Account page and the action pages pass axe at ${width}`, async ({ page }) => {
    const server = await accountServer(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await signInWithGoogle(page);
    await page.setViewportSize({ width, height: 800 });
    // … the loop body, unchanged
  });
}
```
- Each test starts its own `accountServer` and signs in (the outbox is per test). Keep the per-width labels passed to
  `expectNoAxeViolations`.
- Run each of the two tests **alone, three times**, in both Playwright projects; record the durations. If any run takes
  more than 24 s (80 % of the 30 s timeout), add `test.slow()` as that test's first line and record why. Don't raise the
  global timeout in `playwright.config.ts`.
- Expected Playwright count: **+2** (one test becomes two, in both projects).
- No Help change (test only).
- **Commit:** `test(account): run the account-pages axe check once per width`

### A2. nginx logs with no IP and no query, site-wide (PD121, PD124, PD125)

Today (`frontend/nginx.conf.template`, read on `bc7adbe`; the branch doesn't change it):
- `:33` defines `log_format preview_no_query` (path via `$uri`, no query, no client address) for the email-preview
  location only (`:83-94`, which also sets `error_log … crit`).
- Every other location inherits the image's http-level `access_log … main`. In the official image that format holds
  `$remote_addr` (the IP in clear), `$request` (the request line with its query: search text, filter values, any token
  in a URL), `$http_referer`, `$http_user_agent` and `$http_x_forwarded_for`. Confirm with
  `docker run --rm nginxinc/nginx-unprivileged:1.27-alpine cat /etc/nginx/nginx.conf` and quote it in the run report.
- `location /` serves SPA routes (including `/search`) through `try_files … /index.html`, an internal redirect:
  **`$uri` is `/index.html` by log time**, so the logged path must come from `$request_uri` (the file's own comment at
  `:6-7` says the same for `$robots_tag`).

Target (PD124 extends PD121 from search to every request; PD125 covers the error log):
1. Beside `preview_no_query` (http level, top of the template), with a comment citing PD121 and PD124:
   ```nginx
   # D54 (PD121, PD124): nginx's access log records the path only. No client address (CLAUDE.md: no IP in clear in
   # logs), no query string (search text, filters, tokens), no referrer or user agent. $request_uri, not $uri: SPA
   # routes go through try_files … /index.html, which rewrites $uri before the log line is written.
   map $request_uri $request_path {
       ~^(?<path>[^?]*)  $path;
   }
   log_format path_only '[$time_local] "$request_method $request_path $server_protocol" $status $body_bytes_sent $request_time';
   ```
2. At **server** level, before the first `location`:
   ```nginx
   access_log /var/log/nginx/access.log path_only;
   ```
   This replaces the inherited `main` for every location in the server. The preview location keeps its own
   `access_log … preview_no_query` and stays unchanged (its test, `nginxPreviewLog.test.ts`, must pass untouched).
   No `main` and no `access_log off` anywhere in the template.
3. Also at **server** level, beside the `access_log`, with a comment citing PD125:
   ```nginx
   # D54 (PD125): nginx's error lines always carry "client: <address>" and the request line with its query, and their
   # format can't be changed, so this server logs only crit. A gateway failure still shows in the access log (502/504).
   error_log /var/log/nginx/error.log crit;
   ```
   The preview location keeps its own `error_log … crit` (unchanged; its test pins it). No new search location: the
   server-level lines cover `/api/v1/search` and `/search`. Record in the run report the image's main-level
   `error_log` (in its `nginx.conf`), and in the live check below look for any line naming a client address or a
   request that still reaches nginx's error output; if one does, record it as a question for Phi (don't fix it).

Tests:
- **Vitest** `frontend/scripts/__tests__/nginxAccessLog.test.ts`, on the pattern of `nginxPreviewLog.test.ts` (it reads
  the template; nginx can't run in the test sandbox):
  - the `$request_path` map strips the query: `/search?q=x` → `/search`, `/api/v1/tracks?genre=house&page=2` →
    `/api/v1/tracks`, `/discover` → `/discover` (apply the map's regex in the test);
  - `path_only`'s fields contain `$request_path` and none of `$args`, `$query_string`, `$request_uri`, `$arg_`,
    `$remote_addr`, `$binary_remote_addr`, `$realip_remote_addr`, `$http_x_forwarded_for`, `$http_x_real_ip`,
    `$http_referer`, `$http_user_agent`, nor a bare `$request` (`/\$request(?![_a-z])/`);
  - the server block has exactly one server-level `access_log`, with `path_only`; no line in the template names the
    `main` format; every `access_log` in the template uses `path_only` or `preview_no_query`;
  - the server block has exactly one server-level `error_log`, at `crit`; every `error_log` in the template is at `crit`;
  - `nginxPreviewLog.test.ts` still passes unchanged.
- **Live check** (record commands and output in the run report): `nginx -t` on the rendered template (as in D32's run
  report); then with the stack up, request `/search?q=d54probe`, `/api/v1/search?q=d54probe`,
  `/api/v1/tracks?genre=d54probe` and `/discover`, and show `docker compose logs frontend | grep -c d54probe` → 0, that
  the four lines are path-only, and that no access line contains the client address (`grep -cE
  '([0-9]{1,3}\.){3}[0-9]{1,3}'` over the access lines → 0). If the frontend container can't run locally, record why and
  keep `nginx -t` + Vitest. Then stop the API container, request `/api/v1/tracks?genre=d54probe`, and show a 502 (or
  504) access line with the path only and **no new line** in nginx's error output; start the API again.
- Update the D32 comment above `preview_no_query` only if it now reads wrong; don't merge the two formats (the preview
  test pins its name).
- No Help change (no user surface).
- **Commit:** `fix(infra): nginx logs without IPs or query strings`

### A3. Records
- Copy this prompt to `docs/claude/overnight-prompt-land-search-compact-filters-2026-12-10.md`.
- Decisions Log rows: PD120, PD121, PD124, PD125 (carried out), PD122 (recorded for Part B), and any D54-Cn you take.
- `architecture.md`: no new AllowAnonymous row (D53's row covers `/api/v1/search`); add one sentence to that row's
  mitigation: "nginx logs the path only, no IP or query, errors at crit (PD121, PD124, PD125)".
- Run report `docs/claude/run-report-land-search-2026-12-10.md`: A1 durations, A2 live check, the image's `main`
  format as replaced, the image's main-level `error_log`, the 502 check, the full suite against 0.2.
- **Commit:** `docs(catalog): D54 records for landing search`

### A-finish
Full suite. One red test → PD65 (one full rerun); still red → STOP Part A, push nothing (`:134` failed once in light in
D53: watch it). Green → self-check, `git push -u origin feat/catalog-search-2026-12-09`, one PR ("Catalog search
(PD85) + nginx logs without IPs or queries (PD121, PD124, PD125)", body lists D53 Part C's eight commits and A1–A3), the 7 checks, merge commit, post-
merge CI and CodeQL green, `git checkout main && git pull --ff-only && git branch -d feat/catalog-search-2026-12-09`.

**Benchmark:** keeping user-typed query strings out of edge logs follows OWASP's logging guidance (don't log sensitive
data); record the cheat-sheet section you used. Grouped search results already follow PD85's benchmark (D53).

---

# Part B — compact Discover filters (P6, PD122) and one brand mark at 399 px (N27) · branch `feat/discover-compact-filters-2026-12-10`

```bash
git checkout main && git pull --ff-only && git checkout -b feat/discover-compact-filters-2026-12-10
```

### B1. A compact filter bar that keeps a 3:1 boundary (P6, PD122)

Today (`frontend/src/features/public/components/DiscoverPage.tsx`, `bc7adbe`):
- `FilterSelect` (`:69-110`) renders `<div className="w-full min-w-0 space-y-1">`, a visible `<Label htmlFor={id}
  className="leading-5">` above, then `<SelectTrigger … className={cn("min-h-11", active && "border-primary
  font-medium")}>`, then hint and error lines below.
- The grid (`:274-276`): `mt-3 hidden items-start gap-3 page-md:grid page-md:grid-cols-3 page-lg:mt-4
  page-lg:grid-cols-5`, filled by `filters("discover")`; the phone sheet uses `filters("discover-sheet")`.
- `SelectTrigger` (`shared/components/ui/select.tsx:17`): `h-10 … border border-input bg-background px-3 py-2 text-sm`.
- `--color-input` = `--color-border`, a control boundary by design (`index.css:74-75, 175-176, 265-266, 314-315`; the
  comments record 3.57–4.46:1 against canvas, surface and muted in dark).

Target, **page-md and page-lg grid only** (`prefix === "discover"`); the sheet stays as it is:
- A `compact` prop on `FilterSelect`, true for the grid. Compact:
  - the `<Label>` stays and keeps `htmlFor` (the accessible name) but gets `sr-only`; the label row and `space-y-1`
    go;
  - inside the trigger, before `SelectValue`: `<span aria-hidden="true" className="shrink-0 text-muted-foreground">
    {label}</span>`, then the value (`truncate`, `min-w-0`), so it reads "Genre  All", "Released  Any time";
  - trigger `font-normal`, still `min-h-11`, still `border-input` (no lighter border, no opacity); active keeps
    `border-primary font-medium` and the prefix stays muted;
  - hint and error lines stay below the trigger.
- No change to which filters exist, their order, URL state, chips, or Sort.
- **Measure, then fix the guards' numbers:** `public-page-breakpoints.spec.ts:141-157` asserts list tops ≤ 306
  (unfiltered) and ≤ 374 (filtered) with ≥ 10 / ≥ 9 rows. The label row was about 24 px, so the list should start
  higher. Measure at 1280×900, set each `top` maximum to the new measured value, and rewrite the two comments with the
  new arithmetic (rows above the fold: record whether either count rises).
- **Contrast:** measure the compact trigger's border against the surface behind it in light and dark with
  `scripts/measure-rendered-contrast.ts` and record it; each must be ≥ 3:1 (WCAG 1.4.11). Below 3:1 → STOP Part B.

Tests:
- Vitest (`DiscoverPage.test.tsx`): each grid trigger is still found by `getByRole("combobox", { name: "Genre" })`
  (and the other four); the visible prefix is `aria-hidden`; no visible label row in the grid; the sheet still shows
  visible labels; an active filter still has `data-active="true"`.
- Playwright: the density guards with the new measured tops; axe on `/discover` at 1280 and 768 (grid) in both
  projects; at 1280 the grid's five triggers are each one line high (no wrap) with the longest genre name selected
  (truncated, not wrapped); the phone sheet unchanged at 390.
- **Help:** `helpContent.ts` article `discover-browse` and the manual (`index.html:496`, the Discover list) don't
  describe where the labels sit; re-read both, and if either does, update it in this commit. Tours: if a listener tour
  step points at a filter label, re-point it at the trigger. Otherwise state "No Help change: the filters' names,
  order and behaviour are unchanged".
- **Benchmark:** check two current peer browse pages (Beatport's genre or tracks page, Bandcamp's discover) for how
  their filter controls name the facet (inside the control or above it) and record what you find; no claim from memory.
- **Commit:** `feat(public): compact Discover filter bar`

### B2. One brand mark at 399 px (N27)

Today (`frontend/src/features/public/components/PublicPageHeader.tsx:32, 34`):
```tsx
<Wordmark variant="monogram" className="text-lg leading-none min-[400px]:hidden" />
<Wordmark className="text-sm page-md:text-base max-[399px]:hidden" />
```
In Tailwind v4 `max-[399px]` is `width < 399px` and `min-[400px]` is `width >= 400px`, so from 399 to just under 400
both show (Code, D53 §3.3). Target: `max-[400px]:hidden` on the wordmark (`width < 400px`), so exactly one mark shows
at every width. Update the comment at `:29`.
- Tests: Vitest class assertion; Playwright at 398, 399, 400 and 401 px: exactly one of monogram / wordmark visible.
- No Help change (no behaviour change).
- **Commit:** `fix(public): show one brand mark at 399 px`

### B-finish
Decisions Log rows (PD122 carried out; N27; D54-Cn), run report `docs/claude/run-report-discover-compact-filters-2026-12-10.md`
(B1 measurements: tops, rows, contrast both themes, the benchmark), commit `docs(public): D54 records for the compact
filter bar`. Full suite; PD65; push, PR, 7 checks, merge, post-merge CI and CodeQL, `git branch -d`.

---

# Part C — consultation TODO §0 · repo `SynthCrate\Engineering Consultation` (`471k/synthcrate`), branch `docs/todo-2026-12-10`

Last. `TODO.md` working copy uses CRLF; keep it. Update the §0 state line: app `main` = the merge commit of the last
part merged tonight, last merged PR number, PD1–PD125; catalog search landed or not. One PR, merge
commit when mergeable; `git branch -d` locally.

---

## 3. "Do not build blind" (specified elsewhere or waiting, not built here)
N28 (header links at 320 px: shorten, nowrap or a menu — a design choice); L4's follow/save, version name, queue and playlists (Desktop specs first, PD123); previews, player,
BPM/key, length filter (F12, Finance).

## 4. Self-check (each part, before pushing)
Clean build; every suite green (or PD65's one rerun green); `dotnet format --verify-no-changes`; lint 0 errors and the
raw-palette guard ok; entry chunk within 325 KB; `git diff --stat origin/main` shows nothing from §2's list; no new log
call carries PII or search text; Help updated or "No Help change" stated per phase; Decisions Log rows written; the run
report has the local verify commands.

## 5. End of the night (once)
- `claude-shared\handoffs\code-instructions-desktop-2026-12-10.md`: per part (merged / stopped and why), PRs, merge
  commits, checks, the new baseline, CodeQL alerts (should be 0), A1 durations, A2's live check, B1's measurements,
  Code decisions, questions for Phi, README rows verbatim, facts for the next prompt's §0.
- One refreshed handoff block (newest on top of `handoffs\handoff-2026-11-30.md`), `log.md` lines (append only).
- **Time:** if the session is about to end mid-part, stop at the end of the current phase with its commit made, don't
  push that part, and write the end-of-night records saying where it stopped.

**Commit messages, in order:**
`test(account): run the account-pages axe check once per width` · `fix(infra): nginx logs without IPs or query strings` · `docs(catalog): D54 records for landing search` · `feat(public): compact Discover filter bar` ·
`fix(public): show one brand mark at 399 px` · `docs(public): D54 records for the compact filter bar` · (consultation)
`docs: TODO state after D54`
