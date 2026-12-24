# Run report: Back returns to the right place, and browser tests on the built site (D67)

Prompt: `docs/claude/overnight-prompt-back-position-2026-12-24.md` (Desktop). Run by Claude Code on 2026-12-24 (Europe/Paris), fully
autonomous, on `fix/back-position-2026-12-24` from `main` = `ab63c51`. Decisions: PD175 (Phi) recorded, nothing to build; Code's own PD176
and PD177. No C#, no migration, no package, no visible design. The merge outcome is in `claude-shared\handoffs`, since this report
precedes the merge.

## 1. What was built

| Phase | Change | Commit |
|---|---|---|
| A | `frontend/src/app/useHoldRestoredScroll.ts`, called by `ScrollRestorationRoot`. The router restores the position once, while a list is still its loading rows; the hook waits until the page is tall enough and scrolls there once. The visitor's input or scrolling ends the wait. `ScrollRestoration` and its `getKey` are unchanged | `4062b31` |
| B | `frontend/playwright.built.config.ts` and `pnpm test:e2e:built`: four spec files on `dist`, served by `vite preview`. A step in CI's Frontend job, after the main suite, on the `dist` that job built | `f70e370` |
| Records | Decisions Log, `frontend.md` ("Back and scroll position", "Browser tests on the built site"), `conventions.md` (the approved effect), this report and the prompt | the docs commit |

## 2. Where Back lands, measured again

Discover in a 1280 × 600 window, left at 500 px, mocked API. "Before" is `ab63c51`; both were built and measured the same way.

| Case | Before | After |
|---|---|---|
| Built site, Back after a full load | 221, 10 of 10 | **500, 10 of 10** |
| Built site, answer 400 ms late | 221, 6 of 6 | **500, 6 of 6** |
| Dev server, answer 400 ms late | 221, 6 of 6 | **500, 6 of 6** |
| Dev server, answer at once (what the old test saw) | 500, 3 of 3 | 500, 3 of 3 |
| In-app Back after 61 s, when the list has left the cache | 221, 2 of 2 | **500, 2 of 2** |
| In-app Back straight away | 500, 2 of 2 | 500, 2 of 2 |
| Filters 200 ms late, tracks 500 ms late (the page grows in steps) | 221, 3 of 3 | **500, 3 of 3** |
| Left at the very end of the page (978 px), display scaling 125% | 221, 2 of 2 | **978, 2 of 2** |
| The page moved to 50 px without an input while waiting (as a dragged scrollbar does) | 50, 2 of 2 | 50, 2 of 2 |
| Reload at 500, answer 400 ms late | 221, 2 of 2 | **500, 2 of 2** |

The new tests in `e2e/scroll-restoration.spec.ts`, run against the code before the fix:

| Test | Before, dev server | Before, built site | After, both |
|---|---|---|---|
| A fresh page starts at the top, and Back restores (the old test) | passes | **fails** (221) | passes |
| Back to Discover, list 400 ms late | **fails** (221) | **fails** (221) | passes |
| Back to a chart, left at 1500 px | **fails** (697) | **fails** (697) | passes |
| Back to a creator page | **fails** (0) | **fails** (0) | passes |
| In-app Back after the cache expired | **fails** (221) | **fails** (221) | passes |
| A visitor who scrolls while the list loads stays there | passes | passes | passes |

The last one guards the fix itself: only a restore that ignores the visitor could break it.

## 3. Tests

| Suite | Baseline (`ab63c51`) | This branch |
|---|---|---|
| Vitest | 2018 | **2034, all passed (183 files)** |
| Playwright, dev server | 208 | **213, all passed** |
| Playwright, built site | none | **24**, twice in a row |
| test:csp | 18 | **18, all passed** |
| ESLint | 0 errors, 7 warnings | 0 errors, 7 warnings |
| Entry chunk (gzip) | 303.7 KB | **304.0 KB** (limit here 304.5) |
| Built CSS | 112,511 bytes | 112,511 bytes |

Everything else in the prompt's self-check is green: lint 0 errors (7 warnings, as before), the palette guard, the build and `dotnet format`. **One rerun (PD65):** in the first full run one unit test outside this change failed, `HelpMenu` "'Take the tour again' closes the sheet…" (it waits up to 12 s in real time while the tour skips missing steps, and a package install and `dotnet format` were running beside it). The whole suite was run again alone and passed entirely. Unit and integration (.NET) were not run here, because the branch holds no C#; CI runs them.
`dotnet format --verify-no-changes`: clean.

**Time the built-site step adds in CI:** measured from the pull request's CI run and written in its description, because it can't be known before the push. On this PC it takes a little over a minute.

**What CI's `dist` is built with:** no `VITE_*` value at all. None of the four files needs one.

## 4. Deviations

1. **The hook does three things more than the prompt's version** (PD176).
   - A scroll listener sees the visitor drag the scrollbar. The prompt's rule asks for that; its code had no way to notice.
   - The router's own restore can come after the hook's effect, and the page's layout can move the position by itself. Neither counts as
     the visitor.
   - The end of a page gets 1 px of slack. At 125% display scaling the saved place is a fraction of a pixel past what whole numbers add
     up to, and an exact comparison would have waited for 10 s and given up.
2. **The chart test leaves the page at 1500 px, not 500.** A chart's ten loading rows already reach 500 in that window, so the test passed on
   the old code and proved nothing.
3. **The built-site port can be moved** (`PLAYWRIGHT_BUILT_PORT`, default 4173): Windows has reserved 4173 on this PC. The config never reuses a
   running server, and it has its own output folders. Playwright empties its output folder when it starts, so with a shared one the
   second suite would have erased the first one's failure traces in CI.
4. **The two phases shared one full gate.** Phase A had its own type check, lint, unit tests and browser spec before its commit. Phase B adds
   no app code, so the whole suite ran once, on both.

## 5. Benchmark

- **Browsers do this by themselves** on ordinary multi-page sites. MDN: with `auto`, "The location on the page to which the user has scrolled
  will be restored", and with `manual` it won't be, so the app has to do it
  (https://developer.mozilla.org/en-US/docs/Web/API/History/scrollRestoration). React Router sets `manual`. **Partial** before (right only
  when the answer was cached), **Present** after.
- That Bandcamp and Beatport are such sites is Desktop's reading; it was not checked here.

## 6. Help surfaces

No Help change in either phase. The Help articles, the manual and the tours were searched for "back": none describes the browser's Back
button. Phase B is test setup only.

## 7. Known gaps

- **Opening the same address again returns to the old place, not to the top.** In one tab: leave Discover at 500 px, load another page, then
  type or load `/discover` again. It opened at 221 px before and opens at 500 px now. Fresh loads are keyed by path (D29-SF7), so the router
  can't tell this from a Back. The prompt keeps `getKey` as it is. Links inside the site are not affected: they always start at the top.
- **A box that scrolls sideways inside a page is not restored,** as the prompt says (D64 adds two).
- The mouse and keyboard checks ran in Chromium only, like the whole suite.

## 8. Open decisions

- Should the new CI step become a required check of its own? It is part of the Frontend job, which is already required, so a failure already
  blocks a merge. Changing branch protection is Phi's.
- Should a page opened again by its address start at the top (§7, first point)?

## 9. Verify locally

```bash
cd frontend && pnpm install --frozen-lockfile
pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle
pnpm test:e2e:built                    # on Windows with 4173 reserved: PLAYWRIGHT_BUILT_PORT=5095
pnpm exec playwright test && pnpm test:csp
```

By hand, on the built site: scroll far down Discover, open a creator, wait a minute, press Back. The list opens where you left it.
