# Run report: the email preview iframe tests wait for the frame (D41, 2026-12-04)

Prompt: `docs/claude/overnight-prompt-notification-iframe-test-2026-12-04.md` (Desktop's D41; PD71 (a), PD72 (a)). Run
by Claude Code from 23:48 on 2026-12-04 to about 00:20 on 2026-12-05 (Europe/Paris), autonomously. The GitHub go-ahead
(PD71) covers `fix/notification-iframe-test-2026-12-04` only. The PR number and merge commit are in the code report
(`claude-shared\handoffs\code-report-notification-iframe-test-2026-12-04.md`).

## 0. Live state and housekeeping

Every line matched the prompt:
- the tree was clean;
- `main` = `origin/main` = `d64d634` after `git fetch --prune`;
- there were no open PRs;
- `feat/label-detection-2026-12-04` was not on the remote and was listed by `git branch --merged main`.

PD71: `git branch -d feat/label-detection-2026-12-04` deleted it (it was at `f8c76f0`). `fix/notification-iframe-test-2026-12-04`
was then branched from `main`.

## 1. The fix (PD71): `f5392d3`

**Cause.** The detail modal opens in the `loading` preview state (`NotificationDetailModal.tsx`, `EmailBody`), which
renders "Loading the email…" and no iframe. The fallback `srcDoc` iframe mounts only after the mocked
`POST …/notifications/:id/preview-link` answers 503. Two tests in `NotificationLogListPage.test.tsx` read the iframe
synchronously right after `await screen.findByRole("dialog")`, so they raced that request.

**Change (test-only).** Both tests keep `await screen.findByRole("dialog")` and then
`const iframe = await screen.findByTestId("email-body-iframe")`:
- "email notification modal renders an iframe for the HTML body": `expect(iframe).toBeInTheDocument()`;
- "email body iframe allows top navigation on user click…": `expect(iframe.getAttribute("sandbox")).toContain("allow-top-navigation-by-user-activation")`.
  Its regression comment is kept.

No MSW handler, component, assertion meaning or other test changed. No other synchronous read of the iframe exists:
`EmailPreviewLink.test.tsx` awaits a `find*` query before every positive read, and its `queryByTestId` reads are
intended negative checks (loading state, 404).

**Proof.**

| Run | Result |
|---|---|
| Before the fix, the file 20 times | 19 green, **1 failure** (run 14: "email notification modal renders an iframe for the HTML body") |
| After the fix, the file 20 times | **20 of 20 green** (24 tests each) |
| `tsc -b` | clean |
| Lint | 0 errors (the 7 existing warnings) |

## 2. Records

Decisions Log: PD71 and PD72 rows at the end of the 2026-12-04 rows; the D40-C1 row ends "confirmed by Phi (PD72)". This
report and the prompt copy.

## 3. Suite (local, Windows, branch with the records)

Every check passed on the first run, with no rerun, so PD65 was not needed.

| Check | Result |
|---|---|
| Build (Release) | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| Unit | 2067 passed |
| Integration (Docker) | 490 passed |
| `tsc -b` | clean |
| Lint | 0 errors / 7 warnings |
| Vitest | 1649 passed (160 files) |
| Playwright, both projects (`PLAYWRIGHT_PORT=5180`) | 240 passed, none flaky (11.6 min) |
| `pnpm test:csp` | 14 passed |

Counts are unchanged from the `d64d634` baseline.

## Deviations

None.

## Help surfaces

No Help change (test-only; no user surface).

## Open decisions

None.

## Known gaps

- The merged local `fix/notification-iframe-test-2026-12-04` is left in place for a later safe delete (PD71 covers only
  the D39 branch).
- Still open from earlier runs: plan enforcement (Legal), DDEX role names, the k8s mapping for the preview key, the owed
  modal check.

## Local verify

```bash
cd frontend
for i in $(seq 1 20); do pnpm exec vitest run src/features/notifications/__tests__/NotificationLogListPage.test.tsx || { echo "FAILED on run $i"; break; }; done
pnpm exec tsc -b && pnpm lint && pnpm test
```
