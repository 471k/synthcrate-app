# Overnight prompt: the Pressing theme, run 2 of 4: public pages (D64, 2026-12-24)

**Requester:** Phi. Look approved in chat 2026-12-23 20:41; home page answers N58 to N60 on 2026-12-23 17:47; this prompt asked
for in chat 2026-12-24 14:38. Facts read by Desktop from `main` `ab63c51` on 2026-12-24.
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing pushed.
**Order:** after D67 (`desktop-prompt-back-position-2026-12-24.md`) has merged.
**Scope:** the public site, signed out and signed in: home, header, footer, track, release, creator, genre, charts, Discover,
search, player bar; the share image, the manual's colours, the embed card. One C# string changes (Phase F). No API, database,
migration or package.
**GitHub:** one branch, one PR; Code merges it itself under PD145 when §9 is clean, the 7 required checks are green on the PR
head, there is no conflict and no STOP. Never push to `main`, never force-push, no closing keyword followed by `#<number>`.
**Deploying:** not part of this run. CD stays disabled.

```bash
git status --short          # first. Dirty: commit `chore: checkpoint before theme-public`, never a stash
git checkout main && git pull --ff-only && git checkout -b feat/theme-public-2026-12-24
git config core.hooksPath .githooks
```
Leave the untracked `.claude/settings.local.json` out of every commit.

## 0. Live-state check (report and STOP if it differs)

```bash
git fetch --prune origin
git log --oneline ab63c51..origin/main --first-parent    # only D67's merge ("... fix/back-position-2026-12-24")
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'   # Dependabot only
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline:** the counts in D67's run report, rerun once. If D67 stopped or isn't merged: STOP.
Read `frontend.md`, "Surfaces and keys", before writing any class.

## 1. Decisions

Record in the `architecture.md` Decisions Log:
- **PD158 (N58):** the home page gets a featured track and wider charts, the header a Charts menu, the footer three groups.
- **PD159 (N59):** the featured track is this week's No. 1, else the first staff pick, else the newest track.
- **PD160 (N60):** Charts in the header is a menu of the three charts.
- **PD174 (Desktop, from PD161 "every page"):** the embed card takes the palette only: system font, no motion, no images of
  records. The crawler shell stays unstyled: no visitor sees it, and it must keep the SPA's content, not its look.
Code's own decisions follow D67's last number.

**Keep:** PD161 to PD163 (theme, dark only, motion and glow), PD169 to PD173, PD133 and PD135 (five lines: blue and orange belong
to them alone), PD149 (no preview: no control, no words), PD40 (Discover shows at least 10 rows), PD88 and PD97 (Sort), PD92
(header row width), PD156, PD157, D39 (declared and detected stay apart), O8 (detection wording is final), UX8 (copy is Marketing's).
**Flag, never guess:** any new visitor wording beyond §3; an official logo.

**Approved by Phi on screens:** home (desktop and phone) and the track page. **Not drawn:** release, creator, genre, charts,
Discover, search. For those, §3 D applies the same materials with the fewest changes; put their screenshots first in the report.

## 2. Values (new; everything else exists since D63)

```css
/* index.css */
@utility page-grooves {   /* rings spreading from the record, behind the first screen; decorative */
  background-image: repeating-radial-gradient(circle at var(--groove-x, 74%) 400px, rgb(255 255 255 / .05) 0 1px, transparent 1.5px 11px);
  mask-image: radial-gradient(circle at var(--groove-x, 74%) 400px, #000 200px, transparent 900px); }
@utility record-disc {
  border-radius: 9999px;
  background-image:
    conic-gradient(from 20deg, transparent 0 6%, rgb(242 242 244 / .2) 11%, transparent 17% 48%, rgb(242 242 244 / .26) 57%, transparent 65% 100%),
    repeating-radial-gradient(circle, #0B0B0B 0 2px, #1F1F20 2.6px 4px);
  box-shadow: 0 0 0 2px #050505, inset 0 0 0 5px #111112, 0 40px 70px -20px #000; }
@utility flare {   /* a soft ring of light; the mask sets where. Two rings: label and rim */
  border-radius: 9999px; pointer-events: none;
  background-image: conic-gradient(rgb(108 255 58 / .14), rgb(108 255 58 / .95) 14%, rgb(108 255 58 / .14) 34%, rgb(108 255 58 / .62) 58%, rgb(108 255 58 / .14) 80%, rgb(108 255 58 / .14));
  animation: flare-turn 13s linear infinite paused; }
@keyframes flare-turn { to { transform: rotate(360deg); } }
```
- Page background of public pages: `linear-gradient(180deg, #19191A 0, var(--color-background) 560px)`.
- Label ring: `inset 25%`, mask `radial-gradient(closest-side, transparent 61%, #000 67%, transparent 100%)`, opacity .8, 13 s. Rim ring: `inset
  -7%`, mask `transparent 83%, #000 88.5%, transparent 100%`, opacity .75, 22 s, reversed. Dome ring: 38 px outside the key, mask `52%, 60%, 100%`, 11 s.
- The approved look adds `filter: blur(6px to 8px)` to the rings. First try softer mask stops without `blur`; keep the blur only
  if the two look different side by side, and then only with the performance rule in A.
- **Headlines:** `font-display font-bold tracking-tight` now also covers the public pages' section `h2`s and the rank numbers of the
  home page's Top 10 and Hype 10. Update the rule and the allowed list in `typography.test.tsx` and `frontend.md`. Body, controls,
  tables and every signed-in area stay DM Sans.

## 3. The change

### Phase A. The record

`frontend/src/shared/components/RecordArt.tsx`: `{ coverUrl, placeholderKey, playing, className }`. A square sleeve (`CoverArt size="lg"`,
`max-w-none`, eager) at 67% of the width with the disc half out behind it, aspect 1.28 to 1, green label, two `flare` rings.
Everything but the sleeve's image is `aria-hidden`.

**Motion rule (PD163), in one place.** The rings carry `data-playing`; `[data-playing="true"]` sets `animation-play-state: running`.
`playing` is `selectTrackStatus(state, track.id) === "playing"` for the track this record shows, so another track in the player
doesn't move it, `loading` doesn't, and pausing stops it where it is. `@media (prefers-reduced-motion: reduce)` sets `animation: none`.
No `useEffect`, no timer, no JavaScript animation. Only `transform` moves.

**Phones.** Measure at 390 px in the built site with CPU slowed 6 times (CDP), a track playing, 10 s: frames later than 50 ms,
and main-thread time against the same page paused. If more than 5% of frames are late, or the main thread works more than 5%
longer, the rings stay still below `page-md` (`max-page-md:animate-none`), for everyone. No device sniffing. Report the numbers.

**Tests:** still at first, moving only for its own playing track, still when paused, loading, or another track plays, still under
reduced motion (e2e, computed `animation-play-state` and `animation-name`); decorative parts hidden from assistive technology.
**Benchmark.** Beatport, Bandcamp and SoundCloud show a flat square cover: a deliberate divergence (brand). WCAG 2.2.2 holds because
Pause stops the motion. **Help:** no Help change (decoration).

Commit: `feat(theme): record artwork that lights up while its track plays`.

### Phase B. Home page (PD158, PD159)

**Today** (`HomePage.tsx`): the `h1` is the wordmark, then one sentence, then `<div className="grid gap-10 page-lg:grid-cols-3">` with three
compact lists, New tracks, Genres. **Target, in this order:**

1. **First screen.** Two columns from `page-md`, text left, `RecordArt` right; below that the record comes first.
   - `h1`: `New music made with AI, charted every week.` (the first half of today's sentence), `text-2xl`, at most 25rem wide.
   - Label by kind, `text-success-text font-semibold`: `No. 1 this week` / `Staff pick` / `New`.
   - `h2`, the track's title: `font-display`, 48 px, 64 from `page-md`, 84 from `page-lg`; over 28 characters one step smaller, over 60 two.
     It wraps (`break-words`), never truncates.
   - Creator (link; plain text without a slug), genre (link), length, separated by commas. A missing value goes with its comma.
   - Play: `PlayButton` with a new variant `dome`: 92 px, round, `key-lit`, in a 9 px `surface-well` ring, with the dome flare
     (moves by the same rule). Only with `hasPreview`. Its name stays "Play {title} by {creator}".
   - `Open track`: `Button variant="outline" asChild`, accessible name `Open track: {title}`.
   - The second half of today's sentence is not lost: it is what the next panel shows.
2. **How it was made**, `surface-plate`: `h2` `How it was made`, link `What the five parts are` (`FIVE_PARTS_HELP_HREF`). A `<ul>` in
   `PART_ORDER`: `PART_SHORT_LABELS`, the part's `ProvenanceLine` (`seed={track.id}`) in a 30 px `surface-well`, `ORIGIN_SHORT_LABELS`. Below
   `page-md`: label and word on one line, the well full width under them. Left out when `partOrigins` doesn't parse.
3. **Top 10 this week**, `surface-plate`, two columns from `page-lg`, filled downwards (1 to 5, 6 to 10); one column with 5 or fewer.
4. **Staff picks**, a crate (below). 5. **Hype 10**, as 3. 6. **New tracks**, a crate.
7. **Genres**: `buttonVariants({ variant: "outline" })` links, 44 px. Hidden when empty, as today.
8. **Upload your music**, `surface-plate`: `Say how each part was made, choose a genre and publish. Your track then shows its five
   lines wherever it is listed.` and the outline link `Create a creator account` to `/creator-register`. Placeholder copy (UX8).

Section links sit to the right of their heading, 44 px targets. New tracks gains `Discover all tracks` to `/discover`.
`everyListEmpty` keeps today's single empty state and shows none of 1, 2 or 8.

**Which track (new pure helper `features/public/featuredTrack.ts`).**
```ts
export type FeaturedKind = "number-one" | "staff-pick" | "newest";
export function pickFeaturedTrack(top: ChartEntry[], picks: ChartEntry[], latest: PublicCatalogTrack[]): { kind: FeaturedKind; track: PublicCatalogTrack } | null
```
Take `rank === 1`, not `entries[0]`. Use the three queries the page already runs: **no new request.** A source counts once its query
has succeeded or failed; a failed one counts as empty. Wait for Top 100, then Staff picks, then New tracks, so the panel never
swaps after it has painted. All settled and nothing found: no panel. Queue for `number-one`: the Top 10; otherwise the track alone.

**Rows on the plates.** `TrackListVariant` gains `"plate"`; `TrackRow` renders it, no second row component:
rank (`font-display text-xl`), 48 px cover (new `CoverArt` size `row`), title and creator, the five lines in a 132×46 `surface-well`, a round
44 px `key-raised` play button (`PlayButton variant="round"`), the actions menu.
- The lines' well is `RowProvenance`'s button in this variant (new prop `trigger="lines"`): same name, same panel, no sparkle icon.
- Below `page-md` the well is hidden and the actions menu's info block starts with the words: `CLASSIFICATION_LABELS`, then `Made with
  {generator}`. Every row must offer how the track was made, at every width.
- At 320 px the title keeps at least 64 px; at 1100 and 1280 at least 120. The "Fully AI" tag follows its existing 9.5rem rule.
- `table` and `compact` rows render exactly as before.

**A crate** (`features/public/components/TrackCrate.tsx`): a `surface-well` with a sideways-scrolling `<ul>`. Each item: the top of a disc
behind a square cover, 176 px (150 below `page-md`), linking to the track; title, creator (its own link), and the classification label;
an `overlay` `PlayButton` with the crate's queue. Focus scrolls an item into view. The end of the list is reachable by keyboard, touch and
a thin visible scrollbar. No arrows, no autoplay, no hover movement. Share and Report are on the track page.

**Loading, error, empty:** each list keeps its own three states (`HomeSection`). Skeletons have the final heights for the first
screen, plates and crates: layout shift at most 0.1 with answers delayed 300 to 1200 ms in every order. The cover on the first
screen gets `fetchPriority="high"`.

**Risk, stated in the code comment:** the first screen raises the reward for faked plays. `Plays:IngestionEnabled` stays false (N47),
so for now it usually shows a staff pick or a new track. A taken-down No. 1 falls to the next source, never to rank 2: test it.

**Tests:** the helper (rank 1 not first in the array; each fallback; null); the first screen (each label; no Play without a
preview; no lines panel with a bad code; missing values); skeleton first, and no swap when answers arrive out of order; the same
five reads as today; plate rows at 320, 390, 800, 1100, 1280; crates by keyboard; axe at 1280 and 360; no sideways page scroll at
320 or at 200% text. `e2e/home-front.spec.ts` is new and joins `playwright.built.config.ts`.

**Benchmark.** Beatport's landing pages mix staff-picked lists, charts and releases in sideways rows of covers, with a play control on
each (https://www.beatport.com/crate-diggers, search result read 2026-12-24; confirm in a browser). **Partial** today, **Present** after.
Divergences: who made each part, on the first screen; no price.
**Help:** `helpContent.ts` `catalog-home` and `user-manual/index.html#catalog-home`, same texts in both.
Summary: `The home page features one track, usually this week's number one, then shows how it was made, the Top 10, Staff picks,
Hype 10, the newest tracks and the genres to explore.` New step 2: `At the top, select the play button to hear a preview of the
featured track, or "Open track" for its page. The play button shows only when the track has a preview.` Step 3: `Each list links to
its full chart or to Discover, beside its title. Staff picks and New tracks scroll sideways.` Keywords: `featured`, `number one`.
`listener-preview-player`, step 1: add that on the home page the play button is at the end of a row. Tours: none (signed-in
listeners never see `/`).

Commit: `feat(public): the home page with a featured track, charts and crates`.

### Phase C. Header and footer (PD158, PD160)

**Header** (`PublicPageHeader.tsx`). Stays sticky, 57 px, at the content's width; `HEADER_FOLD_BELOW_REM` unchanged.
- Bottom edge `border-rule`; the search box is `surface-well`; `For creators` becomes a raised key (`buttonVariants({ variant: "outline" })`), not
  the green outline.
- `ChartsNavLink` becomes `ChartsMenu` on the `DropdownMenu` the file already uses. Trigger: a `<button>` `Charts` with a chevron, `navClass`,
  `hidden sm:inline-flex`, the 2 px line and `aria-current="true"` on `/charts/*`. Items: `top-100`, `hype`, `staff-picks`, each a `Link`
  with `CHART_TITLES` and, under it, `CHART_DESCRIPTIONS` as its description; `aria-current="page"` on the open one. Opens on click, Enter,
  Space and Down, never on hover; Escape returns focus.
- Folded `SiteMenu`: `Charts` becomes the three titles.
- `plays.types.ts` has only type imports: check that using it doesn't pull `playsApi` into the entry chunk.

**Footer** (`SiteFooter.tsx`), on `surface-well`, at the content's width, two columns below `page-md`: the wordmark and year, then
`Listen` (Discover, Top 100, Hype, Staff picks, Search), `Create` (Create a creator account, Sign in), `Help and policies` (today's links,
same order, Help first, Refund Policy only with `FEATURES.billing`). Each group is a `<nav>`; the last keeps `aria-label="Help and policy
links"`. Signed in, `Create` is left out. Links at least 32 px tall. The player bar must not cover the last line.

**Tests:** `PublicPageHeader.test.tsx` lines 217 to 383 assert a Charts **link**: update to the menu, its current state and the folded items.
`SiteFooter.test.tsx`: today's assertions pass with a store wrapper; add the groups. `public-header-footer.spec.ts` and `mobile-header.spec.ts`
in full; line 80 of the first reads the Charts link.
**Benchmark.** Beatport's top bar opens Genres from the header (same source). **Partial** today, **Present** for charts. A genre menu: §5.
**Help:** `listener-charts`, step 1, and manual line 636: `Open "Charts" in the menu, or in the site header on wider screens, and choose
Top 100, Hype or Staff picks. On a phone with large text, the three are under "Menu".` `catalog-home`, one more tip: `The bottom of every
page also links to Discover, the charts and search.` Check lines 59 (`helpContent.ts`) and 675 (manual) still hold. Tours:
`listener-charts-nav` belongs to the signed-in menu; confirm, no change.

Commits: `feat(public): charts menu in the site header`, `feat(shared): grouped footer`.

### Phase D. The other public pages

**Track page** (`PublicTrackPage.tsx`, approved), `width="wide"`:
- `RecordArt` left (the sleeve still links to the release, named by it), title right (`h1`, 40 px, 64 from `page-lg`, same length steps), `by
  {creator}`, the `ProvenanceBadge` (keeps its tour anchor), then a row: play (`dome`), `Share` and `Report`. Share reuses `TrackRowActions`'
  logic (extract `useShareTrack`): `Share` where the browser can share, else `Copy link`. `Manage this track` stays for admins.
- Facts in one `surface-well` `<dl>`: Release (link), Genre (with sub-genre), Released, Length. A missing one is left out.
- `TrackOriginBlock` stays one section with one `h2`: two plates side by side from `page-lg`, "Declared by the creator" and "Detected",
  in that order, every word unchanged. `DeclaredPart`'s lines go into wells. The detection meter's fill becomes `bg-foreground`: green would
  read as "good", and blue and orange belong to the five lines.
- Error and gone states keep their texts.

**Release:** `RecordArt` in place of the 256 px cover; `playing` when the player's track is one of the release's. **Creator:** header image and
photo unchanged, the photo and name block on a `surface-plate`, releases as a crate-style grid of covers. **Genre, charts, search:** titles in
`font-display` at 36 px; the chart and result-type links become the well-and-raised-key strip that `TabsList` has, as links with
`aria-current`. **Discover:** only the title. Lists there stay flat on the page, with hairlines: a panel would cost rows.
Pinned numbers hold: 57 px rows, Discover's list top at most 286 and 354, 10 and 9 whole rows.

**Tests:** existing specs of each page; facts with missing values; share and copy; axe on each page at 1280 and 360; the density tests
unchanged. **Benchmark.** Bandcamp's and Beatport's track pages put cover, title, play and facts on the first screen: **Partial** today,
**Present** after; check both and cite. Detection beside declaration has no peer: a known divergence.
**Help:** `listener-preview-player` says the track page's button is "next to the title": make it "under the title". Check the articles on
reporting a track and on sharing name the buttons as they are now, and the tour anchors `listener-report-button`,
`listener-provenance-lines`, `listener-ai-score` and `listener-provenance-badge` still point at one visible element each.

Commits: `feat(tracks): the track page in the new look`, `feat(public): release, creator, genre, chart and search pages`.

### Phase E. Player bar

`PlayerBar.tsx`: same height, controls and order.
- The bar is a plate: `surface-plate`, square corners at the screen's edge. Play: round `key-lit`; previous, next: round `key-raised`; close and
  mute stay quiet.
- Sliders stay native `<input type="range">`. New utility `range-cut`: the track is a `surface-well` channel with a green fill up to the thumb,
  the thumb light grey, 16×26 px, the target still 44 px. The fill's width comes from a custom property set through React's `style`
  prop (allowed by the CSP: it is a script write, not a `style=""` attribute; `AiDetectionPanel` does the same). WebKit and Firefox both.
- **Bug to fix:** the error line uses `text-destructive`, the button fill, 2.84:1 on this background. Use `text-destructive-text`. The same
  mistake is on icons in `ConfirmChangeEmailPage.tsx:62`, `VerifyEmailPage.tsx:85`, `FeedbackDialog.tsx:301`: fix those three words too, and make
  `hardcodedTextColourContrast.test.ts` fail on `text-destructive` outside dormant modules.

**Tests:** `Player.test.tsx`, `preview-player.spec.ts`; keyboard steps on both sliders; forced colours show track, fill and thumb; axe.
**Benchmark.** SoundCloud and Beatport keep one bar at the bottom: **Present** already. **Help:** no Help change (names stay).

Commit: `feat(player): the bar in the new look`.

### Phase F. Share image, manual, embed card

1. **Share image.** `scripts/generate-og-image.mjs`: same words, new look: `#131314`, grooves, a record at the right, Bodoni wordmark and Bricolage
   tagline embedded as `data:` fonts with the "font did not load" guard of `generate-app-icons.mjs`. Regenerate `og-image.png`: 1200×630,
   under 300 KB. Text at least 28 px. `frontend.md` "Placeholder brand assets".
2. **Manual** (`public/user-manual/index.html`): colours only, no rewritten text. Canvas, card, sidebar, border, text, muted, link and accent take
   the palette's values. Dark only (PD162): remove the light values, `data-theme`, the "🌓 Theme" button and its script; clear its saved
   setting. `@media print` stays black on white. Role badges and tabs become neutral (`#2A2A2C`, text `#F1F1F2`), the open one with a green
   line: today white on `#94a3b8` is under 3:1, and blue is the AI line's colour. No white text on green. Check every pair, and that
   search, printing one section and the `#` links still work. If `manifest`, `nginx` or the CSP names the removed script, update it.
3. **Embed card** (`SeoRendering.cs`, `EmbedRenderer.Render`, PD174): only the `<style>` string: page `#131314`, text `#F1F1F2`, second line `#A9A9AD`, link
   `background #6CFF3A; color #0E1F07; border-radius 10px`, focus outline `#F1F1F2`. No new markup, script, font or request. `SeoShellRenderer`
   doesn't change.

**Tests:** `brandAssets.test.ts`; `SeoTests`: the embed holds the new colours and none of the old, and `SeoShellRenderer`'s output is unchanged;
`SeoEndpointTests` green; axe on the manual and on a rendered embed.
**Benchmark.** Bandcamp's and SoundCloud's embeds carry the site's own look: **Partial** today, **Present** for colours. Confirm and cite.
**Help:** the manual loses its theme button; search the articles for it (Desktop found none on 2026-12-24).

Commits: `feat(brand): share image in the new look`, `feat(help): the manual in the site's colours`, `feat(seo): embed card colours`.

## 4. Do not touch

- `chore/extraction`, commit `c2508a9`: never pushed (public repo). CD disabled. No migration, package or endpoint.
- Sign-in, sign-up, account and creator areas (D65), admin (D66), except the three icon colours in E. E-mail templates (violet; D65).
- `provenanceLinePaths.ts`; the wording and logic of detection; `CatalogVisibility`; `Plays:IngestionEnabled` (stays false).
- `SITE_TAGLINE`, `SITE_META_DESCRIPTION`, the page heads, JSON-LD, sitemap, `SeoShellRenderer`. The `h1` words above aren't a new claim.
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing, the pricing page). `k8s/`. Dependabot PRs.
- D61's prompt file: superseded, never run it.

## 5. Do not build blind

A hand-picked feature with dates; a genre menu in the header; a "newest releases" read; a server-rendered home page (F11); an audio
player inside embeds (F7, N46); queue and playlists (PD123); a real logo; any price or buy control.

## 6. Constraints

- No new npm or NuGet package. RTK Query for all data; no `useEffect` for fetching (approved exceptions: `conventions.md`). This run needs no
  new effect.
- TypeScript strict, no `any`. Explicit C# types, no `var` for non-obvious ones. (Not triggered here: MediatR and FluentValidation with a
  validator per endpoint; `.RequireAuthorization("<Policy>")` or an AllowAnonymous row; `OwnershipGuard` and a 404 integration test on
  owned writes and non-public reads.)
- Tailwind classes and `index.css` utilities; new shadows go through `--tw-shadow` (PD169). The CSP refuses `style=""`. No raw palette classes.
- Text over a gradient isn't checked by axe: add the new pairs to `pressingTheme.test.ts`.
- **Leave room in every line that must not wrap:** text is wider on Linux than on Windows (D62). Ask for at least 16 px to spare.
- Never log PII, storage keys or addresses; no IPs in clear; no secrets; no `console.log`; Serilog templates only.
- Entry chunk at most 308 KB (the home page is its own chunk); built CSS at most 15% larger. Report both.

## 7. After each phase

```bash
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle && pnpm test:e2e:built
pnpm exec playwright test e2e/home-front.spec.ts e2e/public-header-footer.spec.ts e2e/public-page-breakpoints.spec.ts e2e/mobile-header.spec.ts e2e/track-row-tag.spec.ts e2e/preview-player.spec.ts e2e/scroll-restoration.spec.ts
```
Phase F also: `dotnet build SynthCrate.slnx -c Release` and both .NET test projects. Never start a phase on a red build; PD65 applies.
Before the PR, run the browser suite once in the Linux container, as D63 did.

## 8. Docs in the same change

`frontend.md`: "Public catalog layout" (home, header, footer, plate rows, crates), "Surfaces and keys" (`surface-plate` in use, `record-disc`,
`flare`, `range-cut`), "Typography", "Player", "Placeholder brand assets". `ui-reference-2026-11-28.md`: "Done since" and §10.
`copy-placeholders-2026-11-28.md`: the new strings. `architecture.md`: Decisions Log, module map.

## 9. Final self-check

1. Clean build; every suite green in full, the built-site one included; `dotnet format SynthCrate.slnx --verify-no-changes`; lint 0 errors;
   sizes within §6; counts against §0.
2. `git diff --stat main`: `frontend/`, `docs/claude/`, `SeoRendering.cs` and its tests. Nothing from §4.
3. With nothing playing, no element on any public page has a running animation, spinners aside; nor under reduced motion while playing.
4. `/` makes the same requests as before. No PII or console output.
5. Help changed in B, C and D as written; "no Help change" stated with its reason elsewhere.
6. Screenshots at 1280 and 390, before and after: `/` with a No. 1, with a staff pick, and empty; a track with and without a preview; a
   release, creator, genre, chart, Discover, search; the open Charts menu; the player bar; the share image; the manual; an embed.

## 10. Deliverables

- Commits as named, plus `docs(claude): D64 decisions, theme notes and run report`.
- `docs/claude/overnight-prompt-theme-public-2026-12-24.md` (this file, moved by Code) and
  `docs/claude/run-report-theme-public-2026-12-24.md`: built, the undrawn pages first, phone numbers, contrast, deviations, open
  decisions, test counts, Help surfaces, known gaps, local verify commands.
- `claude-shared\handoffs\code-instructions-desktop-<date>.md`, a refresh at the top of the newest handoff, `log.md` lines.
