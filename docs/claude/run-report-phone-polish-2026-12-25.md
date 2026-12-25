# Run report: charts and covers on phones, search rows, a phone menu (D69, 2026-12-25)

**Prompt:** `overnight-prompt-phone-polish-2026-12-25.md`. **Branch:** `fix/phone-polish-2026-12-25`, from `6a2095e` (D68's merge).
**Nothing is deployed.** Frontend only: no C#, no migration, no package, no new colour.

## 0. In short

**Built and working:** covers stay visible under the play button on phones, chart titles have 44 px more, the search page's "All" tab looks like
its "Tracks" tab with square release covers, and every phone has a Menu with the charts.

**Two choices differ from the prompt, each with a measurement** (§4): rows take two lines in lists under 17rem, not 12rem (PD212), and the
header folds below 17rem, not 20rem (PD213, which the prompt allowed).

**Recorded, not fixed:** on the home page, plate titles still vanish on a 390 px phone with 140 to 150 % text. The prompt keeps the home page and plate
rows out of this run. See §7.

| Commit | What |
|---|---|
| `ffb1546` | A: covers and chart titles on phones (PP1, PP2, PD211, PD212) |
| `136f5ae` | B: the search page (PP3) |
| `1aea17c` | C: the Menu (PD197, PP4, PD213) |
| `0383507` | D: one word in a CI comment |

## 1. What each phase does

- **A.** The play control over a cover is a transparent 44 px button with a 28 px dark disc behind its icon. On charts below `page-md` the
  movement sits under the rank. With enlarged text a row in a narrow list takes two lines: rank and text, then play, provenance and actions, without
  the cover.
- **B.** "All" lists tracks as `table`, so the five lines are in their column on a wide screen. The strip under a creator is at most 20rem wide
  everywhere. Release covers fill their column as squares. `compact` is now used by tests only; the variant stays, as the prompt says.
- **C.** Signed out below 640 px: search, Discover, Sign up and "Menu" with Top 100, Hype, Staff picks, Sign in and For creators. With enlarged text Sign
  up goes into the Menu too. Signed in there is no Menu; Charts itself shows on phones from 320 px. This closes N28: "Discover" and "Sign up" are on one
  line at 320 px.
- **D.** `.github/workflows/ci.yml`: the built-site step runs five files, not four. Nothing else in `.github/`.

**Measured text column of a chart row:**

| Phone | Before | Now |
|---|---|---|
| 360 px | 60 px | 104 px |
| 390 px | 90 px | 134 px |
| 414 px | 114 px | 158 px |

## 2. The tests on the code before

Sixteen of the new browser tests were run on the unchanged code: 14 failed, 2 passed (the focus ring, and axe on "All": both hold what must stay).

| Marked "must fail" | What it said on the code before |
|---|---|
| A cover keeps its colour under the play control, 390 and 360 | a corner of the cover: expected `255, 255, 255`, received `66, 66, 67` |
| A chart's title has room at 390 | the text column: `Expected: >= 130`, `Received: 90` |
| The five lines on both tabs at 1280 | `/search?q=nebula`: `Expected: 96`, `Received: 948` |
| Release covers are square | `cover 0 is square at 390`: `Expected: <= 1`, `Received: 75` |
| The charts can be reached from the header at 390 px | `Site menu`: `element(s) not found` |

Written later, during the run: titles at 125, 150 and 175 % text (phase A) and Sign up at 125 and 150 % text (phase C). They were not run on the old code.

## 3. Tests

| Suite | Baseline (`6a2095e`) | This branch |
|---|---|---|
| .NET unit / integration | 2578 / 774 | not run again here: no C# changed; CI runs both |
| Vitest | 2186 | 2191 |
| Playwright, dev server | 262 | 282 |
| Playwright, built site | 45 | 45 |
| `test:csp` | 18 | 18 |
| ESLint | 0 errors, 7 warnings | 0 errors, 7 warnings |
| `dotnet format` | clean | clean |
| Entry chunk (gzip) | 305.7 KB | 305.7 KB (limit 306.2) |

New files: `e2e/rows-on-phones.spec.ts`, `e2e/search-rows.spec.ts`, `e2e/phone-menu.spec.ts`. Playwright ran with one worker.
No test needed a rerun, though another project's tests shared the machine for part of the time.

## 4. Deviations and choices the prompt left open

1. **17rem instead of 12rem for two-line rows (PD212).** With the 12rem rule, titles on a 390 or 360 px phone had 0 to 32 px on a chart and 0 to 48 px on a
   release at 140 to 150 % text: the list was still "wide", and everything in the row but the title takes 15rem. At 17rem every title has at least 70 px from 100
   to 200 %. At normal text size no list is under 18rem, so nothing changes there.
2. **The header's fold limit is 17rem instead of 20rem (PD213).** The prompt asked for a new measurement:

   | Below 400 px | Needs |
   |---|---|
   | Signed out: mark, search, Discover, Sign up, Menu | 15.75rem |
   | Signed in: mark, search, Discover, Charts, account | 16.81rem |

   So Sign up and Charts stay in view on a 390 px phone up to 140 % text, and on a 320 px one up to 115 %.
3. **No gaps between the header's links below 640 px (PD213).** From 400 px the full name and the word "Menu" appear, and at exactly 400 px the row had 0 px to
   spare. Without the 4 px gaps it has 12.
4. **A new `PlayButton` variant, `corner` (PD211).** The home page's crates used `overlay`, which PP1 changes; the home page was not to change. They keep the
   look they had.
5. **Signed in, Charts shows from 320 px**, so on every phone at normal text size.

## 5. Benchmarks

- **WCAG 2.2:** 1.4.10 (reflow), 1.4.11 (3:1 for controls; the icon against its disc is tested over a white and a black cover), 2.5.8 (24 px targets; ours are 44).
- **A play control on a cover in a phone list:** couldn't be seen. beatport.com and support.beatport.com answer automated visits with HTTP 403, and no search
  result describes either site's phone lists. Closest: a search excerpt of Beatport's DJ app release notes says that tapping a track's cover plays it. That is the
  app, not the site.
- **Phone headers, signed out, read on 2026-12-25:** m.soundcloud.com has "Sign in" and "Listen in app", and a bar with Home, Feed, Search and
  Library. bandcamp.com has "Search", "Sign up" and "Log in". Beatport: HTTP 403. Search and Sign up in view match Bandcamp. **None of the three proves a Menu:** it
  is Phi's decision (PD197).
- **Release covers** are square everywhere else on the site (D18, CV6).

## 6. Help surfaces

| Phase | Help |
|---|---|
| A | No Help change: `listener-charts` step 3 and the tour's "Play a preview" say what a row holds and that play is on the cover; both stay true |
| B | No Help change: neither `catalog-search` nor the text on the five lines says where the lines are or how covers look |
| C | `helpContent.ts` and `user-manual/index.html`: `listener-charts` step 1 and `sign-up-creator` step 1. No tour change: the listener tour's "Charts" points at the listener's own menu |
| D | No Help change: a comment in CI |

## 7. Known gaps

- **Home page, enlarged text:** plate rows still use the 12rem rule, so their titles vanish on a 390 px phone at 140 to 150 % text, as they did on charts. The same fix
  (17rem) would do; plate rows and the home page were out of bounds.
- **A 320 px phone at 200 % text:** the header is 38 px wider than the screen, as before this run. WCAG 1.4.10 asks for 320 px at 100 %, and 390 px at 200 % fits.
- **`compact` rows** have no page any more. Removing the variant was on the "do not build" list.
- **On the machine used for this run port 5173 was taken by another project.** Playwright then tests that project's page. `PLAYWRIGHT_PORT` picks another port.

## 8. Open decisions

None from this run. PD211, PD212 and PD213 are Claude Code's own and can be reversed.

## 9. Before and after

| | Before | After |
|---|---|---|
| A chart, 390 px | ![Chart before](run-report-phone-polish-2026-12-25/before-chart-390.webp) | ![Chart after](run-report-phone-polish-2026-12-25/after-chart-390.webp) |
| A genre page, 390 px | ![Genre page before](run-report-phone-polish-2026-12-25/before-genre-390.webp) | ![Genre page after](run-report-phone-polish-2026-12-25/after-genre-390.webp) |
| The search page, 390 px | ![Search before](run-report-phone-polish-2026-12-25/before-search-390.webp) | ![Search after](run-report-phone-polish-2026-12-25/after-search-390.webp) |
| The header on a phone, 390 px | ![Header before](run-report-phone-polish-2026-12-25/before-menu-390.webp) | ![Menu after](run-report-phone-polish-2026-12-25/after-menu-390.webp) |
| The search page, 1280 px | ![Search before, wide](run-report-phone-polish-2026-12-25/before-search-1280.webp) | ![Search after, wide](run-report-phone-polish-2026-12-25/after-search-1280.webp) |

The data in the pictures is made up.

## 10. Verify locally

```bash
git checkout main && git pull --ff-only
cd frontend && pnpm install --frozen-lockfile
pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle
pnpm exec playwright test --workers=1 e2e/rows-on-phones.spec.ts e2e/search-rows.spec.ts e2e/phone-menu.spec.ts
# If another project uses port 5173: PLAYWRIGHT_PORT=5183 pnpm exec playwright test ...
```

By eye, in a 390 px window, signed out: open a chart (covers and titles can be read), search for a word, then open the Menu and choose "Hype".
