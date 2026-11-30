# Overnight master prompt: msw 3 migration (2026-11-29)

**Requester:** Phi · **Origin:** the Dependabot triage (D2), PR #5 (`msw` 2.15.0 → 3.0.7, verdict "merge with
changes", medium risk): `docs/claude/dependabot-triage-2026-11-29.md` §1 and §4 #5, and the throwaway proxy fix in
`docs/claude/run-report-dependabot-triage-2026-11-29.md`, both on `docs/dependabot-triage-2026-11-29`. Phi asked for
PR #5's bump plus the rename and the proxy fix (chat 2026-11-29 23:45). Facts re-read by Desktop from `main`
`8b5d0de` at 23:50.
**Mode:** fully autonomous, no user present. Never stop to ask. STOP only where a rule says so.
**This run applies the bump on a local branch. It does not merge, approve, comment on or close PR #5 on GitHub.**
**Assumed (decided, don't reopen):** global catalog + ownership guards (Decisions Log 2026-11-24). Not touched here.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git rev-parse --short main                                   # 8b5d0de
git rev-list --count origin/main..main                       # 30
git rev-parse --short chore/small-fixes-2026-11-29           # a696816
git rev-parse --short docs/dependabot-triage-2026-11-29      # 3339864
git ls-remote origin refs/pull/5/head                        # eb843ee… (PR #5 still open at that head)
git status --short                                           # empty
```
From the handoff refreshed 23:20. If PR #5's head moved (Dependabot rebased or bumped to a newer 3.x), use the version
in the new head and note it. If PR #5 is closed, record it and still do the migration at `^3.0.7`. A
`fix/wcag-label-in-name-2026-11-29` branch may exist; it's independent.

### 0.2 Git: stacked on the small-fixes branch, on purpose
```bash
git status --short          # non-empty and only docs/ → "chore: checkpoint before msw 3 migration" (never stash)
git checkout chore/small-fixes-2026-11-29
git branch --list chore/msw-3-2026-11-29 | grep -q . && git checkout chore/msw-3-2026-11-29 \
  || git checkout -b chore/msw-3-2026-11-29
```
**Why not `main`:** the small-fixes branch carries the Playwright config fix (SF3, `c581e87`) needed to run e2e
locally. This run touches none of its files. Record the stacking. Never push, merge, open a PR or deploy.

### 0.3 Baseline (record; if red, record and STOP the run)
In `frontend/`: `corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint &&
corepack pnpm test && corepack pnpm build`, then `PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test`.
Expected from D3: Vitest 1427, e2e 172/172. Also record `node --version` (msw 3 needs Node ≥ 22; CI uses 24,
`.github/workflows/ci.yml:131`).

### 0.4 Run report
`docs/claude/run-report-msw3-migration-2026-11-29.md`: checklist P1–P4 + Close, baseline, a section per phase.

---

## 1. Facts (from the triage; re-check the msw migration guide at run time and cite it)
- msw 3 is ESM-only (the frontend is `"type": "module"`), needs Node ≥ 22 and TypeScript ≥ 5.9 (repo `~6.0.2`),
  moves handlers to subpath exports (root imports still resolved in the triage), **renames the `listen()` option
  `onUnhandledRequest` to `onUnhandledFrame`**, stops managing cookies in Node and stops patching `setTimeout`.
- **msw 3.0.8 reads only `onUnhandledFrame` and defaults it to `"warn"`.** Bumping without the rename would compile
  only if types were loose; here `tsc` fails (55 × TS2353), but the runtime risk is real: any file the rename misses
  would silently turn "unmocked request = test failure" into a warning.
- `git grep -l onUnhandledRequest main -- frontend` → **55 files**, each with one `setupServer().listen({ … })`.
  54 use `"error"`; `frontend/src/app/__tests__/router.test.tsx:370` uses `"bypass"`.
- `frontend/src/features/platform/__tests__/PlatformReferralPage.test.tsx:74-78`, `stubClipboard()`:
  ```ts
  const mockNavigator = new Proxy(globalThis.navigator, {
    get(target, prop, receiver) {
      if (prop === "clipboard") return { writeText };
      return Reflect.get(target, prop, receiver);
    },
  });
  ```
  msw 3 reads `navigator.product`; passing the proxy as the receiver makes jsdom's getter throw. The triage's
  throwaway fix `Reflect.get(target, prop, target)` made that file 34/34.

## 2. Decisions
- **Already made:** take PR #5's bump with the rename and the proxy fix (Phi, chat 2026-11-29 23:45). This is the one
  package change this run makes: `msw` to `^3.0.7` (or PR #5's current version, §0.1).
- **Taken by this run:** none expected. Anything else needed to go green is recorded in the run report; a choice
  that changes test behaviour gets a Decisions Log row "Claude Code (msw 3, design choice)".
- **Open (not this run's):** whether to also move imports to msw 3's subpath exports. Only if the migration guide
  marks root imports deprecated; otherwise leave imports alone and note it.

## 3. Do not touch
| What | Why |
|---|---|
| PR #5 (and every other PR) on GitHub | Phi decides; Dependabot closes PR #5 itself once `main` contains the bump after a push. |
| `git push`, merges into `main`, deploys | Phi reviews first. |
| `chore/extraction`, commit `c2508a9` | Public repo. Never push or reference them. |
| CD; dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) | Disabled / dormant by decision. |
| Any package other than `msw` (and what `pnpm install` resolves for it) | One bump only. If `pnpm install` wants to change another direct dependency, STOP that phase and report. |
| Application source under `frontend/src` outside `__tests__` and test setup | Test-only migration. If app code must change, record why and keep it minimal. |
| What each test asserts | The rename keeps every value; no test is loosened to pass. |

## 4. Constraints (restated)
No new packages beyond the `msw` bump. RTK Query for all data; no `useEffect` for data fetching (no app code change
expected). TypeScript strict, no `any` (don't paper over TS2353 with casts). Backend untouched (MediatR +
FluentValidation, `.RequireAuthorization`, `OwnershipGuard` + 404 tests). Never log PII; no secrets; no
`console.log`. Tests ship with the change; run tests after each phase; never stack a phase on red.

---

## P1. Bump
In `frontend/`: set `"msw": "^3.0.7"` in `package.json` (PR #5's version), then `corepack pnpm install` (no
`--frozen-lockfile`) to regenerate `pnpm-lock.yaml` against this branch, not PR #5's lockfile (that one was
generated on `origin/main`, 30 commits behind). Check `git diff package.json` shows the one line, and the lockfile
diff touches only msw and its own dependencies.
Expect `tsc -b` to fail with 55 × TS2353 now. Don't commit yet; continue to P2.

## P2. Rename `onUnhandledRequest` → `onUnhandledFrame` in all 55 files
Mechanical, value-preserving: `onUnhandledRequest: "error"` → `onUnhandledFrame: "error"` (54 files),
`onUnhandledRequest: "bypass"` → `onUnhandledFrame: "bypass"` (`router.test.tsx`). If any file passes a function
or a variable instead of a string literal, rename the key only and list the file.
Afterwards: `git grep -n onUnhandledRequest frontend` must be **empty**; `git grep -c onUnhandledFrame frontend`
must total 55 (adjust and explain if the triage's count was off).
Then `tsc -b` (0 errors) and commit P1+P2 together:
`chore(test): move to msw 3 and rename onUnhandledRequest to onUnhandledFrame`

## P3. PlatformReferralPage Navigator proxy
In `stubClipboard()` (lines 74-78 above): `return Reflect.get(target, prop, target);` and drop the now-unused
`receiver` parameter (`get(target, prop)`), or name it `_receiver` if lint requires the signature. Add a one-line
comment: getters on jsdom's Navigator must run with the real navigator as `this` (msw 3 reads `navigator.product`).
Vitest for that file, then the full suite.
**Commit:** `fix(test): forward the real navigator as receiver in the referral page clipboard stub`

## P4. Prove unmocked requests still fail
The rename's whole point is that an unmocked request keeps failing tests. Add
`frontend/src/test/__tests__/mswUnhandled.test.ts` (or next to the existing test setup if one exists): start a
`setupServer()` with no handlers, `listen({ onUnhandledFrame: "error" })`, `fetch` an unmocked URL, and assert
that it rejects (or that msw reports the unhandled request as an error, whichever msw 3's docs specify for
`"error"`). Close the server in `afterAll`.
Then the full checks: `tsc -b`, lint, Vitest, `pnpm build`, Playwright both projects.
**Commit:** `test(msw): prove an unmocked request fails under msw 3`

**Help sync (all phases):** no Help change. Test-only; no user-visible behaviour, no article, manual section or tour
affected.
**Benchmark (all phases):** none (test tooling). Staying on the supported major of a test dependency.

---

## 5. Do not build blind
- Moving imports to msw 3 subpath exports, if the guide doesn't require it (§2 open).
- A lint rule banning `onUnhandledRequest`: the P4 test plus the self-check grep cover it for now.

## 6. Close
### 6.1 Self-check
- [ ] `git grep -n onUnhandledRequest frontend` empty; 55 `onUnhandledFrame`.
- [ ] `tsc -b` 0 errors, lint 0 errors, Vitest ≥ baseline + 1, `pnpm build` OK, Playwright both projects green.
- [ ] `git diff chore/small-fixes-2026-11-29 -- frontend/package.json` shows only the msw line; no other direct
      dependency changed.
- [ ] No assertion loosened (`git diff` of the 55 files touches only the option key).
- [ ] Help: "no Help change" recorded.
### 6.2 Deliverables
1. Branch `chore/msw-3-2026-11-29` (from `a696816`): the three commits above, then
   `docs(test): msw 3 migration run report`, with this prompt moved to
   `docs/claude/overnight-prompt-msw3-migration-2026-11-29.md` (same content).
2. Decisions Log: none unless §2 says so.
3. Run report `docs/claude/run-report-msw3-migration-2026-11-29.md` (counts, the lockfile diff summary, Node version,
   anything the guide said that wasn't in §1).
4. Refresh the handoff once (for this run and the WCAG run if both ran) and append `claude-shared\log.md` lines with
   the real time.
