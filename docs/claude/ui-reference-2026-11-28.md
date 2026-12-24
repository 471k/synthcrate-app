# UI reference: public catalog pages, benchmarked against Beatport and Traxsource

> **Load this file** when a prompt or task touches a public catalog surface: `/`, `/discover`, `/charts/*`,
> `/genre/*`, `/track/*`, `/release/*`, `/artist/*`, search, the player, or the track-list row.
> Cite sections by number in prompts ("track row: §3, deviate only where noted").

| | |
|---|---|
| Captured | 2026-11-28 (Europe/Paris), live sites, desktop 1440×900 and mobile 375×812 |
| Sites | beatport.com, traxsource.com |
| Origin | Engineering Consultation project, on request ("a point of reference for UI/UX") |
| Status | **Reference only.** Nothing here is approved for build until a prompt names the section and the phase. |
| SynthCrate state | Verified against live source on 2026-11-28 (paths quoted in §1). Planned items are marked *planned*. |
| Screenshots | `docs/claude/ui-reference/` (checklist in §19) |

---

## §0 Ground rules (read before any section)

1. **Patterns, not pixels.** Take from Beatport and Traxsource: information architecture, page structure, column
   choice, information density, interaction patterns (hover, play, queue, filter, paginate), and how they handle
   empty and mobile states. **Never take:** logos, wordmarks, brand names, colour palettes, icon sets, imagery,
   marketing copy, or a pixel-for-pixel layout. How close a layout may come to a competitor's is a question for
   **Legal**, not this file.
2. **For anything visual, `docs/claude/frontend.md` wins.** Type (DM Sans, Bricolage Grotesque for page titles, Bodoni
   for the wordmark only), the radius scale (6 to 16px), the raised keys and cut channels, the `page-sm/md/lg` breakpoints, the 44/46px target sizes, shadcn/ui first, no inline styles. This file
   covers structure and behaviour only.
3. **Decided (PD161, PD162, 2026-12-23): every page uses the Pressing theme, dark for everyone.** The site no longer
   follows `prefers-color-scheme`, which ends the divergence noted below. Whether Beatport offers a light mode is **not
   verified**: its pages refused automated reads (HTTP 403) on 2026-12-23. Raised keys are our own look; Beatport and
   Traxsource use flat controls. The rest of this item is history:
   **UX1 (2026-11-28): the public catalog uses the After Hours palette.** At the time the palette was scoped to the
   four authenticated role layouts (`data-theme="after-hours"`, `frontend/src/index.css` line 176ff). UX1 extends it,
   through one shared `PublicCatalogLayout`, to `/` (signed out), `/charts/*`, `/genre/*`, `/track/*`, `/release/*`
   and `/artist/*`. It still follows `prefers-color-scheme` (not forced dark, a deliberate divergence from both
   benchmarks). Sign-in, marketing, policy pages, `/discover` and embeds stay unscoped for now. Implementation:
   `overnight-prompt-public-catalog-ux-2026-11-28.md` P1. **Then UX7 (same day):** one wrapper in `main.tsx` themes
   every SPA page; only the API-rendered embeds and crawler shell stay neutral
   (`overnight-prompt-browse-and-template-removal-2026-11-28.md` P1).
4. **Open decision: public-site rendering (F11).** `docs/specs/public-site-rendering.md` is undecided (interim: SPA
   plus crawler shell; recommended: SSR or static generation for the five public route families). Everything here
   describes *what a page shows and how it behaves*, never the rendering mechanism. A component built from this file
   must work unchanged under either outcome: data through RTK Query, no `useEffect` fetching, no reliance on
   `window` at module scope.
5. **Tenancy is decided.** Global catalog plus ownership guards (Decisions Log, 2026-11-24). Public pages are reads
   through `CatalogVisibility`. Nothing in this file introduces a tenant concept.
6. **Monetization is dormant.** Both benchmarks put a price/buy control on every row. SynthCrate **reserves** that
   slot in the layout (so it can return without a redesign) but renders nothing in it. No price, no cart, no
   "buy" copy.
7. **Every row and page carries AI provenance.** That is SynthCrate's deliberate divergence (§15). Neither
   benchmark sells fully AI-generated music.

---

## §1 What SynthCrate has today (verified 2026-11-28)

| Route | Component (live source) | What it renders now | Main gap against the benchmark |
|---|---|---|---|
| `/` | `features/public/components/HomePage.tsx` (50 lines) | Template landing page: tattoo-studio copy, "Register your studio", links to `/features`, `/pricing`, `/faq`; the site tagline and meta description are tattoo copy too | No catalog front page (§10; decided UX2) |
| `/discover` | `features/public/components/DiscoverPage.tsx` | Template image-portfolio feed with keyword search; header link still reads "Discover studios" (`PublicPageHeader.tsx` line 15) | Not a music browse page; template remnant (decided UX4: becomes music browse) |
| `/charts/:type` | `features/plays/components/ChartPage.tsx` | `top-100`, `hype`, `staff-picks`, `genre-top-100?genre=`; rank, movement arrow, title, creator, "Made with {generator}"; methodology note; cursor pagination (`nextCursor`) | No artwork, no play, no row actions (§3, §4) |
| `/genre/:slug` | `features/tracks/components/PublicCatalogPages.tsx` → `GenrePage` | Name, link to the genre Top 100, latest tracks list | No sections, filters or sub-genres (§9) |
| `/track/:slug` | `features/tracks/components/PublicTrackPage.tsx` | Title, creator, release, genre, duration, `ProvenanceBadge` + `TrackOriginBlock` (declared and detected in one block, D39), `ReportDialog`; 404/410 states | No artwork, metadata strip, player, charts-it-appears-in, related (§6) |
| `/release/:slug` | `PublicCatalogPages.tsx` → `PublicReleasePage` | Title, creator, year, numbered track list with "Made with {generator}"; empty, 404, 410 and retry states | No cover, no row actions, no related (§7) |
| `/artist/:slug` | `features/public/components/ArtistPortfolioPage.tsx` (601 lines) | **Template portfolio**: bio, image portfolio, reviews. No tracks or releases. Still has `aria-label="Filter by tattoo style"` (line ~539). Its API (`GET /api/v1/public/artists/{slug}`) checks `DeletedAt` but not `SuspendedAt` | Not a creator page (§8; decided UX3). Template remnant visible to screen readers; suspended creators' profiles stay readable |
| `/embed/track/:slug`, `/embed/release/:slug` | API-rendered (`docs/claude/seo.md`, "Embed") | Details plus "Listen on SynthCrate"; plays only if a preview ever exists | Not surfaced anywhere on the track page (§6, §17) |
| Search | none | The user manual's search overlay is Help search; there is no catalog search endpoint | §12 |
| Player | none | No player component; no public preview rendition (`Track.PreviewBytes` null until the worker, F12; `og:audio` never set) | §13 |

**Done since (run-report-public-catalog-ux-2026-11-28):**
- `/`: done by that run (UX2). The catalog front page: Top 10, Hype 10, Staff picks, New tracks, Genres; neutral tagline and meta description.
- `/artist/:slug`: done by that run (UX3). `PublicCreatorPage` on `GET /api/v1/creators/{slug}`: tracks, releases, bio, social links; the old public artist read now hides suspended creators.
- Theme: done by that run (UX1). `PublicCatalogLayout` carries the After Hours palette on `/` (signed out), `/charts/*`, `/genre/*`, `/track/*`, `/release/*`, `/artist/*`.

**Done since (run-report-browse-and-template-removal-2026-11-28):**
- `/discover`: done by that run (UX4). The music browse page: every visible track, genre / "Made with" / vocals filters, numbered `?page=N` pages; the portfolio feed is gone.
- Palette: done by that run (UX7). One `AppThemeScope` wrapper in `main.tsx` puts every SPA page on After Hours; embeds and the crawler shell stay neutral.
- Brand mark: done by that run (UX6). The pen icon is replaced by a Bodoni "S" monogram, a placeholder pending a real logo.

**Done since (run-report-discover-polish-2026-12-02, D24):**
- Every catalog list (Discover, charts, genre, creator, release, home) renders the shared `TrackRow` (§3): release
  cover (D18), length, release date, genre and the provenance icon are live in rows; whole-row link; actions menu.
- `/discover`: wide layout, sort (newest / oldest / title), 20 or 50 per page, result count, filter chips, a mobile
  filter sheet.

**Done since (run-report-discover-audit-2026-12-23, D62):**
- Tracks without a preview get one from a daily sweep, so an older track gains its play control within days.
- The five-lines key says what the lines are and links the manual's section on the five parts.
- `/discover`: the five filters are one height (no hint lines in the row); the column headers read as labels; the list
  starts 20 px higher.
- Every list row: the provenance button shows its name on hover and focus; every target is at least 24 px (WCAG 2.5.8).

Public payloads today (`frontend/src/features/tracks/tracks.types.ts`, `plays/plays.types.ts`):
- `PublicTrack`: id, title, slug, creatorName, creatorSlug, releaseTitle, releaseSlug, genreName, durationMs, provenance.
- `PublicRelease`: id, title, slug, creatorName, creatorSlug, publishedAt, tracks[{id, title, slug, durationMs, generatorName}].
- `ChartTrack`: id, title, slug, creatorName, creatorSlug, generatorName.
- `Release.CoverObjectKey` exists on the entity but is **not** in any public payload.
- No BPM, key, mix/version, remixer, label, waveform or preview fields exist anywhere in the domain.

---

## §2 Benchmarks at a glance

| Surface | Beatport | Traxsource | Use for SynthCrate |
|---|---|---|---|
| Global shell | Top bar (Genres menu, editorial, search field, sign-in); left rail (My Beatport, Collection, Downloads, Playlists, Create Playlist); persistent bottom player | Top bar (logo, search, sign-in); tab bar (Top 100, DJ Top 10s, Genres, Featured, Spotlights, Just Added, My Traxsource); no left rail | Keep SynthCrate's shared shell (frontend.md). Adopt: a genre menu, a global search field, a persistent player slot (§13) |
| Front page | Hero carousel, DJ charts rail, Top 10 column, New Releases grid with badges, Featured Charts, Hype Picks, three Top 10 lists | Top 10 column with Tracks/Singles/Albums tabs, promo collage, DJ Top 10s rail, What's Hot / Upfront / New Releases / Compilations tabs | §10 |
| Chart page | Header with play-all, queue-all, add-all; dense table | Header with play-all, queue-all, share (Facebook, X, embed); Tracks/Singles/Albums/Pre-orders/DJ Top 10s tabs | §4 |
| Track page | Art, title + mix, artists, actions, share, big waveform with preview window, metadata strip, Appears On, Recommendations | Same plus **Audio Origin** in the strip, Embed, "Appears in N Chart(s)" with rank reached, More From (artists, label) | §6 |
| Release page | Art, title, artist, release date, label, catalog no., actions, track table, People Also Bought, More From This Label | (not captured in detail; same family) | §7 |
| Artist page | Photo, name, Follow, share; Featured/Tracks/Releases/Charts tabs; bio; Latest Releases; Charts; Top Ten Tracks column | (not captured in detail) | §8 |
| Genre page | Featured/Tracks/Releases/Charts tabs; new charts, latest releases, Hype Picks, Staff Picks, three Top 10s; Tracks tab with filters | Top 10 column, promo collage, DJ Top 10s rail, Featured / All Releases | §9 |
| Browse listing | Genre Tracks tab: search-within, Release Date, BPM range, Sub-genre, Key (multi-select), Reset, Preorders toggle, Sort, numbered pages | Just Added: Releases/Tracks toggle, per page 10/20/30, Today / Yesterday / Last 7 / Last 30 / Range, numbered pages | §11 |
| Search | Grouped results: Artists, Releases, Tracks… each with "View all"; placeholder avatar for artists without a photo | (not captured) | §12 |
| AI labelling | Policy and ingestion tagging (see §15); no row badge observed on 2026-11-28 | **Per-row Audio Origin icon with popover** (Human Made / AI Assisted, "Analyzed by" vendor chips), on desktop and mobile; strip field on track page | §15 |

---

## §3 The track-list row (the component that repeats most)

One shared `TrackRow` (plus a `TrackTable` wrapper) serves charts, genre, release, search, artist, curator charts.
Today each page renders its own `<li>`; that divergence is the first thing to fix when this section is built.

**Status (D24, 2026-12-02): built.** `TrackRow` + `TrackList` (the `TrackTable` of this section) serve Discover,
charts, genre, creator, release and home, with cover, length, release date, genre, the provenance icon toggletip and
the Share / Copy link / Report menu (`frontend.md`, "Track lists"). Not built: the play slot (§13), BPM, key and
version (§16).

**Status (D48, 2026-12-06):** each row also shows its classification as a text tag after the title ("Fully AI" /
"AI-assisted", PD90), and a cell with no value shows a dash instead of a blank (DA1). Benchmark: Traxsource marks each
row's origin in the list itself, and Beatport shows every row attribute as text, never behind a click; neither leaves
a blank cell under a column header. The tag gives way where the row's text column is under 152 px (chart rows at
phone widths and from `page-lg`, home rail rows at most widths), so that it never squeezes the title out (D48-C2,
open for Desktop: `frontend.md` "Track lists" has the measured widths).

### Columns

| Column | Beatport | Traxsource | SynthCrate target | Data today? |
|---|---|---|---|---|
| Rank | `#` | `POS.` | Charts only | Yes (`ChartEntry.rank`) |
| Movement | not shown | not shown | Keep the existing arrow; a deliberate divergence (it explains ranking) | Yes (`previousRank`) |
| Artwork | ~40px square; play overlay on hover; corner badges ("Exclusive") | ~52px; play overlay; "PROMO" ribbon | Square thumb with play overlay on hover **and focus** | **No**: `CoverObjectKey` not in public payloads |
| Title + version | Bold title, lighter mix name ("Extended Mix") | Title, version and duration on a second line | Title; version slot reserved | Title yes; **no version field** |
| Artists | Artists, then "• remixer" | Artists; remixer in grey on line two | Creator name, linked | Single creator only |
| Label / genre | "Label" over "Genre • Subgenre" | Separate Label and Genre columns | Genre (and parent genre when sub-genres exist) | Genre yes; label dormant |
| Released | Date | ISO date | Date | Yes (`publishedAt`) |
| BPM, Key | Two columns | Key on track page | Reserve; do not render empty columns | **No** |
| Length | `m:ss` | In the title cell | `m:ss` | Yes (`durationMs`) |
| **Provenance** | none | Small icon before the title, popover on hover | **Compact icon before the title + popover** (§15) | Yes (`generatorName`; full provenance on track payload) |
| Actions | Add to playlist, price + format dropdown, overflow `…` | Play, cue (queue), follow artist, price + dropdown, overflow | Play, queue, overflow (Report, Share, Copy link). Price slot reserved, empty | Play blocked on preview (§13) |

### Behaviour to copy
- **Density.** Both show 11–12 rows in a 900px-tall desktop viewport. Target the same with `page-lg` and up; the
  44/46px target sizes still apply to the controls, not the row height alone.
- **Hover/focus.** Row highlight plus play overlay on the artwork. Keyboard users get the same overlay on focus.
- **Accessible names.** Beatport labels each row's buy button in full ("Add track 'The Boss' (Extended Mix) by
  James Brown, Elvis Guetta to cart"). Copy the pattern for SynthCrate's row actions: "Play {title} by {creator}",
  "Queue {title}", "More actions for {title}".
- **Badges on artwork.** Both stack small status badges on the thumbnail (Exclusive, Promo, Hype). SynthCrate's
  equivalent candidates: "Staff pick", "New". Not "Exclusive": there is no exclusivity concept.

### Mobile (`max-page-md`)
Beatport collapses the row to: rank, artwork, title (one line, truncated), artists (one line), label (one line),
overflow. Genre, date, BPM, key, length and price disappear. Traxsource keeps rank, artwork, **origin icon**, title,
version, artists, overflow. **SynthCrate keeps the provenance icon on mobile** (Traxsource pattern); moves genre,
date and length into the overflow sheet.

### States
Loading: skeleton rows at the final row height (no layout shift). Empty: `ResourceEmptyState` (already used on
release and genre pages). Error: the existing retry pattern (`Button variant="outline" className="min-h-11"`).

---

## §4 Charts (`/charts/:type`)

**Benchmark.** Beatport Top 100 header: title, play-all, queue-all, add-all; table as §3. Traxsource adds tabs
(Tracks, Singles, Albums, Pre-orders, DJ Top 10s) and share (Facebook, X, embed code). Top 10 widgets of the same charts appear on home and genre pages with a "View Top 100" link.

**SynthCrate today.** Chart nav (Top 100, Hype, Staff picks), description, movement, methodology footnote,
cursor pagination.

**Adopt.**
- The §3 row (artwork, provenance icon, length, actions).
- Header actions: play-all and queue-all (blocked on §13), share, **embed** (an `/embed/chart/:type` would be new:
  spec only).
- A reusable `ChartTop10` widget (rank, thumb, title, creator, provenance icon, "View Top 100") for §9 and §10.

**Keep (divergences).**
- The methodology footnote. Neither benchmark explains its ranking on the page; SynthCrate's anti-fraud rules are
  a trust signal for an AI-only catalog.
- Movement arrows.

**Check before building.** Cursor "load more" is not crawlable. If chart pages beyond the first screen must be
indexed, they need plain `?page=N` links (§11). That touches `seo.md`'s thin-page rules: spec first.

---

## §5 Curator charts (Beatport "DJ Charts", Traxsource "DJ Top 10s"): *planned, not built*

**Benchmark.** Chart page: curator photo, chart name, curator name with avatar, date created, genres, play/queue/add,
total price, share; then the §3 table. Track pages list the charts a track appears on (Beatport "Appears On"
carousel; Traxsource "Appears in 19 Chart(s)" with "Charted at: #N" per card). Home and genre pages carry a
curator-chart rail. These are a major traffic and engagement surface on both sites.

**SynthCrate.** No entity, no endpoint. **Do not build blind.** It needs a backlog entry first, with open questions:
who may publish one (creators only? any listener?), moderation (charts are user content: report target, takedown),
fraud (a chart as a promotion vector for one's own tracks), limits, and SEO indexing rules.

---

## §6 Track page (`/track/:slug`)

**Beatport.** Square art left; eyebrow "Track"; title with mix name; "Artists:" links; action row (play, queue,
add to playlist, buy, share to X/Facebook, copy link); full-width waveform with the preview window highlighted;
metadata strip (Label, Genre, BPM, Key, Length, Released); "Appears On" chart carousel; "Recommendations" table.

**Traxsource.** Same family, plus: **"Audio Origin" as a field in the metadata strip** next to Label, Released,
Length, Genre, Key, BPM; an **Embed** action; "Appears in N Chart(s)" with the rank reached; "More From" with
follow buttons for each artist and the label.

**SynthCrate target** (top to bottom):
1. Header: cover (blocked on payload), title, creator link, release link, `ProvenanceBadge`.
2. Action row: play and queue (blocked on §13), Share, Copy link, **Embed** (the route already exists), Report
   (exists; keep it reachable, not buried).
3. Metadata strip: Genre, Length, Released, **Made with** (generator + version), **Vocals**. The provenance fields
   sit in the strip like Traxsource's Audio Origin. BPM and Key slots appear only when the data exists.
4. `ProvenancePanel` (exists): keep as the long form, including "Declared by the creator. SynthCrate does not run AI
   detection."
5. "In the charts": the charts this track ranked on this week, with rank. **Data exists** (chart entries); needs a
   query. No curator charts until §5.
6. "More from {creator}": other visible tracks.
7. Waveform: **deferred.** Needs a preview rendition (F12) and waveform peak data, neither of which exists.

States today (loading, 404 "Track not found", 410 "This track was removed") are already right; keep the wording.

**Done since (D64, 2026-12-24).** Items 1 and 2 without queue and Embed, and item 3's Genre, Length and Released, plus the
release: record and cover, title, creator, badge, play, Share or Copy link, Report on the first screen, the facts in a strip
under it, as Beatport does (captured above on 2026-11-28; on 2026-12-24 its pages and Bandcamp's refused automated visits, so
neither was looked at again). "Made with" and "Vocals" stay in the badge and in "Declared by the creator". Detection beside
declaration has no peer: a known divergence (§15). Still open: items 5, 6 and 7, the Embed action.

---

## §7 Release page (`/release/:slug`)

**Beatport.** Art; title; artist; Release Date, Label, Catalog number; play/queue/add/buy/share; §3 table of the
release's tracks; "People Also Bought"; "More From This Label".

**SynthCrate target.** Cover (needs `CoverObjectKey` exposed in `PublicRelease` through the visibility rule), title,
creator, release date, action row, §3 table (replaces today's `<ol>`), "More from {creator}". No label or catalog
number while `label_manager` is dormant. "People also played" needs a recommendations source: **do not build blind.**

---

## §8 Creator page (`/artist/:slug`)

**Beatport.** Photo, name, Follow, share; tabs Featured / Tracks / Releases / Charts; bio; Latest Releases grid;
the artist's charts; a "Top Ten Tracks" column with play-all.

**Observed defect worth learning from.** On 2026-11-28 the artist page for Elvis Guetta listed the same track twice
in its Top Ten. SynthCrate's equivalent list must dedupe by track id and have a test proving it.

**SynthCrate today.** The template's image portfolio and reviews; no music. The tattoo-style filter label is still
there.

**SynthCrate target.** Photo, name, bio, (Follow: no follow model exists, so spec only), tabs Tracks / Releases,
top tracks this week (from chart data), latest releases.

**Decided (UX3, 2026-11-28).** The page becomes a music creator page: photo, name, bio, verified social links, the
creator's visible tracks and releases. The template portfolio, reviews, saved images and view counting leave this
page; their backend stays in place, unused by it (deletion is a later decision). The page reads through
`CatalogVisibility`, and the old `GET /api/v1/public/artists/{slug}` gains the `SuspendedAt` check it was missing.
v1 has no tabs, follow or top tracks of the week. Implementation: `overnight-prompt-public-catalog-ux-2026-11-28.md` P3.

---

## §9 Genre page (`/genre/:slug`)

**Beatport.** Tabs Featured / Tracks / Releases / Charts. Featured: new curator charts, latest releases, Hype Picks,
Staff Picks, Top 10 tracks, Hype Top 10, Top 10 releases. Tracks tab: the §11 filters.

**Traxsource.** Genre Top 10 column on the left, promo collage, DJ Top 10s rail, Featured / All Releases tabs.

**SynthCrate target.** Tabs Featured / Tracks. Featured: genre Top 10 (`ChartTop10`, from `genre-top-100`), Staff
picks in this genre, latest releases. Tracks: §11 listing. Sub-genres: `Genre.ParentGenreId` exists, so a
sub-genre filter is possible without a schema change; verify the public payload before promising it.

---

## §10 Front page (`/`)

**Benchmark.** Both front pages are pure catalog: charts, new releases, curated picks, curator charts. No marketing.

**SynthCrate today.** `/` is marketing (features, pricing, FAQ).

**Decided (UX2, 2026-11-28).** `/` is the catalog front page for signed-out visitors: Top 10, Hype 10, Staff picks,
New tracks and a genre index, with neutral copy replacing the tattoo-studio text, tagline and meta description.
Marketing stays at `/features`, `/pricing`, `/faq`. Signed-in role redirects are unchanged (a listener still lands on
`/discover`, where the onboarding tour mounts). Two small public reads are added: newest tracks and the genre list.
Implementation: `overnight-prompt-public-catalog-ux-2026-11-28.md` P2.

**Done since (D64, PD158, PD159, 2026-12-24).** One featured track on a first screen (this week's No. 1, else a staff pick,
else the newest) with a record that lights up while it plays; Top 10 and Hype 10 as plates with the five lines in every row;
staff picks and new tracks as crates that scroll sideways. A single featured track in place of the benchmarks' banner grids is
our own choice: it needs no artwork team and no hand-picked dates (§18). Charts opens as a menu in the header
(PD160), as Beatport's Genres does.

---

## §11 Browse listings and filters

**Beatport** (genre Tracks tab): search within the list; Release Date; BPM (min and max number inputs, Reset,
Apply); Sub-genre; Key (multi-select checkboxes, e.g. "Gb Minor", "A Major"); Reset all; Preorders toggle; Sort
("Newest to Oldest"); numbered pagination (1 2 3 … 100, Next).

**Traxsource** (Just Added): Releases / Tracks toggle; per page 10 / 20 / 30; Today, Yesterday, Last 7 Days, Last
30 Days, Range; numbered pagination.

**SynthCrate.** Filters it can support with today's data: genre, sub-genre (if exposed), release date, generator,
vocals mode, length. **Generator and vocals filters have no Beatport equivalent:** they are SynthCrate's version of
BPM/Key browsing. BPM and Key filters wait for the data. Filter state lives in the URL query string (shareable,
crawlable, back-button safe). Numbered pages with real `?page=N` links, not infinite scroll, for crawlability.

**Status (D37, 2026-12-04): genre, generator ("Made with"), vocals and AI label (Fully AI / AI-assisted; PD63) are
built on `/discover`, with sort and numbered pages.** The AI label filter is a deliberate divergence: Traxsource labels
Human-Made / AI-Assisted per row but offers no filter, and Beatport has neither. On SynthCrate every track is
AI-made, so the facet is how AI-made, not whether. Release date, length, BPM and key are not built.

**Status (D48, 2026-12-06):** the filter is now called "AI use" (PD91, reversing PD63): in a Beatport-style store
"label" means the record label (Beatport's column is "Label / Remixers"), so "AI label" read as a kind of
label. Values and the URL parameter are unchanged. Sort left the filter row for the list's header row, beside the
count, from `page-lg` when no filter is set (PD88, superseding D37 AI4's row of five): Beatport's track lists carry
their "Sort By" with the list, not among the filters. With a filter set, below `page-lg`, and on a phone, Sort is
where it was (the filter grid, the Filters sheet).

**Status (D49, 2026-12-07):** Sort is in the list's header row whenever the list has tracks, with a filter set too
(PD97), beside "Title" then (DB1); from `page-lg` the filter row is always the four filters. Beatport's track lists
keep "Sort By" in the same place whatever filters are set; a control that moved when the visitor filtered broke that
expectation. With no tracks there is no Sort from `page-lg` (DB2). Below `page-lg` and on a phone nothing changed.

---

## §12 Search: *planned, not built*

**Beatport.** One results page grouped by type: Artists (cards, placeholder avatar when no photo), Releases (cards),
Tracks (§3 table), each with "View all".

**SynthCrate.** No catalog search endpoint exists. Spec only. Open questions: engine (database full-text vs a search
service), what is indexed (title, creator, genre, generator), rate limits for anonymous callers, and whether hidden
or taken-down items can leak through suggestions.

---

## §13 Persistent player: *blocked*

**Beatport.** A bottom bar that persists across navigation: art, title, artists, label; elapsed / total; BPM and
key; mini waveform with the preview window; add, buy; queue, volume, previous, play/pause, next. Mobile: two rows
(controls and waveform over the now-playing details).

**SynthCrate.** Blocked on three things, none of them a UI decision:
1. A public preview rendition (F12, the audio worker; `Track.PreviewBytes` is null).
2. The audio cost budget (Engineering estimates in `docs/specs/audio-cost-model.md`; Finance decides).
3. Play counting: today plays by signed-out visitors and embedded players do not count (ChartPage footnote). The
   player's play events must go through the existing qualified-play pipeline, never a parallel counter.

When unblocked, the spec must keep player state in a Redux slice (no `useEffect` fetching) and the audio element in
a layout that survives route changes under both rendering outcomes (§0.4).

---

## §14 Mobile summary

- Rows: §3 mobile collapse; provenance icon always visible.
- Headers: title, then actions as icon buttons (both benchmarks put play-all/queue-all beside the title).
- Tabs: Traxsource wraps its tabs into a two-column grid on mobile (Beatport's mobile tabs were not captured). Use
  what shadcn/ui gives and the `page-*` breakpoints.
- Player: two-row bottom sheet when §13 lands.
- Every target 44px (frequent controls 46px) per frontend.md; these are project targets, not WCAG.

---

## §15 AI provenance: the deliberate divergence

**Where the benchmarks stand (2026-11-28).**
- **Beatport** does not accept music wholly or substantially generated by AI, uses Beatdapp to identify it at
  delivery, and tags AI-assisted tracks at ingestion for its curation team. No public row badge was visible on the
  pages captured on 2026-11-28.
- **Traxsource** published "Our Position on AI Music" (effective 19 Feb 2026, v1): against fully AI-generated music,
  accepts AI as a production tool, honour system plus planned upload scanning and questions, labelling for
  transparency. **Live UI on 2026-11-28:** every row in the Top 100 carries a small origin icon; its popover reads
  "AUDIO ORIGIN: Human Made" or "AI Assisted" with "ANALYZED BY" vendor chips (SH Labs; SH Labs and soundpatrol).
  The track page has "Audio Origin" as a metadata-strip field. The icon stays on mobile rows.
- **Deezer** tags AI-generated tracks, keeps them out of editorial and algorithmic recommendations, and has said it
  will add a toggle to avoid AI music entirely.

**What SynthCrate takes.**
- Traxsource's **form**: a compact icon in every row with a popover, plus a strip field and a long-form panel on the
  track page. Today's `ProvenanceBadge` is a full-text pill ("Made with AI: {generator}"), right for the track page,
  too wide for a dense row.
- Traxsource's **source line**: their popover says who analysed it. SynthCrate's must say who declared it:
  "Declared by the creator" (Decisions Log **D11d**: no detection, classification column null).

**What SynthCrate does differently.** Every SynthCrate track is AI-made, so the badge does not separate human from
AI. It carries *how*: generator and version, vocals mode, human editing. If the fully-AI / AI-assisted rule (F15,
`docs/specs/ai-classification-rule.md`) is ever adopted, its label goes in the same popover; the row design must
leave room for one short label.

**Status (D48, 2026-12-06; PD90 changes D24 DP6):** the rule was adopted (AS1) and its label is now also in the row
itself: a small text tag, "Fully AI" or "AI-assisted", beside the title, so a list no longer shows the same icon on
every row with the difference behind a click. The icon toggletip stays, with the label as its first line (D37 AI2).

**Repo disagreement to flag (not fixed here).** `docs/specs/ai-classification-rule.md` describes Traxsource as
labelling "via label declarations". The live UI on 2026-11-28 also shows detection-vendor attribution ("Analyzed by
SH Labs / soundpatrol"). The spec's owner should update the peer reference. This file does not edit that spec.

---

## §16 Data the benchmark UI depends on that SynthCrate does not have

Each needs a fully specified backlog entry (entity, migration, payload, validator, tests, Help) before any UI uses
it. None may be faked, defaulted or shown empty.

| Field / capability | Used by | Status |
|---|---|---|
| Release cover in public payloads | §3, §6, §7, §10 | **Done (D18):** every row and release payload carries `coverUrl` |
| BPM, musical key | §3, §11, §13 | Absent. Detection (worker) vs creator-declared is open |
| Version / mix name, remixer, featured artists | §3 | Absent |
| Preview rendition, waveform peaks | §6, §13 | Absent (F12) |
| Creator photo on public payloads | §8, §12 | `Artist.ProfileImageUrl` exists and the old public artist payload returns it; UX3's creator payload carries it |
| Follow, playlists, collection | §2 shell, §8 | Absent |
| Curator charts | §5 | Absent |
| Catalog search | §12 | Absent |
| Recommendations ("also played") | §6, §7 | Absent |

---

## §17 SEO hooks per page

- **JSON-LD.** SynthCrate already emits `MusicRecording`, `MusicAlbum`, `MusicGroup` (`docs/claude/seo.md`). No
  `application/ld+json` was present in the DOM of the Beatport track page or the Traxsource Top 100 and track pages
  checked on 2026-11-28 (Traxsource sets `og:type` "song"). Keep SynthCrate's markup; it is an advantage.
- **Canonical URLs.** Beatport uses `/type/{slug}/{id}`, Traxsource `/type/{id}/{slug}`. SynthCrate uses
  `/type/:slug` with `SlugRedirect`; no change needed.
- **Embeds as a traffic lever.** Traxsource offers Embed on track and chart pages. SynthCrate has `/embed/track` and
  `/embed/release` with nothing pointing at them: surface the Embed action on track and release pages first.
- **Crawlable pagination** for charts and listings (§4, §11).
- **Titles.** Beatport's track title template is "{Artists} - {Title} ({Mix}) [{Label}] | …". SynthCrate's templates
  are fixed in `seo.md`; don't change them from this file.

---

## §18 Do not build blind (spec only until a human decides)

- Public-site rendering approach (§0.4, F11).
- A light theme or a theme switch (dark only since D63, PD162).
- A real logo (UX6 ships an "S" monogram placeholder).
- Final copy: Marketing's, and policy text: Legal's (UX8; placeholders in `copy-placeholders-2026-11-28.md`).
- Comments or ratings on tracks (UX5 removed the template's reviews; design new ones on the `Comment` moderation target).
- Decided since this file was written: `/discover` becomes the music browse page (UX4), the template portfolio,
  reviews and saved images are deleted (UX5), every SPA page is themed (UX7). Spec:
  `overnight-prompt-browse-and-template-removal-2026-11-28.md`.
- Curator charts (§5), search (§12), player and previews (§13), follow/playlists (§16).
- BPM/key source: detection vs declaration (§16).
- Any price, cart or buy UI (§0.6).
- The fully-AI / AI-assisted label (F15) and any detection vendor (F10).

---

## §19 Screenshot checklist (`docs/claude/ui-reference/`)

Capture at the same two sizes as this file. Crop out cookie banners and chat widgets. These are reference images
in `docs/`, never imported by the app. Naming: `{site}-{page}-{desktop|mobile}.png`.

| File | URL to capture | Shows |
|---|---|---|
| `beatport-home-desktop.png` | beatport.com | Shell, hero, DJ charts rail, Top 10 column |
| `beatport-top100-desktop.png` | beatport.com/top-100 | Header actions, full row anatomy |
| `beatport-top100-row-hover-desktop.png` | same, hover a row | Row highlight, play overlay |
| `beatport-top100-mobile.png` | same, 375px wide | Mobile row collapse, two-row player |
| `beatport-genre-featured-desktop.png` | beatport.com/genre/house/5 | Genre tabs and sections |
| `beatport-genre-tracks-filters-desktop.png` | beatport.com/genre/house/5/tracks | Filter bar, sort, pagination |
| `beatport-filter-key-desktop.png` | same, Key filter open | Multi-select key filter |
| `beatport-track-desktop.png` | any track page | Header, waveform, metadata strip, Appears On |
| `beatport-player-desktop.png` | any page while a preview plays | Bottom player bar |
| `beatport-release-desktop.png` | any multi-track release | Release header, track table, related rails |
| `beatport-artist-desktop.png` | any artist page | Tabs, bio, Top Ten column |
| `beatport-dj-chart-desktop.png` | any DJ chart | Curator header, chart table |
| `beatport-search-desktop.png` | beatport.com/search?q=disco | Grouped results, placeholder avatars |
| `traxsource-home-desktop.png` | traxsource.com | Tab bar, Top 10 column, DJ Top 10s rail |
| `traxsource-top100-desktop.png` | traxsource.com/top/tracks | Row anatomy, share and embed in header |
| `traxsource-origin-popover-human-desktop.png` | same, hover a green origin icon | "Human Made" popover |
| `traxsource-origin-popover-assisted-desktop.png` | same, hover a purple origin icon | "AI Assisted" popover, vendor chips |
| `traxsource-top100-mobile.png` | same, 375px wide | Mobile row with origin icon kept |
| `traxsource-track-desktop.png` | any track page | Audio Origin strip field, Embed, Appears in N Charts |
| `traxsource-genre-desktop.png` | traxsource.com/genre/4/house | Genre layout |
| `traxsource-just-added-desktop.png` | traxsource.com/just-added | Toggle, per-page, date presets, pagination |

---

## §20 How prompts use this file

- An overnight prompt that touches a public surface cites the sections it implements and copies the relevant
  "SynthCrate target" bullets into its own spec, with exact file paths and current code quoted from live source.
- It still restates every constraint in the Overnight Prompt Standard. This file does not replace that.
- Its benchmark note per phase may point here instead of repeating the comparison, but must re-check the live sites
  if this file is older than about a month: both change often.
- **Help sync.** This file changes no user surface: **no Help change**. Each implementing prompt names its own
  `helpContent.ts` and `user-manual/index.html` changes. The existing article ids most likely affected are
  `discover-browse`, `listener-charts`, `listener-ai-labels` and `listener-report-content`.
- **CLAUDE.md pointer.** `CLAUDE.md`'s "Read these before writing code" table is outside this project's write area.
  The next implementation session should add one row: "Public catalog pages (structure, benchmarks) |
  `docs/claude/ui-reference-2026-11-28.md`".

---

## §21 Sources

Live pages captured 2026-11-28: beatport.com (home, /top-100, /genre/house/5, /genre/house/5/tracks, a track, a
release, an artist, a DJ chart, /search), traxsource.com (home, /top/tracks, a track, /genre/4/house, /just-added,
/our-position-on-ai-music).

- Traxsource, "Our Position on AI Music" (v1, effective 19 Feb 2026): https://www.traxsource.com/our-position-on-ai-music
- Beatport, "Beatport's Stance on Artificial Intelligence": https://support.beatport.com/hc/en-us/articles/52381231418004-Beatport-s-Stance-on-Artificial-Intelligence
- Beatportal, Beatdapp partnership for AI detection: https://www.beatportal.com/articles/1571333-beatport-expands-beatdapp-partnership-to-detect-ai-generated-music
- DJ Mag, Beatport banning fully AI-generated tracks: https://djmag.com/news/beatport-banning-fully-ai-generated-tracks
- Deezer, AI labelling: https://www.deezer.com/explore/features/ai-labelling/
- TechRadar, YouTube Music AI labels and Deezer's planned AI toggle: https://techradar.com/audio/audio-streaming/youtube-music-adds-ai-labels-to-warn-you-about-slop-as-deezer-goes-further-with-new-on-off-toggle-for-millions-of-ai-generated-songs
