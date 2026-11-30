# Run report: msw 3 migration (D6, 2026-11-29)

Branch `chore/msw-3-2026-11-29`, **stacked on `chore/small-fixes-2026-11-29` (`a696816`)** on purpose (Playwright
config fix SF3, `c581e87`). Prompt: `docs/claude/overnight-prompt-msw3-migration-2026-11-29.md` (Desktop's D6, run
autonomously on 2026-11-30 after D5 WCAG, before D8). Independent of `fix/wcag-label-in-name-2026-11-29`.
Nothing pushed, merged or opened as a PR. **PR #5 untouched** on GitHub (still open at `eb843ee`, msw 3.0.7).

## Progress

- [x] 0 Live state matched (`main` `8b5d0de`, 30 ahead; `a696816`; `3339864`; PR #5 head `eb843ee`; tree clean)
- [x] P1+P2 Bump to `^3.0.7` (resolves **3.0.8**) and rename in 55 files (`acbe977`)
- [x] **Extra:** focus-return race in `AiGeneratorsAdminPage` exposed by msw 3, fixed in app code (`7bcb663`, see Deviations)
- [x] P3 Navigator proxy receiver (`3b3aa83`)
- [x] P4 Test proving an unmocked request fails (`339d9ca`)
- [x] Close: this report, the prompt filed

## Baseline (on `a696816`)

Taken in the same session for the WCAG run (same commit, ~30 minutes earlier) and reused; `pnpm build` was run
again on this branch before any change.

| Check | Result |
|---|---|
| Node | v24.22.3 (msw 3 needs ≥ 22; CI uses 24) |
| `tsc -b` / lint | clean / 0 errors, 7 warnings (existing) |
| Vitest | 1427 passed (140 files) |
| `pnpm build` | OK |
| Playwright both projects (`PLAYWRIGHT_PORT=5098`) | 172 passed |

## Migration guide (read at run time)

Sources: <https://mswjs.io/docs/migrations/2.x-to-3.x> and <https://github.com/mswjs/msw/releases/tag/v3.0.0>.
Confirmed §1 of the prompt: ESM-only, Node ≥ 22, TypeScript ≥ 5.9, `onUnhandledRequest` → `onUnhandledFrame` (now
also covers WebSocket connections), cookies no longer managed in Node (`request.headers.get('cookie')` returns
`null`; use the `cookies` resolver argument), `setTimeout` no longer patched against fake timers.
**Not in §1:**
- Handlers move to subpath exports (`msw/http`, `msw/utils/delay`, …). The guide describes the move but does not mark
  root imports deprecated, and they still resolve and type-check here. **Imports left alone** (prompt §2 open item).
  `setupServer` stays in `msw/node`.
- `server.listen()` now **throws** if the server is already listening (none of our files does this; the suite is green).
- A custom `onUnhandledFrame` callback receives `{ frame, defaults }` instead of `(request, print)` (none of ours
  uses a callback; all 55 are string literals).
- `worker.stop()` returns a Promise; `handleRequest()` removed; `file://` and WebSocket upgrades via `fetch()` throw
  in Node. None used here.

## P1. Bump

`"msw": "^2.15.0"` → `"^3.0.7"`; `corepack pnpm install` resolved **msw 3.0.8** (in range; PR #5 pins 3.0.7 in its
lockfile). `git diff package.json`: the one line. Lockfile (+132/−149): msw 3.0.8 and its own tree only:
`@mswjs/interceptors` 0.41.9 → 0.45.14, `rettime` 0.11.11 → 0.11.13, `@open-draft/until` 3.0.1, `@msw/url`,
`debug`/`@types/debug`, `graphql` 16.14.2 (an optional peer msw 3 declares, now resolved; not a direct dependency),
and msw 2's CLI tree dropped (`yargs`, `cliui`, `string-width`, `strict-event-emitter`, `path-to-regexp`, …). The
`vitest` and `@vitest/mocker` entries changed only in their msw peer string. No other direct dependency changed.
`tsc -b` then failed with 55 × TS2353, as expected.

## P2. Rename

`sed` on the 55 files: 54 × `onUnhandledRequest: "error"`, 1 × `"bypass"` (`router.test.tsx`). No function or
variable values. Afterwards `git grep onUnhandledRequest frontend`: empty; `onUnhandledFrame`: 55 in 55 files;
`git diff --numstat`: exactly +1/−1 in each of the 55. `tsc -b` clean.

## Extra: focus-return race in `AiGeneratorsAdminPage` (app code)

The full Vitest run after P2 had 2 failures: PlatformReferralPage (expected, P3) and **TrackPages "returns focus to
the row button when the remove dialog closes"**, failing alone too, every time. Focus ended on `<body>`.

Cause: D3 P3's `confirmRemove` checked `document.activeElement === document.body` right after `await setActive(…)`.
That continuation runs before React re-renders with `updateState.isLoading` false, so the row button was still
`disabled`, `returnFocus` skipped it and focus stayed lost. msw 2's slower mocked responses let the dialog's own
close handler run after the re-render; msw 3 answers faster and exposed the race, which could also happen in a real
browser on a fast network.

Fix (`7bcb663`): `confirmRemove` sets a `focusAfterSaveRef`; a `useEffect` on `updateState.isLoading` retries the
focus once the save has finished and the button is enabled again (only if focus is on `<body>`). Focus management,
not data fetching. The test is unchanged; it passes 4/4 runs alone and in the full suite. No Help change.

## P3. Navigator proxy

`stubClipboard()`: `get(target, prop)` + `Reflect.get(target, prop, target)`, with the one-line comment. That file
34/34; full Vitest 1427/1427 (140 files).

## P4. Unmocked requests still fail

`frontend/src/test/__tests__/mswUnhandled.test.ts` (2 tests): a mocked request goes through; an unmocked one
**rejects** and msw reports it through `console.error` naming the URL. Checked that the test discriminates: switched
temporarily to `"warn"`, the unmocked request escaped to the real network (a local IIS on port 80 answered 404) and the
test failed; switched back.

## Final checks (on `339d9ca`)

| Check | Result |
|---|---|
| `tsc -b` | clean |
| Lint | 0 errors, 7 warnings (unchanged) |
| Vitest | **1429** passed (141 files) = baseline + 2 |
| `pnpm build` | OK |
| Playwright both projects | **172** passed |
| `git grep onUnhandledRequest frontend` | empty; 55 `onUnhandledFrame` |
| `git diff a696816 -- frontend/package.json` | only the msw line |

## Deviations

- **App code changed** (`AiGeneratorsAdminPage.tsx`, the focus fix above): the prompt expected a test-only
  migration and allowed app code "if it must change, record why and keep it minimal". Recorded here; no Decisions Log
  row (a bug fix, not a design choice; no test behaviour changed).
- msw resolved to 3.0.8, not 3.0.7 (caret range; matches the triage's note that 3.0.8 reads only `onUnhandledFrame`).
- Baseline Vitest/e2e reused from the WCAG run on the same commit.

## Open decisions

- Moving imports to msw 3's subpath exports: not required by the guide today; left for later (prompt §2).
- PR #5 itself: once `main` carries this branch and is pushed, Dependabot should close #5 on its own (Phi).

## Help surfaces

No Help change (test tooling, plus a focus fix with no text or flow change).

## Verify locally

```bash
git checkout chore/msw-3-2026-11-29
cd frontend && corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test && corepack pnpm build
PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test
git grep -n onUnhandledRequest frontend   # empty
```
