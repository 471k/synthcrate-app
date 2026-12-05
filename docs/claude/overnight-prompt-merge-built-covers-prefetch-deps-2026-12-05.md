# Prompt: merge the built branches, then taken-down edits, prefetch and Dependabot triage (D45, 2026-12-05)

**Requester:** Phi · **Origin:** form sheet `2026-12-05f`, submission `j8gk7u6g9cvz7mjhhv02`, 15:03 (Paris): PD75 (a) lock
every change on a taken-down release; PD76 (a) push and merge each branch on green; PD77 (a) prefetch the public pages
when idle; PD78 (a) Dependabot triage after the merges. All four are in `desktop-decisions-2026-11-30.md`. Facts from
`code-instructions-desktop-2026-12-05c.md` and live git read by Desktop at 15:00–15:05. · **Mode:** fully autonomous, no
user present. Never stop to ask; a STOP ends that part and is reported; later parts that don't depend on it go on.
**GitHub (PD76 a):** the branches named here only, in this order, each one PR merged when the **7** required checks pass
(app) or after opening (consultation, no checks), merge commit; each next app branch starts from the updated `main`. No
direct push to `main`, no force-push, no `--admin`, no empty commits, no closing keyword followed by `#<number>`. No
checks within 10 minutes → close and reopen the PR once. Poll `gh run list --commit <full sha>`; allow 30 minutes for
post-merge CI. PR bodies end with your session's attribution lines. Dependabot PRs: Part E's rules only; never close one,
never comment on one.
**Test rule (PD65):** a test outside the change that fails once → rerun the affected suites in full once; push only if
that run is entirely green; record both failures. A test that fails on every run: compare with a `main` worktree before
calling it a flake (D43). `e2e/scroll-restoration.spec.ts` may be rerun alone once. Local Playwright with
`PLAYWRIGHT_PORT=5180`; stop the run-skill Vite (5099) first.
**LF rule:** `claude-shared` files stay LF (`printf '%s\n' … >> log.md`; Python rewrites with `newline=""`; CR bytes counted
with Python). The consultation `TODO.md` stays CRLF.

## 0. Live-state check (STOP and report if a line differs)
```bash
# app
git status --short                                                   # empty
git branch --show-current                                            # feat/route-splitting-2026-12-05
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main        # bb169c6 twice
git rev-parse --short docs/ddex-followups-2026-12-05                 # ca1bb87
git rev-parse --short feat/route-splitting-2026-12-05                # b3cce54
git ls-remote --heads origin docs/ddex-followups-2026-12-05 feat/route-splitting-2026-12-05   # nothing
gh pr list --state open --json number,author                         # #55, #56 (dependabot) only
# consultation
cd "Engineering Consultation"; git status --short                    # empty
git rev-parse --short main; git rev-parse --short origin/main        # 68c6321 twice (one ref per call)
git rev-parse --short docs/todo-reconcile-2026-12-05                 # ffb20d9
```
Baseline on `bb169c6`: unit 2067, integration 490, Vitest 1649, Playwright 240, `test:csp` 14, lint 0/7.

## Part A. `docs/ddex-followups-2026-12-05` (built, docs only)
Push as is; PR `docs(specs): DDEX mapping v1.1 and the D42 records`; body: DX1, the D42 run report and prompt copy,
"Docs only, no Help change". Merge on green; `git checkout main && git pull --ff-only`; then
`git branch -d docs/preview-check-2026-12-05` (PD74, now merged).

## Part B. `feat/route-splitting-2026-12-05` (built)
`git checkout feat/route-splitting-2026-12-05 && git merge main` (not rebase: the branch is unpushed but merging keeps the
recorded commit ids). Expected conflict: one append in `docs/claude/architecture.md`'s Decisions Log (DX1 vs PW1–PW4):
keep both, date order, DX1 first. Any other conflict: STOP Part B and report. Full suite (build, unit, integration,
format, `tsc -b`, lint, Vitest, Playwright both projects, `pnpm test:csp`, `pnpm build && pnpm check:bundle`). Expected:
2067 / 490 / 1680 / 246 / 14, lint 0/7, bundle ≈294 KB of 325. Push; PR `perf(app): route-level code splitting and a
bundle budget`; body: D43's B1/B3 table, PW1–PW4, "no Help change"; note the new CI step "Entry chunk within its budget
(PW3)" and confirm it ran green on the PR. Merge on green; pull.

## Part C. Consultation `docs/todo-reconcile-2026-12-05` (built)
If app `main` moved since `bb169c6` (it will have after A and B), refresh only the §0 state line (app `main` sha, last
PR number, open PRs) and add one line under "Done 2026-11-29 to 2026-12-05" for each new app PR; amend nothing else.
Commit `docs(todo): refresh the state line after the 2026-12-05 merges` if anything changed; CR bytes = line count before
and after. Push; PR `docs(todo): reconcile with 2026-12-05` in `471k/synthcrate`; no required checks → merge; pull.

## Part D. Taken-down edits (PD75 a) — branch `fix/taken-down-release-edits-2026-12-05` from the updated `main`
**Rule (PD75 a, Phi 2026-12-05):** while a release is `TakenDown`, its owner can't change it or its tracks; admins pass;
the lock lifts when the status changes (an upheld appeal or an admin restore). Desktop's reading, to record as such in
the Decisions Log row and the report so Phi can object: the same lock applies to a track that is itself `TakenDown` on a
non-taken-down release (the card's "even a taken-down track").
**Refused (409 `ConflictException`, one shared message constant, e.g. "This release was taken down by moderation, so it
can't be changed. You can appeal the decision from Moderation notices."; copy is a placeholder for Marketing):**

| Command (on `bb169c6`) | Where | Condition |
|---|---|---|
| `UpdateRelease` (rename) | `Catalog/Commands/CreatorCatalogCommands.cs:50-61` | release `TakenDown` |
| start / complete cover upload, remove cover | `Catalog/Covers/ReleaseCoverCommands.cs:34-46, 83-95, 146-156` | release `TakenDown` (removal locked too: PD75 a, not b) |
| `CreateTrack` (add a track to the release) | `CreatorCatalogCommands.cs:80-…` | the target release `TakenDown` |
| `UpdateTrack` (title, genre) | `CreatorCatalogCommands.cs:127-139` | track `TakenDown` or its release `TakenDown` |
| `SaveTrackProvenance` | `Tracks/Commands/ProvenanceCommands.cs:34-…` | same |
| `PublishTrack` | `ProvenanceCommands.cs:149-168` | same |
| audio upload start/complete | find them (the run report's inventory lists "refused unless `Uploaded` or `Failed`") | same; keep today's status rule, add this one in front |

One helper, e.g. `CatalogModerationLock.EnsureNotTakenDown(Release release, Track? track, ICurrentUser user)` next to
`CatalogOwnershipGuard`, called **after** the ownership guard (another user still gets 404) and the suspension check,
**before** any storage call or state change (no orphan staging object, no partial write). Admin passes (`user.Role ==
"admin"`). Replace the comment at `ReleaseCoverCommands.cs:18-20`. Leave alone: hide (already refused), delete (DL2 409),
moderation and appeal handlers, admin endpoints.
**Frontend:** creator release and track views of a taken-down release (or a taken-down track) show title, cover, tracks
and provenance read-only, with the notice and a link to Moderation notices; edit controls, cover editor, "add track",
"publish" and upload aren't rendered. A 409 reached anyway shows its message (existing error path). Loading, error and
empty states unchanged.
**Tests:** integration per command: owner + taken-down → 409 and nothing changed (titles, `CoverObjectKey`, track count,
provenance row, status; no staging object); admin → allowed; another user → 404 (existing tests stay green); a
creator-hidden release stays editable; after an upheld appeal the owner can edit again; a taken-down track on a published
release is locked, its sibling tracks aren't. Vitest: the read-only views with the notice and link, controls absent.
**Help (definition of done):** `helpContent.ts` articles `creator-release-cover` and
`creator-moderation-notices-and-appeals`, plus the track-editing and provenance articles (find their ids): one sentence
that a taken-down release or track can't be changed until the decision is reversed on appeal; the same in
`frontend/public/user-manual/index.html`; tours in `frontend/src/features/help/tours/`: update any step on editing,
covers, provenance or publishing, or state that none applies. Decisions Log row **PD75** (rule, commands, 409, admin
passes, the taken-down-track reading) and mark the 2026-12-01 cover row "superseded by PD75". Benchmark note in the
report: distributors lock artwork once delivered (CD Baby); B2B moderation keeps the decided item unchanged until review.
Commits: `fix(catalog): lock a taken-down release and its tracks against owner edits (PD75)`, `feat(tracks): read-only
views for taken-down work`, `docs(help): taken-down work can't be edited`, records. Full suite; PR `fix(catalog):
taken-down releases and tracks can't be edited by their owner`. Merge on green; pull.

## Part E. Prefetch the public pages when idle (PD77 a) — branch `feat/route-prefetch-2026-12-05` from the updated `main`
After Part B is on `main`. Today (PW1) each route's `lazy` holds its own inline `import()` (e.g. `router.tsx:129`
`lazy: publicPage(() => import("@/features/auth/components/LoginPage").then(...))`). Move the import functions of the
public catalog pages (home, Discover, charts, track, release, creator, genre) into one exported map used by both the
routes and the prefetch, so both hit the same chunk. After the first page has rendered, on `requestIdleCallback` (fallback
`setTimeout(…, 2000)`), call those imports once, one at a time; skip entirely when `navigator.connection?.saveData` is true
or `effectiveType` is `slow-2g` or `2g`; never on admin or creator routes; failures are ignored (the route still loads on
demand; the PW2 guard stays as is). Measure again with D43's script: the navigation timings to Discover and Charts
(D43: +250–390 ms) and first-load DCL/LCP for `/` and a track page (must not get worse beyond noise); bytes prefetched.
The PW3 budget is unchanged (the entry chunk must not grow beyond the map). Tests: Vitest for the prefetch (runs once,
idle-scheduled, skips on save-data and 2g, swallows failures); router tests still green; Playwright suite green. Help:
**no Help change**. Decisions Log row **PD77** (what's prefetched, when, the skips, the numbers). Commit `perf(app):
prefetch the public pages when the browser is idle (PD77)`, records. Full suite; PR `perf(app): idle prefetch of public
pages`. Merge on green; pull.

## Part F. Dependabot #55 and #56 (PD78 a) — after Parts A–E
For each PR: list every update with from → to and patch/minor/major; read each changelog or release notes for breaking
changes, security fixes and anything touching the app's usage (record a one-line summary each; no copying). Then:
- **No major and no breaking note:** bring it up to date with `gh pr update-branch <n>` (no comment), wait for the 7
  checks, merge on green.
- **Any major or breaking note:** don't merge that PR. Open `chore/deps-safe-2026-12-05` from `main` with only the safe
  updates (pnpm / dotnet commands, lockfiles regenerated with the repo's pinned tool versions), full suite, PR, merge on
  green. Leave the Dependabot PR open, untouched, and list the held updates with the reason in the report for Desktop.
- `package.json` conflicts with PW3's `check:bundle` script line: keep both.
Help: **no Help change** unless an update changes something users see (then STOP that update and report).

## Do not touch
Moderation actions, appeals, strikes, grounds; detection and the label rule; Discover's layout and density tests; `sw.js`
(if it must change, bump `CACHE_NAME` and say why); the Clock sweep workflow (its fix is a separate spec);
`chore/extraction`, `chore/codeql-and-local-redis`, commit `c2508a9` (the repo is public); CD stays disabled; dormant
modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off. Constraints: no new packages
beyond Part F's version bumps; RTK Query for data, no `useEffect` for fetching; TypeScript strict, no `any`; explicit C#
types, no `var` for non-obvious types; MediatR + FluentValidation, no logic in endpoints; `.RequireAuthorization` on
every endpoint; OwnershipGuard + 404 tests on owned writes; no PII in logs; no IPs in clear; no secrets; Serilog only;
tests ship with every change.

## Self-check per branch
Clean build; suites green (or PD65 applied, both failures recorded); `dotnet format --verify-no-changes`; only the files
the part names changed (`git diff --stat main`); Help updated where the part says so; no do-not-touch drift.

## Close
Run report `docs/claude/run-report-merge-built-covers-prefetch-deps-2026-12-05.md` (on Part D's or E's branch; the PR
numbers and merge commits of later parts go in the code report), prompt copy
`docs/claude/overnight-prompt-merge-built-covers-prefetch-deps-2026-12-05.md`.
`claude-shared\handoffs\code-report-merge-built-covers-prefetch-deps-2026-12-05.md`: per part the PR number, merge commit,
checks, post-merge CI; the PD77 numbers; the Part F table (merged / held, reasons); new baseline; merged branches left for
a later `-d`; README row verbatim. Handoff refresh; LF log lines.
