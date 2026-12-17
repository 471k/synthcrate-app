# Overnight prompt: five lines, how each track was made (D58, 2026-12-16)

**Requester:** Phi, in the Claude Desktop design session of 2026-12-16 ("give instruction for code"). Phi answered two
questions in that session: scope = **"Lines inside the current theme"** (the After Hours violet theme and the page
chrome stay; only the five-lines component is new, with new tokens for light and dark); screens = **all four** (chart and
Discover rows, the track page, the creator provenance form, the phone chart row). Origin: the canvas "SynthCrate: five
lines" (private artifact, boards Home, Track, Phone, Upload, Phone chart). Facts read by Desktop from `main` `3b23384`,
2026-12-16 (read-only).
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing pushed.
**GitHub:** one branch. Push it and open one PR **only if** every local suite is green, §9 passes and no STOP was hit.
**Do not merge.** Phi merges (no PD grants a merge for this run). Never push to `main`, never force-push, never write a
closing keyword followed by `#<number>`. Dependabot PRs untouched.
**Deploying: not part of this run.** No production infrastructure; CD stays disabled (`docs/infra/cd.yml.inherited`).

```bash
git status --short          # first. Dirty → `chore: checkpoint before five-lines` commit, never a stash
git checkout main && git pull --ff-only && git checkout -b feat/five-lines-2026-12-16
git config core.hooksPath .githooks     # secret-scan hook, once per clone
```

## 0. Live-state check (STOP and report if it differs)
```bash
git fetch --prune origin
git rev-parse --short main            # 3b23384   (one ref per call)
git rev-parse --short origin/main     # 3b23384
git log --oneline -1 origin/main      # "Merge pull request #80 from 471k/fix/invalid-field-borders-2026-12-15"
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'
                                      # only Dependabot's (#56, #63, #74, #76); any PR by another author → STOP
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline** on `3b23384` (rerun once, one step after another): unit 2414, integration 672, Vitest 1931, Playwright 348,
`test:csp` 16, lint 0 errors / 7 warnings (raw-palette ok), entry 299.7 KB of 325 KB. Vite 8 allows one dev server per
project: stop any running one before Playwright starts its own, or set `PLAYWRIGHT_BASE_URL`.

## 1. Decisions
**Made by Phi in the design session, 2026-12-16 (record them in the Decisions Log; Desktop proposes the numbers
PD130–PD133 as below; open `docs/claude/architecture.md`, find the next free numbers, and use those if these are taken):**
- **PD130:** scope is the component only. The After Hours theme, page chrome, typography and layout stay. No full reskin.
- **PD131:** four surfaces: list rows (charts, Discover and every other `TrackRow` list), the track page, the creator
  provenance form, and the phone chart row.
- **PD132 (Desktop's design, within PD130):** the row DTO carries the five parts as one compact optional string,
  `partOrigins` (§3 Phase A). Public data only: the declared origins are already public on the track page.
- **PD133 (Desktop's design, within PD130):** colour is never the only cue. Three cues carry origin: colour, **weight**
  (person = heavy, AI = thin) and **shape** (person = hand-drawn, AI = straight). Colours are used for the lines only;
  text and chrome stay ink. The canvas measured blue and orange at nearly equal lightness (L* 56 vs 55, 1.04:1), which
  is why weight and shape exist.

**Already decided, don't reopen:** AS1/PV4 classification (`classifyParts`); PD38 (at least one part made by AI);
global catalog + ownership guards (2026-11-24); RTK Query for data; After Hours is the one theme scope
(`AppThemeScope`, pages never set `data-theme`); declared-versus-detected stays separate (AD2).

**Open (flag, never guess):**
- The column header word for the new list column (§3 Phase C proposes "Parts"). If the owner of copy wants another word, it
  is a one-line change; record what you used.
- Whether a track without provenance (`partOrigins` null) should show an empty placeholder or nothing. This prompt says
  nothing (§3 Phase C); flag it if you see such tracks in the seed.
- If a candidate line colour (§3 Phase B) measures under 3:1 on any ground → STOP and report the numbers; don't choose
  another colour yourself.

## 2. The design (from the canvas; the five-lines language)
Five fixed lines per track, in this order (the real `PART_ORDER` in `frontend/src/features/tracks/provenanceParts.ts`):
**Composition, Lyrics, Vocals, Instrumentation, PostProduction** (labels from `PART_SHORT_LABELS`, never new wording).
Four origins per line (`PartOrigin` = `"AiGenerated" | "AiAssisted" | "Human" | "NotApplicable"`):

| Origin | Code | Line |
|---|---|---|
| AiGenerated | `A` | straight, thin, `--color-line-ai` |
| Human | `H` | hand-drawn (a fixed wobble), heavy, `--color-line-person` |
| AiAssisted | `S` | alternating thin-AI and heavy-person runs along the line |
| NotApplicable | `N` | no line; two short end ticks in `currentColor` (ink) |

Weights: thin = `0.6`, heavy = `1.45` (CSS px at the strip's pitch), and **every stroke is capped at `0.52 × pitch`**
so adjacent heavy lines never touch (the canvas's first pass merged them in 48 px strips; the cap fixed it).
The line is **decorative and duplicates text**: it is `aria-hidden`; the information is always also available as words
(§3, each phase). No animation anywhere (no motion to reduce; no generative audio, see §8).

## 3. The change

### Phase A, backend: the row carries the five parts
**Today** (`3b23384`): `SynthCrate.Contracts/Responses/PlayResponses.cs` `ChartTrackResponse` has `Id, Title, Slug,
CreatorName, CreatorSlug, GeneratorName, CoverUrl, DurationMs, PublishedAt, GenreName, GenreSlug, VocalsMode,
AiClassification`. It is the row DTO for charts, Discover, genre, creator, home, search and staff picks; the frontend
mirror is `PublicCatalogTrack` (`frontend/src/features/tracks/tracks.types.ts:359`). `RowProvenance` receives only
`generatorName`, `vocalsMode`, `aiClassification`, so a row cannot draw the five lines today. The five origins exist on
`TrackProvenance` (`CompositionOrigin`, `LyricsOrigin`, `VocalsOrigin`, `InstrumentationOrigin`, `PostProductionOrigin`,
stored as strings via `HasConversion<string>`, `ProvenanceConfigurations.cs`).

**Target:**
- Add `string? PartOrigins` to `ChartTrackResponse`, as the last positional/init member, documented: "five characters in
  `PART_ORDER`: A = AI, S = AI-assisted, H = person, N = none; null when the track has no provenance".
- Add the same member to `PublicReleaseTrackResponse` (`SynthCrate.Contracts/Responses/SeoResponses.cs`) **only if** the
  release page's tracks feed `TrackRow` (open the release page's component and check; if they don't, leave it).
- A pure helper, in the folder where the existing provenance-to-DTO mapping lives (open `SynthCrate.Application/Tracks/`
  and `ChartQueries.cs`; don't invent a location), `ProvenanceOriginCode`, with explicit types and no `var` for
  non-obvious types. Mapping from the **real** domain enum in `SynthCrate.Domain/Provenance/ProvenanceParts.cs` (open
  it; don't reconstruct the names): AiGenerated→`A`, AiAssisted→`S`, Human→`H`, NotApplicable→`N`.
- `SynthCrate.Application/Charts/ChartQueries.cs`: the anonymous projection (about line 80, next to `Vocals =` and
  `Classification =`) selects the five origin columns; `ChartTracks.Map` (about line 124, `t.Provenance` is loaded)
  composes the code in memory. `SearchCatalogQuery.cs:91` goes through `ChartTracks.MapAllAsync`, so it is covered. Keep
  the query a single round trip: no N+1.
- `SeoQueries.cs` (about line 108) builds `PublicReleaseTrackResponse` the same way if the member is added.
- If chart or catalog responses are cached (Redis or output cache), check the cache key and serialisation: a nullable
  new member is backward compatible, but a cached payload without it must simply give a row with no strip. Record what
  you found. No in-memory cache (CLAUDE.md "Never").
- No new endpoint, no change to `.RequireAuthorization`, no AllowAnonymous row, no ownership change. The visibility rule
  (`CatalogVisibility.WherePubliclyVisible()`) is untouched.
- **Tests:** unit tests for `ProvenanceOriginCode` (all 4 origins, ordering, every position, a track whose five origins
  are all different). Integration tests (find the existing charts/discover endpoint tests under
  `tests/SynthCrate.IntegrationTests/Endpoints` and extend them): a seeded track returns its five-character code in the
  declared order; a track with no provenance returns `null`; an unpublished or hidden track still doesn't appear in a
  public list (extend the existing visibility test; don't add a new endpoint).
- **Help:** no Help change from this phase alone (no user surface until Phase C).
- **Benchmark:** the label that Deezer, Spotify and Apple Music Transparency Tags expose is track- or contributor-level;
  SynthCrate exposes **role level** (five roles) on every row. Divergence to record: SynthCrate is AI-only (PD38), so the
  label shows *degree*, not presence.
- **Commit:** `feat(catalog): chart and catalog rows carry the five part origins`

### Phase B, tokens and the component
**Tokens** (`frontend/src/index.css`; the After Hours blocks are at lines 237 and 277, the `@theme` light block and the
dark `:root` override are the fallbacks): add `--color-line-ai` and `--color-line-person`, registered in `@theme` so
`text-line-ai` and `text-line-person` exist. Every token needs a light and a dark value, with its contrast in a comment
(the file's convention). Desktop measured these candidates against the After Hours grounds (canvas, surface, muted,
accent; WCAG relative luminance):

| Token | Light (grounds `#F5F1E8 #FFFDF7 #EBE5D9 #EEE7FA`) | Dark (grounds `#19161D #211D26 #2D2834 #332A40`) |
|---|---|---|
| `--color-line-ai` | `#0B57C9`: 5.78, 6.41, 5.20, 5.42 | `#5AA9FF`: 7.29, 6.74, 5.84, 5.53 |
| `--color-line-person` | `#B93800`: 5.13, 5.69, 4.61, 4.81 | `#FF8A4D`: 7.66, 7.09, 6.14, 5.82 |

**Step 1, measure first (no code yet):** re-measure these four values on the **rendered** grounds with
`frontend/scripts/measure-rendered-contrast.ts` in its non-text (`border`) mode, in light and dark, inside the After
Hours scope and on the unscoped fallback grounds, plus on `bg-muted/40` row hover. Every pair must be **≥ 3:1**
(WCAG 1.4.11). Any pair under 3:1 → STOP, report the table. Put the table in the run report.
Note for the record: the pair is deliberately not distinguished by colour alone (PD133); in light the two have L* 40 vs
46, in dark 68 vs 69, so weight and shape carry origin.

**Component** (new files in `frontend/src/features/tracks/components/`; Tailwind only, **no inline `style`**, no new
package):
- `provenanceLines.ts`: pure helpers. `parsePartOrigins(code: string | null | undefined): PartOrigins | null` (valid only
  if it matches `^[ASHN]{5}$`, otherwise `null`), `originToCode` / `codeToOrigin`, and `linePath(origin, seed, width,
  pitch)`: deterministic path data. **No `Math.random`**: the wobble comes from a seeded noise function (seed = track id
  hash + part index) so the same track draws the same lines in every render and on every device, and the output is
  identical for crawlers.
- `ProvenanceLines.tsx`: `ProvenanceLines({ origins, seed, className })` draws the strip: one `<svg>` with
  `viewBox` for five lanes, `preserveAspectRatio="none"`, strokes with `vector-effect="non-scaling-stroke"` so widths
  stay in CSS px at any width; `aria-hidden="true"`, `focusable="false"`, `stroke="currentColor"` with the token class on
  each `<path>`/`<g>` (`text-line-ai`, `text-line-person`; `N` ticks use the inherited ink). Pitch and width from props
  with the sizes in Phase C. Stroke widths are SVG attributes, not `style`; confirm with `test:csp` that nothing needs a
  CSP relaxation (none should; if one does → STOP).
- `ProvenanceLine.tsx`: the same drawing for one lane (used in the track page's rows and the form), built on the same
  `linePath`.
- No `useEffect`, no `ResizeObserver`, no canvas (SVG is crawlable and works with JavaScript off).
- **Forced colours:** under `forced-colors: active` the strokes take the system text colour; weight and shape still
  separate AI from person. Check once with Playwright `forcedColors: "active"` and record it.
- **Tests (Vitest):** `parsePartOrigins` (valid, wrong length, wrong letters, null); `linePath` is deterministic (same
  input → same string); `S` alternates both classes; `N` draws no line, two ticks; the weight cap holds
  (`stroke ≤ 0.52 × pitch` for every origin at the row's pitch and the lane pitch); the component is `aria-hidden` and
  carries no inline style; the raw-palette guard (`frontend/scripts/__tests__/checkRawPalette.test.ts`) stays green.
- **Help:** none yet. **Benchmark:** WCAG 1.4.1 (colour not the only cue), 1.4.11 (non-text 3:1); cite the Understanding
  pages you used.
- **Commit:** `feat(ui): five-lines component and line colour tokens`

### Phase C, list rows (charts, Discover and every `TrackRow` list) and the phone chart row
**Today:** `frontend/src/features/tracks/components/catalog/TrackRow.tsx` renders an `<li>` (`relative flex min-h-14
items-center gap-3 px-3 py-1.5`), `RowProvenance` (the Sparkles toggletip), then `<div className="@container min-w-0
flex-1">` with the title link and the `row-ai-tag` ("Fully AI"/"AI-assisted" at ≥ 9.5rem), the creator line, and for
`variant === "table"` a `page-lg:flex` group of optional columns. `trackListContext.ts` has `TrackColumn = "genre" |
"released" | "length"`, `ALL_TRACK_COLUMNS`, `COLUMN_LABEL`, `COLUMN_CLASS` (`w-36`, `w-28`, `w-12 text-right`).
`TrackList.tsx` draws the aria-hidden header cells from `COLUMN_LABEL`. `TrackRowSkeleton.tsx` reserves the same
columns. `RowProvenance` takes `{ title, slug, generatorName, vocalsMode, aiClassification }`.

**Target:**
- `PublicCatalogTrack` gains `partOrigins?: string | null`; `TrackRowTrack` (the `Pick`/`Partial` in `TrackRow.tsx`)
  gains it too.
- **Table variant, from `page-lg`:** a new optional column `"parts"` in `TrackColumn`, added to `ALL_TRACK_COLUMNS`,
  `COLUMN_LABEL.parts = "Parts"` (open question, §1), `COLUMN_CLASS.parts = "w-24"`, placed first among the optional
  columns. The cell is `<ProvenanceLines>` at **pitch 8 px, 5 lanes = 40 px**, width 96 px, aria-hidden. A page lists
  only the columns its data has, so pages that don't pass `partOrigins` keep their columns unchanged (check each caller
  of `TrackList`: Discover, charts, genre, creator, release, home, search, staff picks; list which got the column and
  which didn't, with the reason).
- **Compact variant and phones (below `page-lg`):** the strip sits **under the creator line**, the full width of the text
  column, **pitch 7 px, 35 px tall**, with the title row above it. Record the row height before and after at 390 px.
  The row stays one `<li>` with one link target; the strip is not focusable and sits under the stretched link.
- The 44 px play/actions button, the provenance toggletip button, `min-h-14` on table rows and the stretched link are
  untouched.
- **Words for the lines (the strip is aria-hidden, so the words must exist):** the `RowProvenance` panel (the
  `role="group"` "How this track was made") gains a short list under the classification: the five parts with
  `PART_SHORT_LABELS` and `ORIGIN_SHORT_LABELS`, built from `partOrigins` when it parses. No new copy: the labels already
  exist. `RowProvenance` gets an optional `partOrigins` prop and renders the list only when it parses.
- `TrackRowSkeleton` reserves the strip's footprint in both variants (same height as a real row; no layout shift).
- **A key, once per list page**, before the list on Discover and the chart pages (the canvas learned the key must come
  first): one line, "Five lines per track." plus four small swatches (AI, person, AI-assisted, none) with visible text
  labels from `ORIGIN_SHORT_LABELS`; it is a real element (`<p>`/`<ul>`), not aria-hidden, and uses only tokens. Put it
  in a small `ProvenanceLinesKey` component; render it from the Discover and chart pages, not inside `TrackList`.
- **Track with `partOrigins` null:** no strip and no placeholder (open question §1: flag it if you meet one).
- **Tests:** Vitest `__tests__/TrackRow.test.tsx` (extend): renders the strip when `partOrigins` parses, none when null
  or malformed (`"AAH"`, `"XXXXX"`); the panel lists the five parts; no strip text is read twice by a screen reader
  (strip `aria-hidden`); skeleton heights equal row heights per variant. `TrackList` header shows "Parts" on `page-lg`.
  Playwright: extend `frontend/e2e/track-row-tag.spec.ts` (the strip is in the DOM at 1280 px and under the creator at
  390 px, row height as recorded), `public-page-breakpoints.spec.ts` (no horizontal overflow at 320/390/768/1280 on
  charts and Discover), `accessibility.spec.ts` (axe on charts and Discover in light and dark, 0 violations),
  `discover-ai-use.spec.ts` (still green).
- **Help (in this phase's definition of done):**
  - `frontend/src/features/help/helpContent.ts`: article `listener-ai-labels`: add one `steps` line ("Each row also
    draws five lines, one for the composition, lyrics, vocals, instruments and mixing and mastering: a thin straight
    blue line is AI, a heavy hand-drawn orange line is a person, a mix of both is AI-assisted, and no line means that part
    isn't in the track.") and make the existing first step's "Chart rows and other narrow rows show the title only" true
    (read it; rewrite it if the strip changed what rows show). Article `listener-charts`: one `tips` line pointing to the
    key.
  - `frontend/public/user-manual/index.html`: the same two edits in the `listener-ai-labels` and `listener-charts`
    sections (they mirror `helpContent.ts`; keep the `&quot;`/`&#x27;` escaping style).
  - Tour: no new step for rows (the listener tour already has Discover and Charts steps); say so in the run report.
- **Benchmark:** Beatport rows carry genre, key and BPM; SynthCrate's row carries *how it was made*, which has no Beatport
  equivalent (deliberate divergence). Deezer's and Spotify's AI labels are not role-level on a list row.
- **Commits:** `feat(catalog): five lines on track rows` · `docs(help): rows and charts explain the five lines`

### Phase D, the track page
**Today:** `PublicTrackPage.tsx` shows `ProvenanceBadge` and `TrackOriginBlock` ("How this track was made"). In
`ProvenanceBadge.tsx`, `DeclaredPart({ provenance, headingId })` renders the classification sentence, then
`<dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">` with `Generator`, then one `dt`
(`PART_SHORT_LABELS[p.part]`) / `dd` (`ORIGIN_SHORT_LABELS[p.origin]`, plus the optional `toolName`) per part from
`orderedParts(provenance.parts)`. `PublicProvenance.parts` already carries the five declarations, so **no backend change
is needed here**. `data-tour="listener-provenance-badge"` exists on the badge.

**Target:** keep the `<dl>` exactly as the text truth. Beside each part's `dd`, render `<ProvenanceLine>` (single lane,
aria-hidden, pitch 12 px) so each of the five rows carries its line, and above the `<dl>` a `ProvenanceLines` strip is
**not** added (no duplicate). The grid becomes three columns on `sm` and up (`auto 1fr` plus the line) and stays two
columns below `sm` with the line under the value. Add `data-tour="listener-provenance-lines"` on the `<dl>`.
- **Tests:** `__tests__/TrackOriginBlock.test.tsx` (extend): five lanes render, each matches its declared origin; the text
  rows are unchanged; a track with a `toolName` keeps its parenthesis; the detected part is unchanged.
  Playwright (`accessibility.spec.ts`): axe on a track page, light and dark.
- **Help:** `helpContent.ts` article `listener-ai-labels`, step 5 ("Then it lists the generator and its version, and how
  each part was made..."): append one sentence that each part also has a line, drawn as in the key. Same edit in
  `user-manual/index.html`. **Tour:** one new step in `frontend/src/features/help/tours/listenerTour.ts`, placed before
  "AI detection": `targetSelector: '[data-tour="listener-provenance-lines"]'`, title "How it was made", body "Each line
  is one part of the track. Thin and straight is AI, heavy and hand-drawn is a person, a mix is AI-assisted, no line
  means that part isn't in the track." The comment says "On a track page only; elsewhere the tour skips this step", as
  the neighbouring steps do. Check the tour component skips a missing target the way the report and AI-detection steps
  do.
- **Benchmark:** Apple Music's Transparency Tags (artwork, track, composition, music video) and Spotify's DDEX credits
  state AI involvement per role; SynthCrate's track page now states it per role in text and line.
- **Commit:** `feat(tracks): five lines on the track page`

### Phase E, the creator provenance form (live preview, real messages)
**Today:** `ProvenanceForm.tsx` (react-hook-form + zod) renders the five selects with `PART_ORDER.map(...)` inside
`<fieldset ... "How each part was made">` (about line 324), then `LiveLabel` ("This track will be labelled …", `aria-live`
polite), `errorItems`, `defaultsFrom`; `data-tour="creator-provenance-form"`. The four validation messages are the
mirrored `MESSAGES`:
- compositionRequired: "Every track has a composition: choose how the melody, chords and structure were made."
- lyricsNeedVocals: "A track with lyrics has vocals: set Vocals, or set Lyrics to \"None in this track\"."
- instrumentsOrVocals: "A track has instruments, vocals or both: they can't both be \"None in this track\"."
- aiOnly: "SynthCrate only accepts music made with generative AI. Mark at least one part as made by AI."
(Re-read them in the file; they must stay byte-identical. The canvas's Upload board used two paraphrases: **do not use
those**; use only the real strings.)

**Target:** a live preview of the five lines under the selects, inside the fieldset, next to `LiveLabel`: each lane
renders `ProvenanceLine` for the chosen origin; a part with no choice yet draws a faint rule in `--color-rule` (decorative)
and the lane stays empty of colour. The preview reads `origins` (the form's watched values, the same object `LiveLabel`
reads); no new state, no `useEffect`. aria-hidden; `LiveLabel` stays the announced text. The selects, their errors and the
submit behaviour are unchanged.
- **Tests:** `__tests__/ProvenanceForm.test.tsx` (extend): choosing an origin changes its lane; unselected shows the
  empty rule; all four messages still render byte-identical on their conditions; the preview is aria-hidden and does not
  change `aria-live` output; axe on the creator upload page, light and dark.
- **Help:** `helpContent.ts` articles `creator-ai-provenance` and `creator-upload-track`: one `steps` line each ("As you
  choose how each part was made, the five lines under the choices show how listeners will see them."). The same in
  `user-manual/index.html` (`creator-ai-provenance`, `creator-upload-track`). **Tour:** `creatorTour.ts` already points at
  `creator-provenance-form`; **no new step** (the preview is inside that target); state this in the run report.
- **Benchmark:** Bandcamp's AI policy is a prohibition ("wholly or in substantial part"); Spotify's DDEX credits are
  disclosure after the fact; SynthCrate's form shows the disclosure result *while the creator declares it*. Note the
  divergence.
- **Commit:** `feat(tracks): live five-lines preview in the provenance form`

## 4. Do not touch
- Never push `chore/extraction` or commit `c2508a9` (the repo is public); never push to `main`; never merge; CD stays
  disabled; no deploy, no infrastructure.
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off, and their code unchanged.
- The After Hours palette's existing token values, `AppThemeScope`, page chrome, typography and layout (PD130). No theme
  change, no `data-theme` on pages.
- `classifyParts`, the label wording (`CLASSIFICATION_LABELS`, `ORIGIN_SHORT_LABELS`, `PART_SHORT_LABELS`), the four
  validation messages, the declared/detected split (`TrackOriginBlock`'s `DetectedPart`), the AI-detection score and its
  open items O1–O8.
- Authorization, `OwnershipGuard`, the catalog visibility rule, any `IgnoreQueryFilters()` (none is needed or allowed
  here), EF migrations (no schema change: the code is composed from existing columns).
- nginx, the CSP (a needed relaxation is a STOP), `TrackGenre.test.tsx`.

## 5. Constraints (restated)
No new npm or NuGet packages (a needed one → STOP and flag). TypeScript strict, no `any`. RTK Query for all data, no
`useEffect` for data fetching (the approved exceptions in `docs/claude/frontend.md` only; this change needs none).
Explicit C# types, no `var` for non-obvious types. MediatR + FluentValidation, no logic in endpoints; this change adds
no endpoint, so no new validator. Every endpoint keeps its `.RequireAuthorization("<Policy>")`; there is no new
anonymous endpoint. Raw Tailwind palette classes are forbidden (tokens only; `checkRawPalette.test.ts`). No inline
styles. Never log PII (no log lines are added). No IPs in clear. No secrets in source. Serilog structured logs only. Tests
ship with every change. Build and test after each phase; never stack a phase on a red build. Visibility classes last in
`cn()`.

## 6. Test matrix (per layer)
- **Unit (.NET):** `ProvenanceOriginCode`.
- **Integration (.NET):** chart, Discover, genre, creator and search list responses carry `partOrigins` for seeded tracks;
  null without provenance; hidden or unpublished tracks still absent. No ownership test is added because no owned write or
  non-public read changes (state this in the run report).
- **Vitest:** helpers, component, `TrackRow`, `TrackList` header, `TrackRowSkeleton`, `TrackOriginBlock`,
  `ProvenanceForm`, plus **loading, error and empty states** of every list page that renders the strip (charts, Discover):
  loading shows the skeleton with the strip's footprint, error shows the existing error state, empty shows the existing
  empty state, and none of the three throws on a row without `partOrigins`.
- **Playwright:** the files named in the phases, both projects, light and dark; forced colours once; 320/390/768/1280.
- **`test:csp`:** unchanged count (16) and green.

## 7. Help sync (summary; each phase's definition of done above is binding)
`helpContent.ts`: `listener-ai-labels` (rows and track page), `listener-charts`, `creator-ai-provenance`,
`creator-upload-track`. `user-manual/index.html`: the same four sections. Tours: one new step in `listenerTour.ts`
("How it was made", track page only); none in `creatorTour.ts`. Re-read all four articles after editing so a sentence that
the strip made false (for example "Chart rows and other narrow rows show the title only") is corrected.

## 8. Do not build blind (fully specified, explicitly not built)
- **Solo** (listen to one part), **"Play the five notes"** and any generative audio: the canvas had them as an
  interaction toy; real tracks have no stems and the audio path is private (`IAudioStorage`, PD4). Not built.
- **An artwork lane** (Apple's Transparency Tags cover artwork): the declared parts don't include artwork; a product and
  Legal decision.
- **A declared-versus-detected disagreement state on the lines:** the detector result stays on the track page's
  "Detected" part only (AD2).
- **A full reskin** or any change to the violet theme (PD130), a `canvas` renderer, an animated hero strip, or the canvas's
  Home hero.
- **Filtering or sorting by a single part** ("human vocals only"): needs query, index and UI decisions; propose it in the
  run report as a follow-up only.
- **A public "who made which line" API field beyond `partOrigins`.**

## 9. Self-check, then finish
Clean build (`dotnet build SynthCrate.slnx -c Release`; `cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test`);
unit, integration, Vitest and Playwright green (PD65: one red → one full rerun, then STOP if still red); `test:csp`
16; `dotnet format SynthCrate.slnx --verify-no-changes`; lint 0 errors and raw-palette ok; entry bundle ≤ 325 KB (record
the delta; the component is small); contrast table passed (§3 Phase B Step 1); no inline styles; no PII in logs; Help
updated in all four articles and the manual and one tour step; `git diff --stat origin/main` shows only the files named
in this prompt, tests and docs.
Then: Decisions Log rows in `docs/claude/architecture.md` (PD130–PD133, or the next free numbers; any D58-Cn Code
decision); a short "Five lines" paragraph in `docs/claude/frontend.md` (tokens, component, the weight/shape/colour rule,
where each is used); the Feature Module Map line for `ProvenanceLines`; the run report
`docs/claude/run-report-five-lines-2026-12-16.md` (the contrast table, what changed per phase, row heights before and
after at 390 and 1280, screenshots of Discover, a chart, a track page and the form in light and dark, the callers that
got the column and the ones that didn't, deviations, open decisions, tests, Help surfaces, known gaps, local verify
commands); copy this prompt to `docs/claude/overnight-prompt-five-lines-2026-12-16.md`; commit `docs(ui): D58 records
for five lines`. Push the branch and open one PR titled "Five lines: how each track was made (PD130–PD133)" with the 7
required checks; **do not merge**. A new CodeQL alert on the PR → report it.

**End:** `claude-shared\handoffs\code-instructions-desktop-2026-12-16b.md` (result, PR, checks, the new baseline, the
contrast table, Code decisions, questions for Phi, the README row verbatim, facts for the next §0), one handoff block,
`log.md` lines.

**Commits, in order:** `feat(catalog): chart and catalog rows carry the five part origins` · `feat(ui): five-lines
component and line colour tokens` · `feat(catalog): five lines on track rows` · `docs(help): rows and charts explain the
five lines` · `feat(tracks): five lines on the track page` · `feat(tracks): live five-lines preview in the provenance
form` · `test(ui): five lines` · `docs(ui): D58 records for five lines`
