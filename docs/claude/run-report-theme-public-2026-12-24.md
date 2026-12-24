# Run report: the Pressing theme, run 2 of 4, public pages (D64)

Prompt: `docs/claude/overnight-prompt-theme-public-2026-12-24.md` (Desktop). Run by Claude Code on 2026-12-24 (Europe/Paris), fully
autonomous, on `feat/theme-public-2026-12-24` from `main` = `7bf8fd8` (D67's merge). Decisions: PD158 to PD160 (Phi) and
PD174 (Desktop) recorded; Code's own PD178 to PD184. One C# string changed; no API, database, migration, package or endpoint. The
merge outcome is in `claude-shared\handoffs`, since this report precedes the merge.

## 0. To judge first: the pages nobody drew

The home page and the track page follow the approved drawing. These follow their parts, and the prompt asked to show them first:

| Page | 1280 px | 390 px |
|---|---|---|
| Release | [after](run-report-theme-public-2026-12-24/after-release-1280.webp) | [after](run-report-theme-public-2026-12-24/after-release-390.webp) |
| Creator | [after](run-report-theme-public-2026-12-24/after-creator-1280.webp) | [after](run-report-theme-public-2026-12-24/after-creator-390.webp) |
| Genre | [after](run-report-theme-public-2026-12-24/after-genre-1280.webp) | [after](run-report-theme-public-2026-12-24/after-genre-390.webp) |
| Chart | [after](run-report-theme-public-2026-12-24/after-chart-1280.webp) | [after](run-report-theme-public-2026-12-24/after-chart-390.webp) |
| Search | [after](run-report-theme-public-2026-12-24/after-search-1280.webp) | [after](run-report-theme-public-2026-12-24/after-search-390.webp) |
| Discover (only its title changed) | [after](run-report-theme-public-2026-12-24/after-discover-1280.webp) | [after](run-report-theme-public-2026-12-24/after-discover-390.webp) |

All 63 screenshots, before and after, are in `docs/claude/run-report-theme-public-2026-12-24/` (names in §9). The covers in them are
drawn for the test; no real artwork.

## 1. What was built

| Phase | Change | Commit |
|---|---|---|
| A | The record: a cover as a sleeve with its disc behind it, and rings of light that turn only while that track plays | `32d6bdb` |
| B | The home page: one featured track, how it was made, Top 10 and Hype 10 as plates, staff picks and new tracks as crates | `76fb8d5` |
| C | Charts as a menu in the header; the footer in three groups | `4baf452`, `c267a1b` |
| D | The track page in the drawing's look; release, creator, genre, chart, search and Discover titles, records and strips of links | `176211b`, `d2fe83f` |
| E | The player bar as a plate, with round keys and two channel sliders; an unreadable red fixed in four places | `0fb8ef4` |
| F | The share image, the manual and the embed card in the site's colours | `8a6626a`, `232b568`, `13ad705` |
| Tests | Three older specs follow the new pages; an untyped cast removed; one test split | `2c0ed34`, `7dc77f9`, `97b4a4d` |
| Records | Decisions Log, `frontend.md`, `ui-reference`, `copy-placeholders`, this report, its screenshots and the prompt | the docs commit |

## 2. Motion on a slow phone

Measured on the built site: Chromium, 390 px, CPU slowed 6 times, 10 seconds, each case twice.

| Case | Page work in 10 s | Late frames |
|---|---|---|
| Nothing plays | about 0 s | 0% |
| Playing, rings turning | 1.34 and 1.36 s | 0% |
| Playing, rings still | 0.90 and 0.90 s | 0% |

The prompt allowed 5% more work; the turning rings cost about 50% more. **So below 800 px the rings light up but never turn, for
everyone (PD178).** From 800 px they turn while the track plays, stop where they are on pause, and never move under reduced motion.
The approved look had a blur on them. Side by side the softer mask looks the same, so there is no `filter: blur`.

With nothing playing, no element on any public page has a running animation (`e2e/home-front.spec.ts`, `e2e/public-pages-look.spec.ts`).

## 3. Contrast

axe can't read text on a gradient, so these were computed, and `pressingTheme.test.ts` holds them.

| Text or line | Page, lightest point | Same, on a ring | Plate, top | Channel | Minimum |
|---|---|---|---|---|---|
| foreground | 15.56 | 13.65 | 13.73 | 17.54 | 4.5 |
| muted-foreground | 7.50 | 6.58 | 6.61 | 8.45 | 4.5 |
| link | 14.78 | 12.97 | 13.03 | 16.65 | 4.5 |
| success-text ("No. 1 this week") | 13.39 | 11.74 | 11.81 | 15.09 | 4.5 |
| destructive-text | 8.59 | 7.54 | 7.58 | 9.68 | 4.5 |
| border, input | 4.66 | 4.09 | 4.11 | 5.25 | 3 |
| line-ai / line-person | 7.16 / 7.52 | 6.28 / 6.60 | 6.31 / 6.64 | 8.06 / 8.48 | 3 |

- **Sliders:** the green on its channel 15.09, the key's darkest grey on the channel 9.58. The light key against the green is 1.16, so its dark
  edge separates them (15.44). In forced colours, track, fill and key take three system colours (read from a picture in the test).
- **Embed card:** text 16.45, second line 7.93, ink on the button 13.14.
- **Manual:** every pair of its own is in `scripts/__tests__/userManual.test.ts`; the tightest is muted text on a hovered row, 5.62.
- **Bug fixed:** the player's error line, and icons on two e-mail pages and in the feedback dialog, used the button's red: 2.84 on this
  background. They now use the text red (9.08), and a test refuses the old one.

## 4. Sizes

| | `7bf8fd8` | This branch | Limit |
|---|---|---|---|
| Entry chunk (gzip) | 304.0 KB | 304.3 KB | 308 KB |
| Built CSS, all files | 112,511 bytes | 122,607 bytes | 129,387 (15% more) |
| Share image | 106,724 bytes | 277,660 bytes | 300 KB |

## 5. Tests

| Suite | Baseline (`7bf8fd8`) | This branch |
|---|---|---|
| Vitest | 2034 | 2121 |
| Playwright, dev server | 213 | 255 |
| Playwright, built site | 24 (four files) | 45 (five files) |
| Playwright, Linux container | | 255 |
| test:csp | 18 | 18 |
| .NET unit / integration | 2513 / 713 | 2514 / 713 |
| ESLint | 0 errors, 7 warnings | 0 errors, 7 warnings |
| `dotnet format` | clean | clean |

New files: `home-front.spec.ts`, `public-pages-look.spec.ts`, `user-manual.spec.ts`, `embed-card.spec.ts`; `RecordArt`, `TrackCrate`, `featuredTrack`, `LinkTabs` and
`userManual` unit tests. `/` makes the same five reads as before (asserted).

**Runs that weren't green the first time,** each looked at before going on:

- Tests of this change that were wrong (sound clip without ranges, a link name that occurs twice, a load wait of 5 s on a busy machine): fixed.
- Three older specs that this change made outdated, found by the first full run: `account-actions` looked for the home page's old sentence,
  `border-colours` used the header as its element without a border colour, and the shared mock answered a chart with a bare list, on which
  the new home page stops. The API always sends an object.
- Two axe tests in `account-actions` went over their 30 s limit in that run, with two tests at a time; alone they take 21 s. The full run was then
  repeated with one at a time, as in CI: 254 of 254 (255 now, as one axe test was split in two afterwards).
- **Linux container:** 250 of 254 with three tests at a time. Four ran out of their 30 s, none on a width; alone, all four pass. The full
  run was then repeated with one at a time (PD65): 255 of 255.

## 6. Deviations and choices the prompt left open

1. **Rings still on phones,** and no blur (§2).
2. **The featured track is kept once chosen** (PD179), so a retry can't swap it. With a slow Top 10 the first screen waits for it.
3. **Plate rows in a very narrow list** drop the cover and wrap their keys (PD180): at 390 px with 200% text they were 64 px too wide.
4. **The chart items' descriptions are hidden from the item's name** but still read as its description: axe asks that a name contain the
   text a person sees.
5. Grooves also on the track page; 36 px titles also on release and creator pages; the privacy and terms pages' `h2` in the headline
   face (PD182). The refund page is dormant, so it is untouched.
6. The detection meter's new fill also shows in the creator's own panel, which shares the component (PD183).
7. **The manual's search button** was named "Search manual" but read "Search Ctrl+K", which axe refused (it was so before). It now
   reads "Search manual", and the key hint is hidden on phones.
8. **The list of parts on the track page** follows its own box, not the window, so it fits a phone at 200% text.
9. **The player test's audio server answers ranges** as R2 does; without them Chromium can't seek.
10. **`ci.yml` still says the built-site step runs four files.** It runs five. Only the comment is wrong, and the prompt's §9 keeps this
    branch out of `.github/`.

## 7. Benchmarks

| Pattern | Source | Before | After |
|---|---|---|---|
| Track page: cover, title, play and facts on the first screen | Beatport and Traxsource, captured live on 2026-11-28 (`ui-reference` §6) | Partial | Present, without queue, waveform and "Embed" |
| Embeds carry the site's look | Bandcamp lets the player's colour be set ([help](https://get.bandcamp.help/en/articles/15263071-how-do-i-create-a-bandcamp-embedded-player)); SoundCloud's widget has a `color` ([oEmbed](https://developers.soundcloud.com/docs/oembed)) | Partial | Present for colours |
| One player bar at the bottom | Desktop's reading, not checked again | Present | Present |
| Charts or genres from the header | Beatport's Genres menu (Desktop's source) | Partial | Present for charts; a genre menu is out of scope |
| Declared beside detected | none found | Known divergence | the same |

**Not confirmed live:** on 2026-12-24 Beatport (HTTP 403) and Bandcamp (a challenge page) refused an automated visit, so today's track
pages weren't seen. Bandcamp's track page is Desktop's reading.

## 8. Help surfaces

- **B:** `catalog-home` rewritten for the new home page; `listener-ai-labels` says where the lines are now. In Help and in the manual.
- **C:** `listener-charts` step 1; one more tip in `catalog-home` (the footer's links).
- **D:** `listener-preview-player` ("under the title"), and the articles that name Share, Copy link and Report. The four tour anchors on the
  track page still point at one visible element each.
- **E:** no Help change: every control keeps its name and place.
- **F:** no Help change: no article mentioned the manual's theme button.

## 9. Screenshots

`before-<name>-<width>.webp` is `7bf8fd8`, `after-<name>-<width>.webp` this branch, at 1280 and 390: `home-no1`, `home-playing`, `home-pick`, `home-empty`,
`track`, `track-nopreview`, `release`, `creator`, `genre`, `chart`, `discover`, `search`, `charts-menu`, `player`, `manual`; plus `embed`, and
`og-image` before (after: `frontend/public/og-image.png`).

## 10. Known gaps

- **At 200% text on a 390 px phone two lists are still wider than the screen:** chart rows by 154 px, release rows by 42 px, exactly as before this
  branch. The same rows on search pages can be 14 px too wide. The track and creator pages had it too (66 and 162 px); they fit now.
- **The featured track rewards faked plays** once plays count (PD159). Plays don't count today (`Plays:IngestionEnabled` is off); the charts'
  fraud filters come before this when they do.
- **On phones the header still has no Charts** (hidden there before this branch too). The footer's "Listen" group and the home page link to them.
- The site header can hold the old width's styles for one frame after a resize across 400 px, before and after this branch. Nobody
  sees it; tests have to wait two frames.
- Crates scroll sideways, and Back doesn't restore how far (D67 §7).
- Checked in Chromium only, like the whole suite. The sliders' Firefox rules are written but were not seen in Firefox.
- Sign-in, account and creator areas (D65), the admin area (D66), e-mails and dormant modules keep their look.

## 11. Open decisions

- **For Phi:** the undrawn pages in §0.
- **For Marketing:** the new strings, rows 26 to 31 of `copy-placeholders-2026-11-28.md`, and the share image.
- **For Legal, unchanged:** how close a design may come to a competitor's.

## 12. Verify locally

```bash
cd frontend && pnpm install --frozen-lockfile
pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle
pnpm test:e2e:built                    # on Windows with 4173 reserved: PLAYWRIGHT_BUILT_PORT=5095
pnpm exec playwright test && pnpm test:csp
node scripts/generate-og-image.mjs     # redraws public/og-image.png
cd .. && dotnet build SynthCrate.slnx -c Release && dotnet test tests/SynthCrate.UnitTests -c Release --no-build
```

By hand: open `/` signed out and press the green key. The rings turn; press again and they stop where they are.
