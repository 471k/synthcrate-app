# Run report: five lines, how each track was made (D58, PD130–PD133)

Prompt: `docs/claude/overnight-prompt-five-lines-2026-12-16.md` (Desktop's D58). Run by Claude Code on 2026-12-16 at 23:20 to
2026-12-17 at 02:20 (Europe/Paris), fully autonomous. Branch `feat/five-lines-2026-12-16`, from
`3b23384` (#80). Decisions: PD130–PD133 recorded; D58-C1 to D58-C9. No STOP. Pushed after this commit, one PR, not merged (Phi merges); its number and checks are in
`claude-shared\handoffs\code-instructions-desktop-2026-12-16b.md`.

## 1. What was built

| # | Phase | Change | Commit |
|---|---|---|---|
| 1 | A | `ProvenanceOriginCode` (`Application/Tracks`): the five origins as one string in `PART_ORDER`, A/S/H/N, null without provenance. `partOrigins` as the last optional member of `ChartTrackResponse` and `PublicReleaseTrackResponse` (the release page's tracks feed `TrackRow` too). The chart projection reads the five origin columns in the same single query; `ChartTracks.Map` and the SEO release mapping compose it from the loaded provenance. No migration, no endpoint, no new authorization | `4f56962` |
| 2 | B | Tokens `--color-line-ai`, `--color-line-person` (light and dark, in `@theme`, the dark `:root`, and both After Hours blocks, each with its measured contrast). `provenanceLinePaths.ts` (pure helpers: parse, stroke widths, seeded wobble, AI-assisted runs, ticks), `ProvenanceLines` (five lanes), `ProvenanceLine` (one lane, or a faint rule when unset), `ProvenanceLinesKey` | `ffd4359` |
| 3 | C | `TrackRow`: a Parts column (first, `w-24`; the strip 40 × 96 px, pitch 8) from page-lg where the list has it; below page-lg, in compact rows and on lists without the column, the strip under the creator line (35 px, pitch 7, the text column's width). `TrackRowSkeleton` reserves it. `RowProvenance` lists the five parts in words. Discover and the charts show the key before the list. Charts and creator pages: `COLUMNS_WITHOUT_PARTS` (D58-C3). Forced colours: `CanvasText` (D58-C5) | `e709018` |
| 4 | C | Help: `listener-ai-labels` (new step 3, the five lines; step 1 corrected; step 2 names the parts), `listener-charts` (row step, new tip on the key); the manual mirrors both | `b2cc89a` |
| 5 | D | Track page: each declared part's line in a second `<dd>`, aria-hidden, beside the value from `sm`, under it below (D58-C7); seeded by the track id. Listener tour step "How it was made" before "AI detection". Help `listener-ai-labels` step 5 and the manual | `f1e9cd3` |
| 6 | E | `ProvenanceForm`: a live five-lines preview under the selects (aria-hidden; `LiveLabel` stays the announced text; the same watched values, no state, no effect). Help `creator-ai-provenance` and `creator-upload-track` gain one step each; the manual mirrors them | `3712c34` |
| 7 | — | Playwright: rows at 1280 and 390, chart rows, forced colours, overflow at four widths, axe on Discover, charts, catalog pages, the track page and the form; the Discover density guards and the Sort alignment checks (D58-C6) | `2954bfc` |
| Records | — | Decisions Log PD130–PD133 and D58-C1 to C9, the Feature Module Map row, `frontend.md` "Five lines", this report and its screenshots, the prompt copy | this commit |

Not touched: the After Hours palette's existing values, `AppThemeScope`, chrome, typography and layout (PD130);
`classifyParts`, the labels, the four validation messages, the declared/detected split, AI detection; authorization,
`OwnershipGuard`, the visibility rule, query filters, migrations; nginx, the CSP, `TrackGenre.test.tsx`; the dormant
modules. No package. No inline style. No new raw palette class (raw-palette guard: 198 allowlisted, unchanged).

## 2. Step 1: the line colours measured first

Each candidate drawn as a non-text stroke (WCAG 1.4.11, 3:1) on every ground the lines can sit on, before any code
change. Method (D58-C8): a probe page drawing 1 px borders in each candidate inside the real After Hours scope and
outside it, measured with the border mode of `scripts/measure-rendered-contrast.ts` (computed colour, canvas
normalisation, compositing over the effective background, WCAG 2.x luminance); one ground is a real hovered Discover row.
Script and full output: `claude-shared/handoffs/d58-five-lines/step1.ts`, `step1.md`.

| Scheme | Scope | Ground | Ground colour | Line | Ratio | >= 3:1 |
|---|---|---|---|---|---|---|
| light | After Hours | real hovered Discover row | #F1EDE2 | --color-line-ai #0B57C9 | 5.56:1 | Pass |
| light | After Hours | real hovered Discover row | #F1EDE2 | --color-line-person #B93800 | 4.93:1 | Pass |
| light | After Hours | canvas (--color-background) | #F5F1E8 | --color-line-ai #0B57C9 | 5.78:1 | Pass |
| light | After Hours | canvas (--color-background) | #F5F1E8 | --color-line-person #B93800 | 5.13:1 | Pass |
| light | After Hours | surface (--color-card) | #FFFDF7 | --color-line-ai #0B57C9 | 6.41:1 | Pass |
| light | After Hours | surface (--color-card) | #FFFDF7 | --color-line-person #B93800 | 5.69:1 | Pass |
| light | After Hours | muted (--color-muted) | #EBE5D9 | --color-line-ai #0B57C9 | 5.20:1 | Pass |
| light | After Hours | muted (--color-muted) | #EBE5D9 | --color-line-person #B93800 | 4.61:1 | Pass |
| light | After Hours | accent (--color-accent) | #EEE7FA | --color-line-ai #0B57C9 | 5.42:1 | Pass |
| light | After Hours | accent (--color-accent) | #EEE7FA | --color-line-person #B93800 | 4.81:1 | Pass |
| light | After Hours | row hover (bg-muted/40 on canvas) | #F1EDE2 | --color-line-ai #0B57C9 | 5.56:1 | Pass |
| light | After Hours | row hover (bg-muted/40 on canvas) | #F1EDE2 | --color-line-person #B93800 | 4.93:1 | Pass |
| light | After Hours | muted/50 on surface (provenance form label box) | #F5F1E8 | --color-line-ai #0B57C9 | 5.78:1 | Pass |
| light | After Hours | muted/50 on surface (provenance form label box) | #F5F1E8 | --color-line-person #B93800 | 5.13:1 | Pass |
| light | After Hours | popover (row panel) | #FFFDF7 | --color-line-ai #0B57C9 | 6.41:1 | Pass |
| light | After Hours | popover (row panel) | #FFFDF7 | --color-line-person #B93800 | 5.69:1 | Pass |
| light | unscoped fallback | canvas (--color-background) | #FFFFFF | --color-line-ai #0B57C9 | 6.52:1 | Pass |
| light | unscoped fallback | canvas (--color-background) | #FFFFFF | --color-line-person #B93800 | 5.79:1 | Pass |
| light | unscoped fallback | surface (--color-card) | #FFFFFF | --color-line-ai #0B57C9 | 6.52:1 | Pass |
| light | unscoped fallback | surface (--color-card) | #FFFFFF | --color-line-person #B93800 | 5.79:1 | Pass |
| light | unscoped fallback | muted (--color-muted) | #F4F4F5 | --color-line-ai #0B57C9 | 5.93:1 | Pass |
| light | unscoped fallback | muted (--color-muted) | #F4F4F5 | --color-line-person #B93800 | 5.27:1 | Pass |
| light | unscoped fallback | accent (--color-accent) | #F4F4F5 | --color-line-ai #0B57C9 | 5.93:1 | Pass |
| light | unscoped fallback | accent (--color-accent) | #F4F4F5 | --color-line-person #B93800 | 5.27:1 | Pass |
| light | unscoped fallback | row hover (bg-muted/40 on canvas) | #FBFBFB | --color-line-ai #0B57C9 | 6.30:1 | Pass |
| light | unscoped fallback | row hover (bg-muted/40 on canvas) | #FBFBFB | --color-line-person #B93800 | 5.59:1 | Pass |
| light | unscoped fallback | muted/50 on surface (provenance form label box) | #F9F9FA | --color-line-ai #0B57C9 | 6.20:1 | Pass |
| light | unscoped fallback | muted/50 on surface (provenance form label box) | #F9F9FA | --color-line-person #B93800 | 5.50:1 | Pass |
| light | unscoped fallback | popover (row panel) | #FFFFFF | --color-line-ai #0B57C9 | 6.52:1 | Pass |
| light | unscoped fallback | popover (row panel) | #FFFFFF | --color-line-person #B93800 | 5.79:1 | Pass |
| dark | After Hours | real hovered Discover row | #211D26 | --color-line-ai #5AA9FF | 6.73:1 | Pass |
| dark | After Hours | real hovered Discover row | #211D26 | --color-line-person #FF8A4D | 7.08:1 | Pass |
| dark | After Hours | canvas (--color-background) | #19161D | --color-line-ai #5AA9FF | 7.29:1 | Pass |
| dark | After Hours | canvas (--color-background) | #19161D | --color-line-person #FF8A4D | 7.66:1 | Pass |
| dark | After Hours | surface (--color-card) | #211D26 | --color-line-ai #5AA9FF | 6.74:1 | Pass |
| dark | After Hours | surface (--color-card) | #211D26 | --color-line-person #FF8A4D | 7.09:1 | Pass |
| dark | After Hours | muted (--color-muted) | #2D2834 | --color-line-ai #5AA9FF | 5.84:1 | Pass |
| dark | After Hours | muted (--color-muted) | #2D2834 | --color-line-person #FF8A4D | 6.14:1 | Pass |
| dark | After Hours | accent (--color-accent) | #332A40 | --color-line-ai #5AA9FF | 5.53:1 | Pass |
| dark | After Hours | accent (--color-accent) | #332A40 | --color-line-person #FF8A4D | 5.82:1 | Pass |
| dark | After Hours | row hover (bg-muted/40 on canvas) | #211D26 | --color-line-ai #5AA9FF | 6.73:1 | Pass |
| dark | After Hours | row hover (bg-muted/40 on canvas) | #211D26 | --color-line-person #FF8A4D | 7.08:1 | Pass |
| dark | After Hours | muted/50 on surface (provenance form label box) | #28232D | --color-line-ai #5AA9FF | 6.28:1 | Pass |
| dark | After Hours | muted/50 on surface (provenance form label box) | #28232D | --color-line-person #FF8A4D | 6.61:1 | Pass |
| dark | After Hours | popover (row panel) | #211D26 | --color-line-ai #5AA9FF | 6.74:1 | Pass |
| dark | After Hours | popover (row panel) | #211D26 | --color-line-person #FF8A4D | 7.09:1 | Pass |
| dark | unscoped fallback | canvas (--color-background) | #09090B | --color-line-ai #5AA9FF | 8.10:1 | Pass |
| dark | unscoped fallback | canvas (--color-background) | #09090B | --color-line-person #FF8A4D | 8.52:1 | Pass |
| dark | unscoped fallback | surface (--color-card) | #09090B | --color-line-ai #5AA9FF | 8.10:1 | Pass |
| dark | unscoped fallback | surface (--color-card) | #09090B | --color-line-person #FF8A4D | 8.52:1 | Pass |
| dark | unscoped fallback | muted (--color-muted) | #27272A | --color-line-ai #5AA9FF | 6.07:1 | Pass |
| dark | unscoped fallback | muted (--color-muted) | #27272A | --color-line-person #FF8A4D | 6.38:1 | Pass |
| dark | unscoped fallback | accent (--color-accent) | #27272A | --color-line-ai #5AA9FF | 6.07:1 | Pass |
| dark | unscoped fallback | accent (--color-accent) | #27272A | --color-line-person #FF8A4D | 6.38:1 | Pass |
| dark | unscoped fallback | row hover (bg-muted/40 on canvas) | #151517 | --color-line-ai #5AA9FF | 7.40:1 | Pass |
| dark | unscoped fallback | row hover (bg-muted/40 on canvas) | #151517 | --color-line-person #FF8A4D | 7.78:1 | Pass |
| dark | unscoped fallback | muted/50 on surface (provenance form label box) | #19191B | --color-line-ai #5AA9FF | 7.18:1 | Pass |
| dark | unscoped fallback | muted/50 on surface (provenance form label box) | #19191B | --color-line-person #FF8A4D | 7.55:1 | Pass |
| dark | unscoped fallback | popover (row panel) | #09090B | --color-line-ai #5AA9FF | 8.10:1 | Pass |
| dark | unscoped fallback | popover (row panel) | #09090B | --color-line-person #FF8A4D | 8.52:1 | Pass |


**60 pairs; lowest 4.61:1 (light person line on After Hours muted); none under 3:1.** No STOP. The text-free strokes
never carry text, so 4.5:1 doesn't apply; every pair clears it anyway.

Colour is one cue of three (PD133). The two colours have nearly equal lightness (L\* 40 and 46 light, 68 and 69 dark),
so weight (AI 0.6 px, person 1.45 px) and shape (straight, hand-drawn) carry the difference in greyscale, for colour-blind
readers and under forced colours.

### 2b. The lines as rendered: the thin AI line is fainter than its colour

The screenshots showed the thin AI lines paler than their token, so the rendered pixels were measured too (after the
build; `claude-shared/handoffs/d58-five-lines/rendered.mjs`): for each lane of a Discover row drawn all-AI and all-person,
the pixel with the highest contrast against the row's ground, at device scale 1 and 2, in the Parts column (1280) and
stacked (390), After Hours light and dark:

| Scheme | DPR | Where | Line | Ground | Lowest lane (best pixel) | Lanes |
|---|---|---|---|---|---|---|
| light | 1 | column | ai | #f5f1e8 | 1.59:1 | 1.59#afc3df 1.59#afc3df 1.59#afc3df 1.59#afc3df 1.59#afc3df |
| light | 1 | column | person | #f5f1e8 | 5.13:1 | 5.13#b93800 5.13#b93800 5.13#b93800 5.13#b93800 5.13#b93800 |
| light | 1 | stacked | ai | #f5f1e8 | 2.71:1 | 2.71#6a95d6 2.71#6a95d6 2.71#6a95d6 2.71#6a95d6 2.71#6a95d6 |
| light | 1 | stacked | person | #f5f1e8 | 4.75:1 | 4.75#bc420c 5.13#b93800 5.13#b93800 5.13#b93800 5.13#b93800 |
| light | 2 | column | ai | #f5f1e8 | 2.29:1 | 2.29#7fa3d9 2.29#7fa3d9 2.29#7fa3d9 2.29#7fa3d9 2.29#7fa3d9 |
| light | 2 | column | person | #f5f1e8 | 5.13:1 | 5.13#b93800 5.13#b93800 5.13#b93800 5.13#b93800 5.13#b93800 |
| light | 2 | stacked | ai | #f5f1e8 | 2.29:1 | 2.29#7fa3d9 2.29#7fa3d9 2.29#7fa3d9 2.29#7fa3d9 2.29#7fa3d9 |
| light | 2 | stacked | person | #f5f1e8 | 5.13:1 | 5.13#b93800 5.13#b93800 5.13#b93800 5.13#b93800 5.13#b93800 |
| dark | 1 | column | ai | #19161d | 1.73:1 | 1.73#2c4160 1.73#2c4160 1.73#2c4160 1.73#2c4160 1.73#2c4160 |
| dark | 1 | column | person | #19161d | 7.66:1 | 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d |
| dark | 1 | stacked | ai | #19161d | 3.35:1 | 3.35#406da3 3.35#406da3 3.35#406da3 3.35#406da3 3.35#406da3 |
| dark | 1 | stacked | person | #19161d | 6.95:1 | 6.95#f3834a 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d |
| dark | 2 | column | ai | #19161d | 2.76:1 | 2.76#39608e 2.76#39608e 2.76#39608e 2.76#39608e 2.76#39608e |
| dark | 2 | column | person | #19161d | 7.66:1 | 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d |
| dark | 2 | stacked | ai | #19161d | 2.76:1 | 2.76#39608e 2.76#39608e 2.76#39608e 2.76#39608e 2.76#39608e |
| dark | 2 | stacked | person | #19161d | 7.66:1 | 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d 7.66#ff8a4d |

- **The person line renders at its colour** (4.75:1 or more). **The 0.6 px AI line doesn't:** anti-aliasing spreads it
  over one or two pixel rows at partial coverage, so it renders at 1.59–3.35:1, under 3:1 in 7 of 8 cases, including
  2× screens.
- WCAG 1.4.11 is evaluated on the specified colours, which pass (§2), so this is **not the prompt's STOP**. The
  Understanding document for 1.4.11 warns of exactly this case and calls avoiding particularly thin lines best practice.
- Measured alternatives (the same script, the AI stroke width overridden in the page only; nothing changed in the repo):
  at **0.8 px** the AI line renders 3.61–5.05:1 everywhere except the 1× Parts column (1.92 light, 2.20 dark); at
  **1 px**, 5.78:1 light and 7.29:1 dark everywhere except the 1× Parts column (2.29, 2.76). In the column, pitch 8
  puts each lane's centre on a whole pixel, so a 1 px line straddles two pixel rows at half coverage; offsetting the lanes
  by half a pixel would fix that. The weight ratio (person 1.45 px) would shrink from 2.4× to 1.45× at 1 px.
- Not changed: the weights are Desktop's design (PD133). Open decision 1 (§6) and D58-C9.

## 3. Rows: heights and which lists got the column

Row heights (row box including its 1 px hairline), measured in Playwright with rows carrying `partOrigins`:

| List | 1280 before | 1280 after | 390 before | 390 after |
|---|---|---|---|---|
| Discover, genre, search (table) | 57 | 57 (Parts column) | 57 | 92 (strip under the creator) |
| Release (table, no creator line) | 57 | 57 (Parts column) | 57 | 76 |
| Charts (table, no column) | 57 | 92 | 57 | 92 |
| Creator page (table, no column, no creator line) | 57 | 76 | 57 | 76 |
| Home rails, search compact list | 57 | 92 | 57 | 92 |
| Any list, track without `partOrigins` | 57 | 57 | 57 | 57 |

Text column at page-lg with a 96 px Parts column (measured at 1100 and 1280): Discover 448/500, search 448/500, release
412/412, genre 272/272, a chart 20/20, a creator page 116/116. D48-C2 keeps a title column at 9.5rem (152 px) or more,
so **charts and creator pages don't get the column** (D58-C3); their strip goes under the creator line at every width.

| Caller | Column | Where the lines are |
|---|---|---|
| `DiscoverPage` (table) | yes | Parts from page-lg, under the creator below |
| `SearchPage` (table) | yes (default columns) | Parts from page-lg, under the creator below |
| `PublicReleasePage` | yes (`parts`, `length`) | Parts from page-lg, under the title below |
| `PublicGenrePage` | yes (`parts`, `released`, `length`) | Parts from page-lg, under the creator below |
| `ChartPage` (all charts) | no (`COLUMNS_WITHOUT_PARTS`) | under the creator at every width |
| `PublicCreatorPage` | no (`COLUMNS_WITHOUT_PARTS`) | under the title at every width |
| `HomePage` rails, `SearchPage` compact | n/a (compact) | under the creator |

Discover at 1280×900 still shows 10 whole rows unfiltered and 9 filtered (PD40); the key moves the list down 24 px
(D58-C6).

## 4. Screenshots

Taken on the running app (`start.sh`: real API, plain Vite, dev auto sign-in as the demo creator), After Hours light
and dark, 1280 × 900 and 390 × 900. The local seed has one published track and an empty chart, so **Discover and the
chart rows are mocked** in the page (eight tracks with varied origins: AAAAH, HHHSH, SASAA, AHSNH, HHNHH, AAAAA,
SSSSS, HAHAS); the track page (`/track/ef10-check-track`, declared SASAA) and the form
(`/creator/tracks/dbffeda7-…`) are real. Files in `docs/claude/run-report-five-lines-2026-12-16/`:

| Surface | Light 1280 | Light 390 | Dark 1280 | Dark 390 |
|---|---|---|---|---|
| Discover (key, Parts column / strip under the creator) | `light-discover-1280.png` | `light-discover-390.png` | `dark-discover-1280.png` | `dark-discover-390.png` |
| Top 100 chart (key, strip under the creator) | `light-chart-1280.png` | `light-chart-390.png` | `dark-chart-1280.png` | `dark-chart-390.png` |
| Track page ("Declared by the creator") | `light-track-1280.png` | `light-track-390.png` | `dark-track-1280.png` | `dark-track-390.png` |
| Provenance form (live preview) | `light-form-1280.png` | `light-form-390.png` | `dark-form-1280.png` | `dark-form-390.png` |

Seen in them: the key on one line at 1280 and wrapping at 390; the Parts column aligned with its header; the chart's
strip under the creator line at 390 (the chart's title column was already 90 px at 390, D48); the track page's lines in
a third column at 1280; the form's preview between the last select and the label box. The thin AI lines are visibly
paler than the person lines (§2b).

## 5. Deviations from the prompt

1. **File name:** `provenanceLinePaths.ts`, not `provenanceLines.ts` (D58-C1): it differs from `ProvenanceLines.tsx`
   only in case, which TypeScript refuses on Windows and macOS.
2. **Step 1 method:** a probe page with the script's border-mode measurement rather than the script itself, because the
   candidates weren't in the CSS yet and the script has a fixed page list (D58-C8). Same algorithm and formula.
3. **Charts and creator pages have no Parts column** (D58-C3). The prompt asked for the column "where a list has
   columns"; a chart's title column would be 20 px wide. Their lines are under the creator line instead, so a chart
   row at 1280 is 92 px, not 57.
4. **Forced colours needed a class** (D58-C5): Chromium doesn't force `color` inside an SVG, so `currentColor` kept
   the line colours; the strokes now take `CanvasText` there.
5. **Track page markup** (D58-C7): each line is in its own `<dd aria-hidden>` (a `<dl>` may not contain a bare `<svg>`).
6. **Discover's density guards** moved by the key's 24 px (D58-C6); the prompt didn't mention them.
7. **Help step 1 of `listener-ai-labels`** said chart rows "show the title only"; that was already untrue and is now
   corrected along with the five-lines step.

## 6. Open decisions (for Phi)

1. **The thin AI line renders under 3:1** (§2b, D58-C9). The colours pass WCAG as evaluated, but a 0.6 px stroke
   renders at 1.59–3.35:1. Options: keep 0.6 px (the design as drawn); 0.8 px; or 1 px with half-pixel lane offsets
   (full colour everywhere, weight ratio 1.45×). A one-constant change (`THIN_STROKE`) plus the offset; Desktop should
   redraw the weights if it changes.
2. **The column word**, "Parts" (D58-C2). A one-line change in `COLUMN_LABEL`.
3. **A track without provenance draws nothing** (D58-C4): no strip, an empty cell, no "not set". The local seed has one published track, with provenance (SASAA), and every
   published track needs provenance to publish, so locally no row lacks it; production data isn't known here. Accept, or ask for
   DA1's dash in the cell.
4. **Charts and creator pages without the column** (D58-C3): accept, or ask for a narrower column (for example 64 px at
   pitch 6) and reconsider D48-C2's floor.
5. **Cached responses** (PD132): a chart or SEO response cached before this change has no `partOrigins` for up to its
   max-age (300 s and 600 s); its rows draw no lines until it expires. Nothing to do unless that matters at deploy.
6. **Industry comparison** (CLAUDE.md rule 6). Spotify's AI credits (on the DDEX standard, beta) show AI involvement
   per contribution: lyrics, vocals, instrumentals and production, voluntarily disclosed through labels and distributors
   ([Spotify](https://newsroom.spotify.com/2025-09-25/spotify-strengthens-ai-protections/),
   [MBW](https://www.musicbusinessworldwide.com/spotify-to-show-ai-tags-in-song-credits-where-artists-have-chosen-to-disclose-through-their-label-or-distributor/)).
   Apple Music's Transparency Tags (March 2026) cover artwork, track, composition and music video, also declared by
   distributors ([9to5Mac](https://9to5mac.com/2026/03/04/apple-music-introduces-metadata-tags-to-disclose-ai-generated-content/),
   [MBW](https://www.musicbusinessworldwide.com/apple-music-launches-ai-transparency-tags/)). Deezer tags albums with fully
   AI tracks from its own detection ([Deezer](https://newsroom-deezer.com/2025/06/deezer-launches-worlds-first-ai-tagging-system-for-music-streaming/));
   Bandcamp bans music made "wholly or in substantial part" by AI ([Bandcamp](https://blog.bandcamp.com/2026/01/13/keeping-bandcamp-human)).
   SynthCrate's five parts match Spotify's split and are finer than Apple's track/composition, and the five lines show
   them in the list itself, where the others keep them in credits or a tag. **Gap, flagged:** no part covers the
   artwork (Apple's artwork tag); a cover-art declaration would be a sixth part and a provenance change, out of scope here.

## 7. Tests

| Suite | Baseline (`3b23384`) | Branch | Delta |
|---|---|---|---|
| Unit | 2414 | 2425 | +11 (`ProvenanceOriginCodeTests`) |
| Integration | 672 | 673 | +1 (`TheFivePartOrigins_ReachEveryRowSurface…`; browse, search and payload tests extended) |
| Vitest | 1931 (177 files) | 1978 (179 files) | +47 |
| Playwright (both projects) | 348 | 362 | +14 |
| CSP (`test:csp`) | 16 | 16 | |
| tsc, lint | clean, 0 errors / 7 warnings | clean, 0 errors / 7 warnings | |
| Raw palette | ok (198) | ok (198) | |
| Bundle (entry, gzip) | 299.7 KB | 300.1 KB | +0.4 KB, budget 325 KB |
| `dotnet format --verify-no-changes` | ok | ok | |

New and changed tests: `ProvenanceOriginCodeTests`; `PublicTrackRowPayloadTests` (every row surface, declared order,
null without provenance); browse and search endpoint tests; `provenanceLinePaths.test.ts` (parse, widths, cap,
wobble bound, seed stability, assisted runs, ticks, no `Math.random`); `ProvenanceLines.test.tsx`; `TrackRow.test.tsx`
(column, stacked strip, no strip without `partOrigins`, panel words, skeleton); `DiscoverPage.test.tsx`;
`PlayPages.test.tsx`; `TrackOriginBlock.test.tsx`; `ProvenanceForm.test.tsx` (preview follows each choice, unset
lanes, aria-hidden); `listenerTour.test.ts`; e2e `track-row-tag.spec.ts` (+5), `public-page-breakpoints.spec.ts` (+1),
`accessibility.spec.ts` (+1, fixtures carry `partOrigins`), `provenance-v2.spec.ts` (preview), `discover-ai-use.spec.ts`.

The full suite (`claude-shared/handoffs/d56-border-check/suite.sh`) ran once on the branch at 01:00–01:31, every
step green, no rerun (PD65 not triggered).

## 8. Help surfaces

| Surface | Change |
|---|---|
| `helpContent.ts` `listener-ai-labels` | Step 1 corrected (chart rows leave the label out); step 2 names the parts; new step 3: the five lines; step 5: each part has its line on the track page |
| `helpContent.ts` `listener-charts` | Row step names the five lines; new first tip about the key |
| `helpContent.ts` `creator-ai-provenance`, `creator-upload-track` | One step each: the live preview |
| `user-manual/index.html` | The same five changes |
| `tours/listenerTour.ts` | "How it was made" before "AI detection" (`listener-provenance-lines`, track page only) |

## 9. Known gaps

- The thin AI line renders under 3:1 on screen (§2b); open decision 1.
- The lines are decorative and `aria-hidden`; the words are the accessible source (the row panel, the track page list,
  the form's selects and `LiveLabel`). A screen-reader user gets no summary of the five parts in the row itself.
- Charts and creator pages: taller rows (92 and 76 px) at desktop widths (D58-C3).
- The e2e suite runs against Vite dev; the lines have no production-only code.
- Responses cached before deploy carry no `partOrigins` until they expire (PD132).

## 9b. Not built (prompt §8), and one follow-up

Not built, as the prompt specified: solo and "play the five notes" (no stems; audio stays private, PD4); an artwork
lane (a product and Legal decision; see §6 item 6); a declared-versus-detected state on the lines (AD2: detection stays in
"Detected"); a reskin, a canvas renderer, an animated hero strip, the canvas's Home hero; any API field beyond
`partOrigins`.

**Follow-up proposal: filter by a single part** ("human vocals only", "a person wrote the lyrics"). Discover's filters
already include "AI use" (the classification). A per-part filter would need: a query parameter per part (or one
`part=Vocals:Human` pair), validated against `PART_ORDER` and `PartOrigin`; a composite index on the provenance part
columns used (today none of them is indexed for browsing); a decision on whether "AI-assisted" matches "AI" and
"person" searches; and a place in Discover's filter row, which the D53 density budget keeps tight (perhaps inside the
"AI use" select as grouped options). Sorting by a part has no natural order and isn't proposed. A decision for Phi; no
code here.

## 10. Verify locally

```bash
git checkout feat/five-lines-2026-12-16
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~ProvenanceOriginCode"
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~PublicTrackRowPayload|FullyQualifiedName~PublicTrackBrowse|FullyQualifiedName~CatalogSearch"
cd frontend
node node_modules/vitest/vitest.mjs run src/features/tracks src/features/public src/features/plays src/features/help
node node_modules/@playwright/test/cli.js test e2e/track-row-tag.spec.ts e2e/public-page-breakpoints.spec.ts e2e/accessibility.spec.ts e2e/provenance-v2.spec.ts e2e/discover-ai-use.spec.ts
cd .. && bash .claude/skills/run-synthcrate-app/start.sh   # then /discover, /charts/top-100, a track page, /creator/tracks/<id>
```
