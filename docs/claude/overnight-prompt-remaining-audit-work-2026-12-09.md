# Overnight prompt: the rest of the Discover audit work (D53, 2026-12-09)

**Requester:** Phi, 2026-12-09 13:24 (chat): "give instructions for code to implement the rest of everything not
started, waiting, or blocked. You have my permission on merging and deploying once green. Make it run non stop
autonomously." → **PD119**. Source of the work list: the Discover audit status page (artifact `dd4d4c84`), every item
not done. Facts read by Desktop from `main` `ce793a8`, 2026-12-09 13:30.
**Mode:** fully autonomous, no user present, **one session, non-stop**. Never stop to ask. A STOP ends **that part**
only: record why, push nothing for it, and go on to the next part from the latest `main`.
**GitHub (PD119):** each part on its own branch, one PR, merge commit **on the 7 required checks**, only if every local
suite is green and no STOP hit that part. Never push to `main` directly, never force-push, never write a closing
keyword followed by `#<number>`. Nothing else on GitHub (Dependabot #56/#63 untouched).
**Deploying: not part of this run.** No production infrastructure exists, CD stays disabled
(`docs/infra/cd.yml.inherited`), and production secrets (e.g. `AccountActionLink__Key`) aren't set. Do not enable CD,
create infrastructure or deploy anywhere.

## What this run builds, and what it leaves (Desktop's triage of the status page)

| Item | In this run | Why / where |
|---|---|---|
| N24 account follow-ups (5) | **Part A** | specified by Code's D51/D52 notes |
| L5 release-date filter | **Part B** | data exists; the **length** filter waits for durations (F12 audio worker: every `DurationMs` is null) |
| L6 generated cover placeholders | **Part B** | — |
| P4 wordmark size | **Part B** | — |
| L7 accent rules and a raw-palette guard | **Part B** | no new package: a script |
| C2 catalog search (PD85) | **Part C** | fully specified below |
| Consultation TODO lines | **Part D** | owed since D47 |
| C1 preview rendition, L1 player | not built | PD84: nothing ships before Finance approves the audio budget; needs the F12 worker (a deferred launch decision) |
| L3 BPM and key | not built | PD87: detected by the F12 worker |
| L4 follow, save, queue, playlists, mix names | not built | not decided; each needs a spec (queue also needs the player) |
| P6 lighter filter controls | not built | a lighter border would drop below WCAG 1.4.11's 3:1 for input boundaries (today 4.46:1); needs a design decision |
| Q10 About, AI policy, report links | not built | need Marketing's and Legal's pages |
| N8, N23, N25 | not built | Phi's manual checks and production secrets |

---

## 0. Before anything (once, at the start)

### 0.1 Live-state check (STOP the whole run and report if it differs)
```bash
git status --short                                   # empty (.git/stale-*-desktop-2026-12-07 files may exist: ignore)
git fetch --prune origin
git rev-parse --short main origin/main               # both ce793a8
git log --oneline -1 origin/main                     # "Merge pull request #71 from 471k/feat/account-actions-2026-12-07"
gh pr list --state open                              # only Dependabot #56 and #63
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```

### 0.2 Baseline (on `ce793a8`)
Full suite, one after another (never side by side): build, unit, integration (Docker), `dotnet format
--verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`), `pnpm test:csp`, the
entry-chunk budget. Expected: 2361 / 632 / 1857 / 318 / 15, lint 0 errors / 7 warnings, entry 298.7 KB of 325 KB.
One red test → PD65 (one full rerun). Still red → STOP the whole run.

### 0.3 Per part
Each part: `git checkout main && git pull --ff-only && git checkout -b <branch>`; its own baseline is the previous
part's final numbers (or 0.2's); its own run report `docs/claude/run-report-<slug>-2026-12-09.md`; its own Decisions
Log rows; at its end the full suite, the self-check, push, PR, the 7 checks, merge, post-merge CI and CodeQL (full SHA
for `gh run list --commit`), `git checkout main && git pull --ff-only`, `git branch -d`. **A new CodeQL alert on a
part's PR → don't merge that part**; list the alert and go on.

## 1. Constraints (every part)
No new npm or NuGet packages (flag, don't add). EF Core only; a migration only where a part says so, reviewed SQL. RTK
Query for all data; no `useEffect` for data fetching. TypeScript strict, no `any`. C#: explicit types, no `var` for
non-obvious types; MediatR + FluentValidation, no logic in endpoints, **a validator on every endpoint**. Every endpoint
`.RequireAuthorization("<Policy>")`, or an **AllowAnonymous Exceptions row** with its mitigation in the same change
(`docs/claude/architecture.md:282`). `OwnershipGuard` and the 404 integration test on owned writes and non-public reads.
No `IgnoreQueryFilters()` without an admin check or an approved row. **Never log PII**: user id and request id only;
never emails, names, IPs in clear, tokens, search text; **don't name anything that reaches a log call `…Password…` or
`…Email…`** (CodeQL reads names). No secrets in source. Serilog structured logs only; no `console.log`. Tests ship with
every change; build and test after each phase; never stack a phase on a red build. 44/46 px targets; visibility classes
last in `cn()`; spacing numbers are CSS box distances. **Help sync in every phase that changes a user surface**
(`helpContent.ts`, `frontend/public/user-manual/index.html`, tours), or "No Help change" stated. A wrong password is
**422**, not 401, in this API and its mocks. Density guards on Discover stay (unfiltered ≥ 10, filtered ≥ 9 at 1280×900).

## 2. Do not touch (every part)
The audio worker, previews, the player, BPM/key (F12, PD84, PD87); CD, infrastructure, deployment; nginx and the CSP
header (Part C may only confirm `test:csp` covers new pages); genres' rules (D50, PD110); the account confirmation rules
(AS3/AS4, PD117) except what Part A says; the home page rails (PD94); filter hints (PD40); dormant modules (Billing and
Subscriptions, PromoCodes, Referrals, payment plumbing) stay off; `chore/extraction`, commit `c2508a9`; `main` directly.

---

# Part A — account hardening follow-ups (N24) · branch `fix/account-hardening-2026-12-09`

Source: `code-instructions-desktop-2026-12-07d.md` §3 (five items). Auth work: anything you can't build exactly as
written is a STOP for this part.

| # | Change | Where (re-read on the branch) |
|---|---|---|
| A1 | After a successful **Set a password**, send a notice email to the account's address: "A password was added to your SynthCrate account. If this wasn't you, contact us." No link with a token, no password. Through the existing transactional mail path and renderer; failure to send is logged (user id) and doesn't undo the password. | `SetPasswordCommand.cs`, `IEmailRenderer` |
| A2 | An **invalid ID token** at OAuth sign-in or sign-up answers the generic 422 (`OAuthLoginHandler.GenericFailureMessage` or sign-up's equivalent), not 500: catch the validator's `InvalidOperationException` in both handlers. | `OAuthLoginCommand.cs`, `RegisterOAuthUserCommand.cs` |
| A3 | Sign-in and sign-up pages show the server's 422 sentence for refused provider sign-ins (D51-C1, D51-C2) instead of one fixed "Sign-in failed. Please try again."; keep the fixed sentence for network errors and 5xx. | `LoginPage.tsx`, the sign-up pages using `OAuthButtons` |
| A4 | **Password accounts' confirmations** (wrong password on delete account, change email, change password) count toward the same per-account lockout as AS10 (5 failures in 15 minutes → 15-minute lockout, 429 `TOO_MANY_ATTEMPTS` with `Retry-After`); a correct password clears the count. Add the `auth` rate limiter to `POST /api/v1/auth/change-email`. Ordinary sign-in is **not** changed (its own limiter stays as it is). | `ReauthProofService`, the three handlers, `AuthEndpoints.cs:25` |
| A5 | `LoginPage.test.tsx` mocks a wrong password as 422 (the API's answer), not 401. | `LoginPage.test.tsx` |

**Tests:** integration (A1 mail sent once with no token and no password in it, A2 422 for a malformed token on both
endpoints, A4 lockout after 5 wrong passwords on each action and reset on success, change-email rate-limited; logs
carry no email or token); Vitest (A3 shows the server sentence; A5).
**Help (definition of done):** `account-change-password` (Set a password): "We'll email you to say a password was
added."; FAQ entry on being locked out after too many attempts ("wait 15 minutes"); manual the same; tours: none.
**Benchmark:** a notice to the account's address after a security change is common practice (check one or two
providers' help pages and record what you find); lockouts after repeated failed confirmations follow OWASP's
authentication guidance.
**Commits:** one per item group, scope `account`/`auth` (e.g. `fix(auth): answer 422 for an invalid provider token`).
Decisions Log rows: PD119 (Phi), the A1–A5 rules as Desktop spec (DH1–DH5).

---

# Part B — Discover and design follow-ups (L5, L6, P4, L7) · branch `feat/discover-extras-2026-12-09`

### B1. Release-date filter (L5)
- Browse list query gains `released` = `7d` | `30d` | `365d` (anything else → 422 via the validator, like
  `classification`); filters visible tracks by `PublishedAt >= now - period` (UTC, `TimeProvider`).
- Discover: a fifth filter "Released" (Any time / Past week / Past month / Past year), URL state, chip ("Released: Past
  week"), in the filter grid at every width and in the phone sheet; the page-lg grid becomes five columns of filters
  (Sort stays in the list header, PD97). Re-measure density (guards stay ≥ 10 / ≥ 9); if a guard fails, STOP this
  phase only.
- Tests: validator, integration (window boundaries with a fake clock), Vitest (URL, chip), Playwright (layout at 800,
  1100, 1280; density; axe with the filter set).
- Help: `discover-browse` names the Released filter; manual; tours: the listener tour's Discover step lists it.
- Length filter: not built (every duration is null until F12); record it in the run report.

### B2. Generated cover placeholders (L6)
- `CoverArt`'s placeholder (today `Disc3` on `bg-muted`) becomes a deterministic two-colour gradient picked from a fixed
  set of 8 token pairs (defined in the theme with dark variants) by a stable hash of the release id (or track id where
  no release), with the `Disc3` icon kept at reduced opacity. Decorative: `aria-hidden`; the image's `alt` logic for
  real covers unchanged. No canvas, no images generated.
- Tests: Vitest (same id → same pair; different ids spread; dark theme classes); Playwright screenshot-free checks (the
  placeholder renders, no layout shift); axe.
- Help: no Help change (visual only); state it.

### B3. Wordmark size (P4)
- The public header's wordmark one step larger from `page-md` (today about 16 px against the 24 px page title): pick
  the next step of the type scale, keep the header at 57 px, the 44 px link targets and the fold threshold
  (`HEADER_FOLD_BELOW_REM.public` = 20 rem; re-measure at 390 px / 200 % like D26 and adjust only if the check fails).
- Tests: Playwright header checks at 320 / 360 / 390 (200 %) / 1280 still pass; Vitest class check.
- Help: no Help change.

### B4. Accent rules and a raw-palette guard (L7)
- `frontend.md`: an "Accent" section naming the primary token's jobs (active filter, active nav indicator, the future
  play control, focus ring) and that features use theme tokens, never raw palette classes.
- `frontend/scripts/check-raw-palette.mjs` (Node, no package): fails when `src/features/**` or `src/layouts/**` uses a
  raw Tailwind palette class (`(bg|text|border|ring|fill|stroke|from|via|to|outline|divide|placeholder)-(slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose)-(50|[1-9]00|950)`,
  with optional `/opacity`). Run it from `pnpm lint` (or a `lint:palette` script the Guardrails CI job already calls:
  record which). Existing uses: migrate to tokens where the token is obvious; list the rest in
  `frontend/scripts/raw-palette-allowlist.json` (file + class + reason) so the guard passes today and only new uses
  fail. Record the counts (migrated / allowlisted).
- Tests: a Vitest or node test for the script (a raw class fails, a token passes, an allowlisted line passes).
- Help: no Help change.

**Commits:** one per phase, scopes `public`, `tracks`, `ui`. Decisions Log rows for the choices made (DX1–DX4).

---

# Part C — catalog search (C2, PD85) · branch `feat/catalog-search-2026-12-09`

PD85: MySQL full-text first, behind one search endpoint; engine swappable later. Facts (`ce793a8`): provider
`Microting.EntityFrameworkCore.MySql` 10.0.14 (Pomelo fork; Pomelo's full-text APIs `HasFullTextIndex` and
`EF.Functions.Match` are expected to exist: check, and STOP this part if not); `CatalogVisibility.WherePubliclyVisible`
for `Track`, `Release`, `Artist` (`Application/Catalog/CatalogVisibility.cs:19-36`); the public creator name is
`PublicTrackMapping.CreatorName(a)` = first + last name (`Application/Tracks/ProvenanceQueries.cs`); the `public-read`
limiter (120/min, Redis, IP-keyed; `API/Extensions/RateLimitingExtensions.cs:58`).

### C-Decisions (Desktop spec, record as DS1–DS8)
| ID | Decision |
|---|---|
| DS1 | **Endpoint** `GET /api/v1/search?q=&type=all\|tracks\|releases\|creators&page=` — `AllowAnonymous`, `public-read` limiter; **AllowAnonymous Exceptions row** (read-only, public data only, rate-limited, query never logged or stored). Validator: `q` trimmed, 2–100 chars; `type` in the set (default `all`); `page` 1–10 (no deep paging). |
| DS2 | **Index** (one migration `AddCatalogSearchIndexes`): FULLTEXT on `tracks(title)`, `releases(title)`, `artists(first_name, last_name)`. Never `artists.email` or any other column. |
| DS3 | **Matching:** split `q` on whitespace; strip MySQL boolean operators and quotes (`+ - < > ( ) ~ * " @`); terms of ≥ 3 characters become `term*` in BOOLEAN MODE (all terms required: `+term*`). If no term has ≥ 3 characters, fall back to a prefix `LIKE 'q%'` (parameterised, `%`/`_` escaped) on the same columns. Tracks also match when their genre, sub-genre or generator **name** starts with a term (LIKE prefix on those small tables), ranked after title and creator matches. |
| DS4 | **Visibility:** every result passes its `WherePubliclyVisible`; creators also need a slug. A hidden, taken-down, soft-deleted or suspended item never appears, in any group or count. |
| DS5 | **Response:** `all` → three groups (tracks, releases, creators), up to 5 items each, with a count per group capped at 50 ("50+"); a single `type` → up to 20 items per page and `hasMore`. Track items reuse the catalog row shape (`PublicCatalogTrack`, so `TrackRow` renders them); releases: id, title, slug, creator name and slug, cover URL; creators: name, slug, public photo URL. |
| DS6 | **Ranking:** full-text relevance (title before creator before genre/generator), then newest `PublishedAt`. |
| DS7 | **Privacy and logs:** the query text is never logged, cached under its own text in logs, or stored; request logs record the path without the query string for this endpoint (as D32 did for preview tokens), or confirm they already drop query strings. |
| DS8 | **UI:** from `page-lg` the public header has a compact search input (label "Search", submit → `/search?q=`); below `page-lg` a 44 px search icon link (`aria-label="Search"`) to `/search`. `/search`: input (autofocus when empty), tabs All / Tracks / Releases / Creators (URL `type`), grouped results (tracks via `TrackList`/`TrackRow`), "View all" per group, pagination for one type, loading skeleton, empty ("No results for …"), error with retry, the 2-character hint; `noindex,follow`; URL state `?q=&type=&page=`. Re-check the header fold (D26 method) and the signed-in header. |

### C-Phases
1. **C1 migration + query** (DS2, DS3, DS4, DS6): migration reviewed (FULLTEXT DDL only), handler, validator.
   Integration tests: prefix and multi-term matching; operator characters can't break the query (injection cases);
   short-query fallback; genre/generator name matches; **leakage:** hidden, taken-down, soft-deleted tracks and
   releases, suspended and soft-deleted creators never appear (and aren't counted); rate limit 429; validator 422s;
   a log capture shows no query text.
2. **C2 endpoint + contract** (DS1, DS5, DS7): AllowAnonymous row; `backend.md`.
3. **C3 UI** (DS8): header input/icon, `/search` page, RTK Query `searchCatalog`. Vitest (states, URL, tabs); Playwright
   (search from the header at 1280 and 390, results, tabs, empty and error states, header fold at 390 / 200 % still
   passes); axe on `/search`; `pnpm test:csp` covers `/search`.
**Help (definition of done):** new article `catalog-search` (what's searched: track and release titles, creator names,
genre and AI-tool names; prefix matching; at least 2 characters); `discover-browse` and `catalog-home` link to it;
manual `#catalog-search`; listener tour: a step on the header search (`data-tour="public-search"`).
**Benchmark:** Beatport's results page groups Artists, Releases and Tracks with "View all" each (ui-reference §12);
Suno's Explore search covers songs, playlists, creators and genres.
**Commits:** `feat(catalog): full-text search indexes and query`, `feat(catalog): public search endpoint`,
`feat(public): search in the header and a results page`. Decisions Log: PD85 carried out, DS1–DS8.

---

# Part D — consultation TODO lines · repo `SynthCrate\Engineering Consultation` (`471k/synthcrate`), branch `docs/todo-2026-12-09`

Last, after A–C. `TODO.md` working copy uses CRLF; keep it.
1. Tick the Clock sweep item: "first green scheduled sweep on `main`: 2026-12-06, run 47646506239" (owed since D47,
   PD83).
2. The §0 state line: app `main` = the merge commit of the last part merged tonight, last merged PR number, PD1–PD119;
   note what tonight merged (A/B/C) and what didn't.
3. One PR, merged with a merge commit (PD119; the consultation repo has no required checks: merge when GitHub shows it
   mergeable). Delete the local branch with `-d`.

---

## End of the night (once)
- `claude-shared\handoffs\code-instructions-desktop-2026-12-09.md`: per part (merged / stopped and why), PRs, merge
  commits, checks, new baseline, CodeQL alerts (should be 0), Code decisions, questions for Phi, README rows verbatim,
  facts for the next prompt's §0. Plus each part's `code-report-…` if you prefer separate reports (name them in the
  instructions file).
- One refreshed handoff block, `log.md` lines. Copy this prompt to `docs/claude/overnight-prompt-remaining-audit-work-2026-12-09.md`
  in the first part's records commit.
- **Time:** if the session is about to end mid-part, stop at the end of the current phase with its commit made, don't
  push that part, and write the end-of-night records saying where it stopped.
