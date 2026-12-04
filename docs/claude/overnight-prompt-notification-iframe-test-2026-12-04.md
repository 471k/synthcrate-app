# Prompt: fix the flaky email-preview iframe test, delete the merged D39 branch (D41, 2026-12-04)

**Requester:** Phi · **Origin:** form sheet `2026-12-04o`, submission `bmd1h0o9mtvplu3ybj96`, 23:45: PD71 (a) one small
PR that fixes the iframe test, run it 20 times, merge on the 7 checks, §0 safe-deletes `feat/label-detection-2026-12-04`;
PD72 (a) keep D40-C1 as merged. Facts from `code-instructions-desktop-2026-12-04g.md` and `main` (`d64d634`) read by
Desktop at 23:46. · **Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends that part and is reported.
**GitHub:** the go-ahead covers **`fix/notification-iframe-test-2026-12-04` only**: one PR, merged when the **7** required
checks pass, merge commit. No direct push to `main`, no force-push, no `--admin`, no empty commits, no closing keyword
followed by `#<number>`. No checks within 10 minutes → close and reopen the PR once. Poll `gh run list --commit <full sha>`
(`gh run watch` exits at once in your shell). PR body ends with your session's attribution lines.
**Test rule (PD65):** a test outside the change that fails once → rerun the affected suites in full once; push only if
that run is entirely green; record both failures and add them to the watch list. `e2e/scroll-restoration.spec.ts` may be
rerun alone once. Local Playwright with `PLAYWRIGHT_PORT=5180` (another project's Vite may hold 5173).

## 0. Live-state check and housekeeping (STOP and report if a line differs)
```bash
git status --short                                              # empty (dirty → `chore: checkpoint before notification-iframe-test`, never a stash)
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # d64d634 twice
gh pr list --state open --json number                           # []
git ls-remote --heads origin feat/label-detection-2026-12-04    # nothing
git branch --merged main --list feat/label-detection-2026-12-04 # listed
git branch -d feat/label-detection-2026-12-04                   # PD71: safe delete only; if it refuses, record it and go on (never -D)
git checkout -b fix/notification-iframe-test-2026-12-04 main
```

## 1. Decisions
Taken: PD65 (rerun rule), PD67/PD70 (review states), D40-C1 confirmed by Phi as **PD72 (a)** (2026-12-04): the creator's
`Public` keeps the full figures and `ListenerState` says what listeners see; no code change. PD71 (a) (2026-12-04): this
run. Open, not to be guessed: none for this run.

## 2. The fix (test-only; no app code)
File: `frontend/src/features/notifications/__tests__/NotificationLogListPage.test.tsx` (291 lines on `d64d634`).
Cause, confirmed by Desktop in live source: the modal opens in the `loading` preview state
(`NotificationDetailModal.tsx`, `EmailBody`: `preview.kind === "loading"` renders `<p role="status">Loading the email…</p>`,
no iframe). The iframe appears only after the mocked `POST …/notifications/:id/preview-link` answers 503 and the state
becomes the fallback (`srcDoc` iframe, `sandbox="allow-same-origin allow-top-navigation-by-user-activation"`). Two tests
read the iframe synchronously right after `await screen.findByRole("dialog")`, so they race that request:

Lines 250–256 today:
```tsx
  it("email notification modal renders an iframe for the HTML body", async () => {
    ...
    await screen.findByRole("dialog");
    expect(document.querySelector('[data-testid="email-body-iframe"]')).toBeInTheDocument();
  });
```
Lines 258–270 today (the one that failed in D38 and D40):
```tsx
    await screen.findByRole("dialog");
    const iframe = document.querySelector('[data-testid="email-body-iframe"]');
    expect(iframe?.getAttribute("sandbox")).toContain("allow-top-navigation-by-user-activation");
```
Target, in both tests: keep `await screen.findByRole("dialog")`, then wait for the frame:
`const iframe = await screen.findByTestId("email-body-iframe");` and assert on it
(`expect(iframe).toBeInTheDocument()` / `expect(iframe.getAttribute("sandbox")).toContain("allow-top-navigation-by-user-activation")`).
Keep the regression comment at 259–263. Don't change the MSW handlers, the assertions' meaning, other tests or the
component. If you find another synchronous read of the iframe in this file or another test of `NotificationDetailModal`,
fix it the same way and list it in the report.

Proof:
1. Before the change (optional, for the report): run the file 20 times and note any failure.
2. After the change: `cd frontend && for i in $(seq 1 20); do pnpm exec vitest run src/features/notifications/__tests__/NotificationLogListPage.test.tsx || { echo "FAILED on run $i"; break; }; done`
   → 20 of 20 green, or STOP (no push) and report the failing run's output.
3. `pnpm exec tsc -b && pnpm lint` (0 errors / 7 warnings).
Commit: `test(notifications): wait for the email preview iframe before reading it (PD71)`, body `[skip-help-sync]`.

Help: **no Help change** (test-only; no user surface). Benchmark note: not applicable (no product behaviour changes).

## 3. Records, suites, push, merge
Decisions Log (`docs/claude/architecture.md`, at the end of the 2026-12-04 rows, same table format): PD71 ("the iframe
test waits for the frame; merged local `feat/label-detection-2026-12-04` deleted with `-d`") and PD72 ("D40-C1 kept as
merged: the creator's `Public` keeps full figures, `ListenerState` says what listeners see"); append "confirmed by Phi
(PD72)" to the D40-C1 row. Run report `docs/claude/run-report-notification-iframe-test-2026-12-04.md` (what changed, the
20-run result, before-fix result if run, suites, deviations, "no Help change", known gaps, local verify commands; the PR
number and merge commit go in the code report). Copy this prompt to
`docs/claude/overnight-prompt-notification-iframe-test-2026-12-04.md`. Commit:
`docs(claude): record PD71 and PD72`, body `[skip-help-sync]`.
Full suite: `dotnet build SynthCrate.slnx -c Release`, unit, integration (Docker), `dotnet format --verify-no-changes`,
`tsc -b`, lint, Vitest, Playwright both projects, `pnpm test:csp`. Expected: unit 2067, integration 490, Vitest 1649,
Playwright 240, `test:csp` 14, lint 0/7 (counts unchanged). Apply PD65.
Push, `gh pr create --base main --title "test(notifications): wait for the email preview iframe before reading it"`.
Body: the cause (loading state before the 503 fallback), the two tests changed, 20/20 runs, PD71/PD72, "no Help change".
Checks (7) → `gh pr merge <n> --merge`; `git checkout main && git pull --ff-only`; post-merge CI noted (allow 30 minutes).
Leave the merged local `fix/notification-iframe-test-2026-12-04` in place (PD71 covers only the D39 branch); name it in
the code report for a later safe delete.

## Do not touch
App code (`NotificationDetailModal.tsx`, `emailPreview`, the preview-link endpoint, CSP, nginx); other tests; MSW
version; the D40 `ListenerState` code (PD72 keeps it); `chore/extraction`, `chore/codeql-and-local-redis`, commit
`c2508a9` (the repo is public); any other local branch; CD stays disabled; dormant modules (Billing and Subscriptions,
PromoCodes, Referrals, payment plumbing) stay off. No new npm/NuGet packages. No secrets, no PII, no `any`, no `var` for
non-obvious types.

## Self-check before push
Clean build, every suite green (or PD65 applied and both failures recorded), `dotnet format` clean, only the test file and
`docs/claude/` changed (`git diff --stat main`), no Help file touched, no do-not-touch drift.

## Close
`claude-shared\handoffs\code-report-notification-iframe-test-2026-12-04.md` (§0 branch delete result; before/after
20-run results; PR number, merge commit, checks, post-merge CI; new baseline; README row verbatim), handoff refresh,
log lines.
