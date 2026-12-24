# Run report: Discover audit, previews for older tracks and five small fixes (D62)

Prompt: `docs/claude/overnight-prompt-discover-audit-2026-12-23.md` (Desktop, from the spec
`claude-shared\handoffs\desktop-spec-discover-audit-2026-12-18.md`). Run by Claude Code on 2026-12-23 (Europe/Paris), fully
autonomous, on `feat/discover-audit-2026-12-23` from `main` = `56f69fb`. Decisions: PD154 to PD157 (Phi) recorded; Code's own
PD164 to PD167.

**Stopped once, then landed on Phi's go-ahead.** On 2026-12-24 at 00:02 the run stopped under PD65: `account-actions.spec.ts:134`
failed in the full Playwright rerun. Phi answered "fix the bug first" (chat, 2026-12-24; PD168). The bug is fixed on this branch and
every suite was run again in full (§6). The merge outcome is in `claude-shared\handoffs`, since this report precedes the merge.

## 1. What was built

| Phase | Change | Commit |
|---|---|---|
| A | `PreviewBackfillJob` (`preview-backfill`, daily 03:50 UTC): up to 25 Processed or Published tracks with an original and no preview, newest published first, release not hidden, taken down or deleted. It marks them in Redis (`IPreviewBackfillMarks`, `preview:backfill:{trackId:N}`), then hands the ids to `PreviewSyncJob`, so there is still one render path and a takedown in between wins. It does nothing, with one line saying why, when the batch size is 0, the worker is off, audio storage is not configured or ffmpeg does not answer | `472768f` |
| B | The key reads "Five lines show who made each part:" and ends with a link, "What the five parts are", to the manual's AI labels section (`FIVE_PARTS_HELP_HREF`, for D64 too) | `552fa79` |
| C | In the filter row a hint is for screen readers only, so the five filters are one height (44 px); the Filters sheet still shows hints. Between 800 and 1099 px the two rows are 32 px apart, so Sort's label stays clear of the filter above it | `4ee85f9` |
| D | Column headers: normal weight, default cursor. Plain labels, nothing to press | `f7a4d22` |
| E | The icon before a title shows its name on hover and keyboard focus (WCAG 1.4.13). A row's creator link is a 24 px target (WCAG 2.5.8) | `9e36ce4` |
| Fix | After an account is deleted the person stays on the home page. Before, they always ended on the sign-in page (§6) | `19e46ea` |
| Fix | The five-lines key fits the charts' column on Linux too (§6) | `a029296` |
| Records | Decisions Log, `ui-reference` "Done since", this report, its screenshots and the prompt | the docs commit |

**Two new config keys** (both in `appsettings.json`, checked at start): `Preview:BackfillBatchSize` = 25 (0 to 200; 0 turns the
sweep off) and `Preview:BackfillRetryHours` = 168 (24 to 720). No migration, no endpoint, no package, no
`IgnoreQueryFilters()`.

## 2. Step 0: the dev database (read-only)

| Count | Value |
|---|---|
| Tracks in total | 3: 1 Published, 1 Processed (soft-deleted, on a draft release), 1 Uploaded |
| Published without an original | 0 |
| Published without a preview | 1 |
| Published without a length | 1 |
| Published without a genre | 1 |

- `Preview:Worker:Mode` is not set, so the default `InProcess` is in force. ffmpeg and ffprobe answer. Audio storage is
  configured: yes.
- **Why the audit's track had no play control:** it was published on 2026-12-02, before previews existed (D60, 2026-12-17), and
  nothing selected older tracks. The sweep now does. It has no length for the same reason: the render measures it (PD148).
- **A Published track without a genre:** that one track was published before genre became required (D50, 2026-12-07). No path in
  today's code produces one: `Track.Publish` needs a genre and `TrackGenreRules` stops its removal. Deleting a genre row directly
  in the database would (the foreign key is `SetNull`). No row was repaired.

## 3. Measurements

| What | Before | After |
|---|---|---|
| Discover at 1280×900, list top | 306 | **286** (10 rows whole) |
| The same with a filter | 374 | **354** (9 rows whole) |
| Filter row height at 1280 | 64 | **44** |
| The key on Discover and on a chart at 1280 | 16 px, one line | 16 px, one line |
| The key at 390 | 56 px | 76 px (wraps, link on its own line) |
| "Length" and its values, right edges | 0 px apart | 0 px apart (nothing changed) |
| axe `target-size`, Discover, a chart and a genre page, at 1280 and 390 | 20 failures per page (20 rows) | **0** |

**Target size (E2).** The rule named one element on every page: the creator link, 99 × 16 px. It now grows 8 px downwards, into
the row's own space. No row changed its height, and nothing else was touched.

**Dev sign-in bar (E3).** The production build's `dist` holds neither `DevRoleSwitcher` nor `dev-sign-in-mode`, in any file or
file name.

## 4. Screenshots

In `run-report-discover-audit-2026-12-23/`, mocked data: `before-` and `after-` for `discover-1280`, `discover-390` and
`top-100-1280`, each `-light` and `-dark` (12 images).

## 5. Help

- **B:** `helpContent.ts` (`listener-charts`) and `user-manual/index.html` quote the new sentence and add
  `Select "What the five parts are" there to read more.`
- **A, no Help change:** `listener-preview-player` says a missing play button means the preview isn't ready yet, which stays true.
- **C, no Help change:** the Discover article and manual section never rely on a visible hint.
- **D, no Help change:** Help never describes the column headers.
- **E, no Help change:** the articles describe the icon by what it does.
- **Tours:** `listener-provenance-lines` names the lines, not the key. Unchanged.

## 6. Tests

| Suite | Baseline (`56f69fb`) | This branch |
|---|---|---|
| Unit | 2499 | **2513** |
| Integration | 706 | **713** |
| Vitest | 2020 | **2028** |
| Playwright (light and dark) | 378 | **394** |
| test:csp | 18 | **18** |
| Entry bundle (gzip, limit for this run 306 KB) | 303.5 KB | **303.6 KB** |
| ESLint | 0 errors, 7 warnings | 0 errors, 7 warnings |

`dotnet format --verify-no-changes`: clean. In the first baseline run, one unit test with a wall-clock limit
(`RedisConnectionWaitTests.GivesUpAfterTheMaximum_WhenRedisStaysDown`) failed while both integration halves ran beside it. It
passed alone, on the same build.

**The STOP and what was behind it.**

1. First full attempt, `9e36ce4`: four processes at once (my choice; the baseline ran two) overloaded the PC, and long tests hit
   their 30 s limit. I stopped it.
2. The one rerun PD65 allows, two processes: 393 of 394. `account-actions.spec.ts:134` failed in light: after deleting the account
   the page was `/login?redirect=/account/delete?confirm=…` instead of `/`. STOP.
3. **It was a real bug, on `main` since `b60a381` (2026-12-07), and it happened every time**, not now and then as this report first
   said. A trace of every URL change showed the sign-in page as the last one in 16 of 16 deletions. The URL was `/` for only 90 to
   400 ms, and the old test usually looked in that moment. The account itself was always deleted correctly.

**Cause.** The page went to `/` first and signed out after. React Router's promise resolves before the new page is on screen, so the
account guard was still there to see the sign-out, and its redirect to the sign-in page came last.

**Fix (`DeleteAccountPage.tsx`).** Sign out first, with `flushSync`, so the guard's redirect starts at once and the way home, which
starts after it, replaces it.

**Tests.** A Vitest test with the real guard and a data router, and a stricter check in the two browser tests that delete an account
(they wait two seconds for a redirect that must not come). On the old code: the Vitest test failed, the browser tests failed 10 of 10.
With the fix: passed, and 10 of 10.

**The first CI run on the PR was red (2 of 394), and it was right.** The key wrapped to two lines on the charts, in both schemes and on
every retry. Text is about 11 px wider over that line on Linux than on Windows, and Phase B had left 6 px, so everything passed
here and Linux visitors would have seen the wrap. The gaps and swatches in that column are now smaller: 21 px to spare on Linux, 32 on
Windows. The browser test asks for at least 16, so a line that only just fits fails on every system. After this fix the changed
test ran on Windows and in a Linux container, and Vitest, `tsc`, lint and the build ran again. The full Playwright run on the final
code is the one in the PR's checks; the 394 in the table is from the commit before it.

**Watch list:** `account-actions.spec.ts:302` (axe, close to its 30 s limit when the PC is busy).

## 7. Deviations

1. **The open Dependabot PRs were 56, 83 and 85, not 56, 63, 74 and 76.** Dependabot closed the last three itself on
   2026-12-19. "Dependabot only" still held, so the run went on.
2. **The key is tighter on the charts (PD165).** The new text needs 784 px and the charts' column is 736 px, so it wrapped to two
   lines there. A container query gives it smaller gaps and swatches in that column only.
3. **The phases overlapped.** Each phase's full suites ran on its own commit, in order, but the next phase was already being
   written, and some were committed on their targeted tests before the previous full run had ended. Phase A's full .NET suites
   ran after Phase E. In that run one of the three integration parts failed 160 of its 243 tests with a single cause, a MySQL
   command timeout while three test databases were being set up beside a package install; it passed 243 of 243 alone. After the
   fix the whole integration suite was run again: 713 of 713 (247, 223 and 243), on the first try.
4. **Phase C was first committed with a failing browser test** (Sort's label touched the Vocals filter at 800 px once the hint
   line was gone). The commit was corrected before anything was pushed; the 32 px row gap is that correction.
5. **Two existing browser checks measure the creator's name by its text now, not by its link box**, because the box is 8 px taller
   than the text. What they check, that the five lines sit under the name, is unchanged, and so are the row heights they pin.
6. **The sweep's log line says "checked", not "found"**, to match the wording rule for jobs in `architecture.md`.
7. **`dotnet format` first failed on this PC only.** My four new C# files had LF endings in the working copy; Git stores them
   the same either way and checks them out as CRLF. The working copies were converted; no commit changed.

## 8. Open decisions (flagged, not guessed)

- **Account code in this PR:** D62's prompt didn't cover it. Phi allowed it in chat on 2026-12-24.
- **Should public visibility also require a genre?** One old Published track has none (§2).
- **Repairing stored rows** (that track's genre) is not part of this run.
- **Budget:** at most about 1.4 GB of new clips a month at 25 a day (Desktop's estimate; Finance decides, N45).

## 9. Known gaps

- The sweep has not run against real storage: its tests use the test containers, and one renders a real file with ffmpeg
  locally (CI has no ffmpeg, so it is skipped there). The first real run is the next 03:50 UTC with the API up.
- On a chart, the creator link's larger target covers the top 4 px of the five lines below the name. A click there opens the
  creator, not the track.
- While the icon's name is shown, it covers the top of the next row. It goes when the pointer leaves, or on Escape.

## 10. Verify locally

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~PreviewBackfill"
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~Preview"   # Docker
cd frontend && pnpm exec vitest run src/features/tracks src/features/public
pnpm exec playwright test e2e/track-row-tag.spec.ts e2e/discover-ai-use.spec.ts e2e/public-page-breakpoints.spec.ts
```

To see the sweep: start the API with Docker up, open `/hangfire`, run `preview-backfill`, and look for the line
"PreviewBackfillJob checked … track(s) without a preview". The track's row then has a play button.
