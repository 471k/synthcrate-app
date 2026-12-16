# Overnight prompt: fix the TrackGenre race and land D56 (D57, 2026-12-16)

**Requester:** Phi, through the status page's Decisions tab, submitted 2026-12-16 13:47: G7 → **PD129** ("fix the flaky
test on the branch, then push and merge on the 7 checks"). Origin: Code's
`claude-shared\handoffs\code-instructions-desktop-2026-12-15b.md` §2.1. Facts read by Desktop from `main` `6bbbc17` and
the local branch `fix/invalid-field-borders-2026-12-15` `11a9a06`, 2026-12-16 14:00 (read-only).
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing pushed.
**GitHub (PD129):** push D56's existing branch with one test commit on top, one PR, merge commit **on the 7 required
checks**, only if every local suite is green and no STOP was hit. Never push to `main` directly, never force-push, never
write a closing keyword followed by `#<number>`. Nothing else on GitHub: Dependabot PRs untouched.
**Deploying: not part of this run.** No production infrastructure; CD stays disabled (`docs/infra/cd.yml.inherited`).

```bash
git status --short          # first. Dirty → `chore: checkpoint before land-invalid-field-borders` commit, never a stash
git checkout fix/invalid-field-borders-2026-12-15
```

## 0. Live-state check (STOP and report if it differs)
```bash
git fetch --prune origin
git rev-parse --short main                                  # 6bbbc17   (one ref per call)
git rev-parse --short origin/main                           # 6bbbc17
git rev-parse --short fix/invalid-field-borders-2026-12-15  # 11a9a06
git merge-base --is-ancestor 6bbbc17 fix/invalid-field-borders-2026-12-15 && echo based-on-main
git ls-remote --heads origin fix/invalid-field-borders-2026-12-15   # empty (never pushed)
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'
                                                            # only Dependabot's; any PR by another author → STOP
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline:** D56's final run on `11a9a06`: unit 2414, integration 672, Vitest 1931 (1930 passed + `TrackGenre.test.tsx:233`
failed), Playwright 348, `test:csp` 16, lint 0 / 7, raw-palette ok, entry 299.7 KB of 325 KB. Don't rerun it before step 1.
Vite 8 allows one dev server per project: stop any running one before Playwright, or set `PLAYWRIGHT_BASE_URL`.

## 1. Decisions
**Made (don't reopen):** PD127 (2026-12-15): red borders on invalid fields, built in D56; PD128 (dormant components'
classes stay; recorded in "Feature switches" on the same branch); **PD129** (2026-12-16): fix the race, then push and
merge; D56-C1 to C4 accepted by Desktop (2026-12-16); PD65 (one red → one full rerun).
**Open (flag, never guess):** none expected. If the fix below doesn't make the test deterministic (§2's repeat run), STOP.

## 2. The test fix (the only code change)

**Today** (`frontend/src/features/tracks/__tests__/TrackGenre.test.tsx`, the same on `6bbbc17` and `11a9a06`):
```ts
  it("says loading, then offers a retry when the list can't be loaded, and says when there are no genres", async () => {
    const user = userEvent.setup();
    let fail = true;
    server.use(http.get(`${API}/catalog/genres`, () => (fail ? new HttpResponse(null, { status: 500 }) : HttpResponse.json(GENRES))));
    renderAt("/creator/tracks/t1");

    expect(await screen.findByText("Loading genres…")).toBeInTheDocument();   // :233
    expect(await screen.findByText("The genres could not be loaded.")).toBeInTheDocument();
    …
```
The race: "Loading genres…" exists only while the mocked 500 is in flight. When MSW answers before `findByText`'s first
check, the error replaces the loading text and `:233` times out (D56: 1 failure in 15 alone on the branch, 0 in 10 on
`main`'s sources; it also failed once in D54).

**Target:** hold the failing answer back until the loading text has been asserted, then release it.
```ts
    let fail = true;
    let releaseError!: () => void;
    const errorGate = new Promise<void>((resolve) => { releaseError = resolve; });
    server.use(http.get(`${API}/catalog/genres`, async () => {
      if (!fail) return HttpResponse.json(GENRES);
      await errorGate;
      return new HttpResponse(null, { status: 500 });
    }));
    renderAt("/creator/tracks/t1");

    expect(await screen.findByText("Loading genres…")).toBeInTheDocument();
    releaseError();
    expect(await screen.findByText("The genres could not be loaded.")).toBeInTheDocument();
```
- The rest of the test is unchanged: same assertions, same order, same retry step and the "no genres" half.
- If the page sends more than one genres request before the assertion (RTK Query refetch), the gate holds them all and
  releases them together; record what you see.
- **Prove it:** run the file alone **30 times** (a shell loop around `pnpm exec vitest run
  src/features/tracks/__tests__/TrackGenre.test.tsx`); all 30 must pass. Any failure → STOP. Record the loop and the result.
- No other test, source file or config changes. Don't add retries or raise timeouts.
- No Help change (test only).
- **Commit:** `test(tracks): hold the genres error until the loading state is seen`

## 3. Records
- Decisions Log: PD129 (carried out) and any D57-Cn.
- Append a short "Landing (D57)" section to D56's run report `docs/claude/run-report-invalid-field-borders-2026-12-15.md`:
  the fix, the 30-run loop, the full suite, the PR and merge. The before/after check isn't redone: the branch's source
  files don't change (only the test); results stay in `handoffs\d56-border-check\`.
- Copy this prompt to `docs/claude/overnight-prompt-land-invalid-field-borders-2026-12-16.md`.
- **Commit:** `docs(ui): D57 records for landing invalid field borders`

## 4. Finish
Full suite, one step after another: build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`,
lint (incl. raw-palette), Vitest, Playwright both projects, `pnpm test:csp`, the entry-chunk budget. Expected: unit 2414,
integration 672, Vitest 1931 all passing, Playwright 348, `test:csp` 16, lint 0 / 7, entry ≤ 325 KB. One red test → PD65
(one full rerun); still red → STOP, push nothing.
Green → self-check, `git push -u origin fix/invalid-field-borders-2026-12-15`, one PR ("Invalid fields show a red border
(PD127) + TrackGenre race fix (PD129)"; body lists D56's four commits and D57's two), the 7 checks, merge commit,
post-merge CI and CodeQL (full SHA for `gh run list --commit`), `git checkout main && git pull --ff-only && git branch -d
fix/invalid-field-borders-2026-12-15`. A new CodeQL alert on the PR → don't merge; report it.

## 5. Do not touch
- Never push, merge or open PRs beyond the GitHub line above; never push `chore/extraction` or commit `c2508a9` (public
  repo); never push to `main` directly. Dependabot PRs untouched.
- CD stays disabled; no deploy, no infrastructure.
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off.
- D56's four commits (no rebase, no amend, no squash); every source file; tokens; the `@layer base` rule; nginx; the CSP.

## 6. Constraints
No new npm or NuGet packages. TypeScript strict, no `any` (the gate is typed `() => void`). Tests only; no source, no
config. Never log PII. No secrets in source. Build and test after each step; never stack a step on a red build.

## 7. Benchmark
Not applicable to a test fix. Testing Library's async utilities (`findBy*`) poll until a timeout; a UI state that may
last less than one polling interval needs the mock to hold it (record the docs page you used, if any).

## 8. Self-check
Clean build; every suite green (or PD65's one rerun green); the 30-run loop green; `dotnet format --verify-no-changes`;
lint 0 errors and raw-palette ok; entry ≤ 325 KB; `git diff --stat 11a9a06` shows only `TrackGenre.test.tsx` and the docs.

**End:** `claude-shared\handoffs\code-instructions-desktop-2026-12-16.md` (result, PR, merge commit, checks, the new
baseline, the 30-run loop, Code decisions, questions for Phi, the README row verbatim, facts for the next §0), one
handoff block, `log.md` lines.

**Commits, in order:** `test(tracks): hold the genres error until the loading state is seen` · `docs(ui): D57 records for
landing invalid field borders`
