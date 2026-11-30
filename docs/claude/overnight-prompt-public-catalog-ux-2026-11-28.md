# Overnight master prompt: public catalog UX (theme, catalog home, creator page) (2026-11-28)

**Requester:** Phi · **Origin:** Engineering Consultation chat 2026-11-28, decisions **UX1, UX2, UX3** (Decisions Log,
`docs/claude/architecture.md`, three rows dated 2026-11-28) · **Mode:** fully autonomous, no user present. Take the
most reasonable reading, record it in the run report, never stop to ask, except where a rule below says STOP.
**Assumed tenancy model:** global catalog + ownership guards (Decisions Log, 2026-11-24). **Assumed soft delete:**
non-tenant `DeletedAt` filter (2026-11-27). **Assumed visibility rule:** `CatalogVisibility` + D11b (taken down 410,
other hidden 404). Do not change any of them.
**Verified against live source** (`main`, HEAD `9e93329`, 2026-11-28). Line numbers are from that checkout; re-find
them by content if they have moved.
**Reference:** `docs/claude/ui-reference-2026-11-28.md` (§0 rules apply to every phase: patterns not pixels,
`frontend.md` wins on anything visual).

**Purpose.** Three changes to the public catalog, each a recorded decision:
- **P1 (UX1):** one shared public catalog layout carrying the After Hours palette on `/` (signed out), `/charts/*`,
  `/genre/*`, `/track/*`, `/release/*`, `/artist/*`.
- **P2 (UX2):** `/` becomes the catalog front page for signed-out visitors; the tattoo-studio copy, tagline and
  meta description go.
- **P3 (UX3):** `/artist/:slug` becomes a music creator page (tracks, releases, bio, social links); the template
  portfolio, reviews and view counting leave that page; the old public artist endpoint gets the suspension check it
  is missing.

---

## 0. Before anything

### 0.1 Git: checkpoint, then branch or resume
Run exactly this, inside `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`:

```bash
git status --short
# if non-empty: commit a checkpoint (never stash). Expected untracked/modified: docs/claude/* from the
# 2026-11-28 consultation and AGENTS.md.
git add -A && git commit -m "chore: checkpoint before public catalog UX"
git checkout main
git branch --list feat/public-catalog-ux | grep -q . && git checkout feat/public-catalog-ux || git checkout -b feat/public-catalog-ux
```
- If the branch already exists, resume: read the run report's progress section and continue from the first unchecked
  phase. Never recreate it.
- If `git status` after the checkpoint shows anything outside `docs/` and `AGENTS.md`, list it in the run report and
  STOP: someone has uncommitted code work.
- Do not push. Do not open a PR.

### 0.2 Baseline (record in the run report before changing anything)
`dotnet build SynthCrate.slnx -c Release` (warnings by code), unit and integration tests (Docker running),
`cd frontend && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test`, and the Playwright suite
(`corepack pnpm exec playwright test`, both colour-scheme projects). Last recorded counts (risk-areas run report, after
review fixes): **unit 1,795 · integration 314 · frontend 1,446 in 135 files, lint 0 errors / 7 warnings · e2e 160
runs**. If your baseline differs, record yours and use it; if anything is red before you start, record it and STOP.

### 0.3 Run report
Create `docs/claude/run-report-public-catalog-ux-2026-11-28.md` with a progress checklist (P1–P4), the baseline, and
a section per phase. Update it at the end of every phase.

---

## 1. Decisions already made / open decisions

| Decision | Source |
|---|---|
| UX1: After Hours palette on the public catalog route families, via one shared layout; follows `prefers-color-scheme`; not forced dark | Decisions Log 2026-11-28 |
| UX2: `/` is the catalog front page for signed-out visitors; signed-in role redirects unchanged | Decisions Log 2026-11-28 |
| UX3: `/artist/:slug` is a music creator page; portfolio/reviews/saved-images/view-count backend left in place, unused by it; old public artist endpoint gets the suspension check | Decisions Log 2026-11-28 |
| Tenancy: global catalog + ownership guards | Decisions Log 2026-11-24 |
| D11b: taken down 410, other hidden 404 | Decisions Log 2026-11-28 |
| D11d: provenance is creator-declared; no detection | Decisions Log 2026-11-28 |

**Open, decide as written and flag in the run report (never guess further):**
1. *Neutral copy.* P2 replaces tattoo copy with the neutral strings given below. Final wording is Marketing's. Use the
   strings exactly; do not write marketing copy of your own.
2. *Genre index threshold.* The home page lists only genres with at least `Seo:MinVisibleItemsToIndex` (default 3)
   visible tracks, the same rule as the genre sitemap shard, so the root page never links to a noindex page. If that
   leaves zero genres the section is hidden, not empty.
3. *The brand mark's pen icon* (`PublicPageHeader.tsx`, `BrandMark`, the inline SVG) is a tattoo-era mark. **Leave it.**
   Report it as a design follow-up.
4. *Tattoo copy outside this run's pages* (`FaqPage.tsx`, `MarketingCtaRow.tsx`, `NotFoundPage.tsx`, any other hit of
   `git grep -i -E "tattoo|studio"` under `frontend/src/features/public`): **list every hit in the run report; do not
   change them.** They belong to the marketing pages, which are out of scope.

---

## 2. Do not touch (with reasons)

- **After Hours token values** in `frontend/src/index.css` (every hex in the `[data-theme="after-hours"]` blocks):
  measured for AA; this run reuses them, it does not change them.
- **The overlay and toast scoping selectors** (`body:has([data-theme="after-hours"]) > :not(#root)` and the
  `[data-sonner-toaster]` one): they already theme portals opened from any themed layout. Changing them risks every
  signed-in screen.
- **`/discover`** (`DiscoverPage.tsx`, its nav links, its sitemap entry, `PortfolioFeed`, saved images): its future is
  an open decision. It stays unscoped and unchanged.
- **Portfolio, reviews, saved images and artist-view backend** (`PublicEndpoints.cs` `/artists/{slug}/reviews`,
  `/portfolio/*`, `/artists/{slug}/view`, `savedImagesApi`, `Review`, `PortfolioImage`, `SavedPortfolioImage`): no
  deletion in this run (UX3). The only backend change to that area is the suspension check in P3.
- **The private creator page** `/artists/:id` (`ArtistDetailPage.tsx`) and `GET /api/v1/artists/{id}`: different
  surface, unchanged.
- **Sign-in, sign-up, marketing and policy pages** (`/login`, `/register`, `/creator-register`, `/features`,
  `/pricing`, `/faq`, `/contact`, `/privacy`, `/terms`, `/refund-policy`): stay unscoped (UX1 scope) and their copy is
  unchanged (open decision 4).
- **Role redirects** (`getRoleRedirectPath` in `frontend/src/app/router.tsx`): a listener still lands on `/discover`
  inside `ClientLayout`, where the onboarding tour mounts (UX2).
- **Embeds and the crawler shell** (`/embed/*`, `/seo-shell/*`, `SeoRendering`): API-rendered, outside the SPA.
- **SEO payloads, JSON-LD, sitemaps, robots** (`Application/Seo/*`): except that P2 reads the same threshold option.
  `SitemapPaths.Marketing` keeps `"/"`.
- **Chart computation and play counting** (`Application/Charts`, `Application/Plays`): the home page only reads
  existing chart snapshots through `GET /api/v1/charts/{type}`.
- Dormant modules (Billing, Payments, PromoCodes, Referrals), `IDormantStudioContext`, any `StudioId`.
- Packages: **no new npm or NuGet package.**

---

## 3. Constraints (restated every time)

No new npm/NuGet packages without flagging them (none are needed). No `useEffect` for data fetching. Approved
`useEffect` uses are DOM events and timers, each with a code comment saying why it is not data fetching
(`PublicPageHeader.tsx` outside-click, `DiscoverPage.tsx` debounce); `frontend.md` keeps no separate list. This run
adds none and deletes one (the artist-view counter in `ArtistPortfolioPage.tsx`). TypeScript strict, no `any`. Explicit C# types (no `var` where the
codebase's convention is explicit types; follow `conventions.md`). MediatR + FluentValidation, no logic in endpoints.
Every endpoint `.RequireAuthorization()` with the right policy, **or** `.AllowAnonymous().RequireRateLimiting("public-read")`
for a public catalog read, exactly as the existing public reads do, each with a row in `architecture.md`'s
"AllowAnonymous Exceptions" section (line ~278; the PR checklist at line ~62 requires it). Ownership enforcement per the recorded tenancy decision (no writes in this run).
Public reads go through `CatalogVisibility` (`WherePubliclyVisible`). Never log PII. Serilog structured logs only.
Tests ship with every change. Tailwind only, no inline styles; shadcn/ui primitives first; `page-*` breakpoints for page
layout; 44px targets (46px frequent controls) as project targets. Use semantic tokens (`text-link`, `bg-primary`,
`text-muted-foreground`, `border`) in new and changed markup, never Tailwind palette colours (`violet-*` etc.).

---

## 4. Phases

Commit once per phase on the branch, message `feat(public-ux): P<n> <what>`. After each phase run the full build and
the suites it touches; fix before moving on.

### P1: Shared public catalog layout with the After Hours palette (UX1)

**Current state (verified).** Each catalog page builds its own shell, unthemed:
- `frontend/src/features/tracks/components/PublicCatalogPages.tsx` lines 19–27:
  ```tsx
  function Shell({ children }: { children: React.ReactNode }) {
    return (
      <div className="flex min-h-screen flex-col bg-background">
        <PublicPageHeader />
        <main id="main-content" className="mx-auto w-full max-w-3xl flex-1 space-y-4 px-4 py-10">{children}</main>
        <SiteFooter />
      </div>
    );
  }
  ```
- `PublicTrackPage.tsx` lines 20–24 and `plays/components/ChartPage.tsx` lines 77–81 repeat the same
  `<div className="flex min-h-screen flex-col bg-background">` + `PublicPageHeader` + `<main id="main-content" …>` +
  `SiteFooter`.
- `ArtistPortfolioPage.tsx` renders `PublicPageHeader` itself (line ~395); it is replaced in P3.
- The After Hours scope today: `data-theme="after-hours"` only on the root div of `AdminLayout`, `ArtistLayout`,
  `ClientLayout`, `OwnerLayout` (`frontend/src/layouts/*.tsx`). `index.css` line 176 comment: "Everything else
  (public portfolios, marketing, embeds, sign-in) keeps the palette above."
- `frontend/e2e/accessibility.spec.ts` lines 245–262 assert that `/login`, `/features`, `/discover` and
  `/artist/maria-silva` have **no** `[data-theme]` and paint the unscoped background.

**Target.**
1. New `frontend/src/features/public/components/PublicCatalogLayout.tsx`:
   ```tsx
   interface PublicCatalogLayoutProps {
     children: React.ReactNode;
     /** "narrow" = today's max-w-3xl reading width; "wide" = the home page's multi-column width. */
     width?: "narrow" | "wide";
   }
   ```
   Renders `<div data-theme="after-hours" className="flex min-h-screen flex-col bg-background">`, then
   `PublicPageHeader`, then `<main id="main-content">` (narrow: today's classes `mx-auto w-full max-w-3xl flex-1
   space-y-4 px-4 py-10`; wide: `mx-auto w-full max-w-6xl flex-1 space-y-10 px-4 py-10`), then `SiteFooter`.
   Export it from `features/public/index.ts`.
2. Replace the shell in `PublicCatalogPages.tsx` (`Shell`), `PublicTrackPage.tsx` and `ChartPage.tsx` with
   `PublicCatalogLayout`. Keep each page's own inner `space-y-*` where it differed (ChartPage uses `space-y-6`: pass
   it through a wrapper `div`, not a new prop).
3. Update the `index.css` comment at line 176 to say the scope is the four role layouts **and**
   `PublicCatalogLayout` (UX1), and that sign-in, marketing, policy, `/discover` and embeds keep the unscoped palette.
   Comment only; no token or selector changes.
4. Update `docs/claude/frontend.md` with a short "Public catalog layout" paragraph (which routes, which width, that
   new public catalog pages must use it).

**Tests.**
- Vitest: `PublicCatalogLayout` renders exactly one `[data-theme="after-hours"]`, the header, `main#main-content`
  and the footer; each of `GenrePage`, `PublicReleasePage`, `PublicTrackPage`, `ChartPage` renders inside it (one
  assertion each, on the loaded state).
- Playwright, `accessibility.spec.ts`:
  - Change "public pages outside the four layouts keep the unscoped palette" to iterate `/login`, `/features`,
    `/discover` only (drop `/artist/maria-silva`; it moves to the next test).
  - New test "public catalog pages render the After Hours palette and pass axe", in both colour-scheme projects,
    for `/charts/top-100`, `/genre/{fixture}`, `/track/{fixture}`, `/release/{fixture}` (mock the API routes the same
    way the file already mocks others): one `[data-theme="after-hours"]`, painted canvas equals
    `AFTER_HOURS[mode].canvas`, `<html>` has no `data-theme`, axe clean. P2 and P3 add `/` and `/artist/{fixture}` to
    this list.
  - On the track page, open the Report dialog and assert the dialog surface paints `AFTER_HOURS[mode].surface` and
    passes axe (proves the portal scoping covers public pages).
- `hardcodedTextColourContrast.test.ts` stays green without new `ALLOWED` entries.

**Help sync.** No Help change: no Help article or manual section describes colours, and the manual has no images
(`grep -c "<img" frontend/public/user-manual/index.html` is 0). No tour change: no tour runs on public pages. State
this in the run report.

**Benchmark note.** Beatport and Traxsource render their public catalogs dark by default (observed 2026-11-28,
ui-reference §2). SynthCrate follows the visitor's OS setting instead (UX1): the After Hours dark set when the
visitor prefers dark, its light set otherwise. A deliberate divergence.

---

### P2: `/` as the catalog front page (UX2)

**Current state (verified).**
- `frontend/src/app/router.tsx` lines 71–77: `IndexRedirect` renders `<HomePage />` when `!role`, otherwise redirects
  to `getRoleRedirectPath(role)`.
- `frontend/src/features/public/components/HomePage.tsx` (50 lines) is the template's landing page, inside
  `PublicContentLayout`:
  ```tsx
  <p className="mt-3 text-muted-foreground">
    Booking, deposits, digital consent forms, design approvals, and studio management
    built for tattoo studios and their clients.
  </p>
  ```
  with links "Discover studios" → `/discover` and "Register your studio" → `/register`, and a nav to
  `/features`, `/pricing`, `/faq`.
- `frontend/src/shared/constants/legalEntity.ts` line 26:
  `export const SITE_TAGLINE = "SynthCrate — booking & studio management for tattoo shops";` and lines 31–32
  `SITE_META_DESCRIPTION = "SynthCrate — booking, deposits, consent forms, and client records for tattoo studios. Ditch the DMs and paper forms.";`
  `frontend/index.html` lines 23, 24, 26, 27, 30, 31 (`<title>`, `description`, `og:*`, `twitter:*`) carry literal copies (the file's comment at line ~9 says `legalEntity.ts`
  wins and `index.html` must be updated to match).
- `PublicPageHeader.tsx`: `BrandMark` links to `/discover` with `aria-label="SynthCrate — Discover studios"` (lines
  11–15); signed out, the nav shows "Sign up" → `/client-register` (which only redirects to `/register`) and
  "Register studio" → `/register` styled with `border-violet-500 text-violet-700 dark:text-violet-400` (lines ~205–220).
- Public reads available today: `GET /api/v1/charts/{type}?limit=` (`top-100`, `hype`, `staff-picks`; staff picks
  honour `limit`, `ChartQueries.cs` line 30), `GET /api/v1/tracks/{slug}`, `/releases/{slug}`, `/genres/{slug}`.
  **There is no list of newest tracks and no list of genres.**

**Target, backend.**
1. `GET /api/v1/tracks?limit={n}`: the newest publicly visible tracks. New `GetLatestPublicTracksQuery(int Limit)` in
   `SynthCrate.Application/Seo/SeoQueries.cs` beside `GetPublicGenreQuery` (same file, same style): `db.Tracks
   .AsNoTracking().WherePubliclyVisible()`, includes as `GetPublicGenreHandler` does, `OrderByDescending(t =>
   t.PublishedAt)`, `Take(limit)`, mapped with `ChartTracks.Map` → `List<ChartTrackResponse>`. Validator: `Limit`
   1–50; the endpoint defaults it to 12. Register in `CatalogEndpoints.cs` beside `/tracks/{slug}`:
   `.AllowAnonymous().RequireRateLimiting("public-read")`. Response wrapper `PublicTrackListResponse(List<ChartTrackResponse> Tracks)`
   in `SynthCrate.Contracts/Responses/SeoResponses.cs`.
2. `GET /api/v1/genres`: genres with at least `Seo:MinVisibleItemsToIndex` visible tracks (same predicate as the
   `SitemapTypes.Genres` case in `SeoQueries.cs` lines 178–181), ordered by `Name`. New `GetPublicGenreListQuery` →
   `PublicGenreListResponse(List<PublicGenreListItemResponse> Genres)` with `PublicGenreListItemResponse(Guid Id,
   string Name, string Slug)`. Register in `SeoEndpoints.cs` beside `/api/v1/genres/{slug}`, same anonymous +
   rate-limit chain.
3. Neither endpoint is cached (the existing `/releases/{slug}` and `/genres/{slug}` are not either), so a takedown
   shows immediately.

**Target, frontend.**
1. RTK Query: `getLatestPublicTracks` (`tracks?limit=12`) in `tracksApi.ts`; `getPublicGenreList` (`genres`) beside
   `getPublicGenre`. Types in `tracks.types.ts`.
2. Rewrite `HomePage.tsx` inside `PublicCatalogLayout width="wide"`:
   - `h1`: `<Wordmark />`, then lede, exactly: "New music made with AI, charted every week. Every track shows how it
     was made."
   - Sections, each an `h2` + its own loading, error (retry button) and empty state, so one failing read never blanks
     the page:
     | Section heading | Source | Link |
     |---|---|---|
     | "Top 10 this week" | `charts/top-100?limit=10` | "View the Top 100" → `/charts/top-100` |
     | "Hype 10" | `charts/hype?limit=10` | "View Hype" → `/charts/hype` |
     | "Staff picks" | `charts/staff-picks?limit=10` | "View all staff picks" → `/charts/staff-picks` |
     | "New tracks" | `tracks?limit=12` | none |
     | "Genres" | `genres` | each genre → `/genre/{slug}`; hidden when the list is empty |
   - Chart and track rows: rank (charts only), title → `/track/{slug}`, creator → `/artist/{slug}` when present,
     "Made with {generator}" (the existing pattern from `GenrePage`). Do **not** build artwork, BPM, key, play or
     price slots (ui-reference §16).
   - Layout: sections stack below `page-md`; at `page-lg` and up, Top 10 / Hype / Staff picks sit in three columns
     and New tracks + Genres span below.
   - When every section is empty (a new catalog): show one `ResourceEmptyState` ("No music yet", body "New tracks
     appear here as creators publish them.") with a link "Upload your music" → `/creator-register`, instead of five
     empty boxes.
   - Do **not** link to `/features`, `/pricing` or `/faq`: they still describe the tattoo-studio product and are
     unpublished by decision UX9 (`overnight-prompt-tattoo-remnant-removal-2026-11-28.md`). Remove the old "Explore"
     nav that linked to them.
   - SEO: keep `title={SITE_TAGLINE}`, `description={SITE_META_DESCRIPTION}`, canonical `/` (move them to whatever
     head mechanism `PublicContentLayout` used; `/` is deliberately not in `ROUTE_META`, per `siteRoutes.ts` line 28).
3. `legalEntity.ts`: `SITE_TAGLINE = "SynthCrate — charts and new music made with AI"`;
   `SITE_META_DESCRIPTION = "Discover AI-generated music on SynthCrate: weekly charts, new tracks and genres, with how every track was made shown on its page."`
   Update `index.html` lines 23, 24, 26, 27, 30, 31 to match, including the `twitter:title` and `twitter:description`
   tags (HTML-escape `&` if any).
4. `PublicPageHeader.tsx`: `BrandMark` → `to="/"`, `aria-label="SynthCrate home"`; signed-out "Sign up" →
   `/register`; replace "Register studio" with "For creators" → `/creator-register`, restyled with tokens (e.g.
   `border-2 border-primary text-link hover:bg-accent`). Keep the "Discover" and "Charts" links and their breakpoints.
   Update the header's code comment that mentions "Register studio".
5. `router.tsx`: no change to `IndexRedirect` logic. Update its comment to say the guest home is the catalog front
   page (UX2).

**Tests.**
- Integration (real MySQL, the existing fixture): `GET /api/v1/tracks` anonymous 200; returns only visible tracks
  (exclude: draft track, track on a draft release, suspended creator, soft-deleted track, taken-down track); newest
  first; `limit` default 12, `limit=0` and `limit=51` → 400. `GET /api/v1/genres`: only genres meeting the threshold,
  ordered by name; a genre whose tracks are all hidden is absent. Both endpoints answer 429 past the `public-read`
  limit if the suite already tests that for another public read (follow the existing pattern; don't invent one).
- Unit: both validators.
- Vitest, `HomePage`: loading state per section; one section's error shows its retry while the others render; the
  all-empty state; genres hidden when empty; no text matching `/tattoo|studio/i` anywhere on the page; links point
  to the right routes; it renders inside `PublicCatalogLayout`.
- Vitest, `PublicPageHeader.test.tsx`: brand mark goes to `/` with the new name; signed-out links are Sign in, Sign
  up (`/register`), For creators (`/creator-register`); no "studio" text.
- Vitest, `router.test.tsx`: guest at `/` sees the home page; a listener at `/` is still redirected to `/discover`.
- Any test asserting the old tagline, description or the strings "Discover studios" / "Register your studio" /
  "Register studio" is updated to the new strings, not deleted. List each in the run report.
- Playwright: add `/` to the P1 themed-pages test (mock the five reads; include one where all are empty).

**Help sync.**
1. `helpContent.ts`: **new article** `id: "catalog-home"`, `roles: EVERYONE`, title "Browse the home page", route
   `/`, keywords `["home", "front page", "top 10", "hype", "staff picks", "new tracks", "genres"]`, summary "The home
   page shows this week's Top 10, Hype 10 and Staff picks, the newest tracks, and the genres to explore.", steps:
   "Open SynthCrate's home page. You don't need an account.", "Each list links to its full chart.", "Open a track to
   see how it was made, or a creator to hear more of their music.", "Pick a genre to see its newest tracks and its
   Top 100.". `relatedArticleIds: ["listener-charts", "listener-ai-labels", "creator-page"]`.
2. `user-manual/index.html`: a matching `<section id="catalog-home" data-role="everyone">` in the same format as
   `#discover-browse` (lede, For, Where `/`, Steps, Related), placed before `#discover-browse`, plus its entry in the
   manual's table of contents/nav if the manual has one.
3. Tour: none. Signed-out visitors get no tour, and the listener's landing page is unchanged (UX2).
4. If the Help search test or a help-index test counts articles, update the count.

**Benchmark note.** Beatport's home page leads with new releases, Top 10 tracks and releases, Hype picks and curated
charts; Traxsource's with its Top 10 column and DJ Top 10s (ui-reference §10, observed 2026-11-28). SynthCrate's v1
uses the lists it already computes. Curator charts and release artwork are deliberately absent (ui-reference §5,
§16). The fraud risk is unchanged: the home page reads the same chart snapshots, it adds no counting.

---

### P3: `/artist/:slug` as a music creator page (UX3)

**Current state (verified).**
- Route: `router.tsx` line 134 `{ path: "/artist/:slug", element: <ArtistPortfolioPage /> }`.
- `features/public/components/ArtistPortfolioPage.tsx` (601 lines): bio, profile-completion nudges for the owner,
  image portfolio with category tabs and a style filter (`aria-label="Filter by tattoo style"`, line ~539), reviews
  (`ReviewSection`), social links, and a view counter:
  ```tsx
  const [recordView] = useRecordArtistViewMutation();

  // Track portfolio view for discovery feed ranking.
  useEffect(() => {
    if (!slug) return;
    void recordView(slug);
  }, [slug, recordView]);
  ```
  It shows **no tracks or releases.**
- Its data: `GET /api/v1/public/artists/{slug}` → `GetPublicArtistQuery`
  (`SynthCrate.Application/Public/Queries/GetPublicArtistQuery.cs` lines 20–27):
  ```csharp
  Artist? artist = await db.Artists
      .IgnoreQueryFilters()
      .Include(a => a.Portfolio)
      .FirstOrDefaultAsync(a => a.Slug == query.Slug && a.DeletedAt == null, ct);

  // The template also hid an artist whose studio was inactive; studios went with tenancy (P2).
  if (artist is null) return null;
  ```
  **Defect:** it never checks `SuspendedAt`, so a suspended creator's bio, photo and social links stay readable while
  `CatalogVisibility.WherePubliclyVisible(IQueryable<Artist>)` (`a.SuspendedAt == null && a.DeletedAt == null`) and
  the creator SEO payload answer 404.
- Data that exists for a music page: `Artist.Bio`, `Artist.ProfileImageUrl`, social links
  (`SocialAccountLinks`, built with `SocialProfileUrlBuilder` in the same handler), the creator's visible tracks
  (`SeoPayloads.cs` `CreatorAsync` already queries them, lines ~198–199), releases.

**Target, backend.**
1. `GET /api/v1/creators/{slug}`: new `GetPublicCreatorQuery(string Slug)` in `SeoQueries.cs`, modelled line for line
   on `GetPublicReleaseHandler` (lines 90–104): `db.Artists.AsNoTracking().WherePubliclyVisible()`; on miss,
   `await seo.BuildAsync(SeoPageType.Creator, q.Slug, ct)` to throw the right 301/404, then `NotFoundException`.
   Response `PublicCreatorResponse(Guid Id, string Name, string Slug, string? Bio, string? ProfileImageUrl,
   List<PublicSocialLinkResponse> SocialLinks, List<ChartTrackResponse> Tracks, List<PublicCreatorReleaseResponse> Releases)`
   and `PublicCreatorReleaseResponse(Guid Id, string Title, string Slug, DateTime? PublishedAt, int TrackCount)`:
   - `Name` via `PublicTrackMapping.CreatorName(a)` (same as every other public payload).
   - `Tracks`: the creator's publicly visible tracks, newest first, at most 50, `ChartTracks.Map`, **distinct by
     track id** (ui-reference §8: Beatport listed one track twice on 2026-11-28).
   - `Releases`: publicly visible releases with at least one visible track (the sitemap's rule), newest first, with
     the visible-track count.
   - `SocialLinks`: built exactly as `GetPublicArtistHandler` builds them (extract the mapping to a shared static if
     you need it twice; do not copy-paste).
   - No portfolio, rating, review count or `IsOwnProfile`.
   Register in `SeoEndpoints.cs` beside `/api/v1/releases/{slug}`: `.AllowAnonymous().RequireRateLimiting("public-read")`.
   Validator: `Slug` not empty, max 120 (as the release validator).
2. Fix the defect: in `GetPublicArtistHandler`, add `&& a.SuspendedAt == null` to the predicate (keep
   `IgnoreQueryFilters()` and its approval comment; it is unrelated). A suspended creator now gets 404 there too.

**Target, frontend.**
1. New `features/public/components/PublicCreatorPage.tsx` inside `PublicCatalogLayout` (narrow), with
   `<SeoHead type="creator" slug={slug} />`:
   - Header: profile image (use `ImageWithFallback`, alt = creator name), `h1` name, bio (use `ShowMoreText` if it is
     long), social links with `VerifiedSocialBadge` as the old page rendered them.
   - "Tracks" section: the existing row pattern (title link, "Made with {generator}"); empty state "No tracks yet"
     ("{name} hasn't published any tracks yet.").
   - "Releases" section: title → `/release/{slug}`, year, "{n} tracks"; hidden when empty.
   - States: loading (`role="status"`), 404 ("Creator not found", "The page may have moved, or the creator's profile
     isn't public.", link to `/charts/top-100`), other error with "Try again" (the release page's pattern).
   - No view counting, no reviews, no portfolio, no profile-completion nudges.
2. `router.tsx`: `/artist/:slug` → `<PublicCreatorPage />`.
3. Delete `ArtistPortfolioPage.tsx` and `features/public/__tests__/ArtistPortfolioPage.test.tsx` **only if**
   `git grep -n ArtistPortfolioPage` shows no other importer after step 2. Keep `ReviewSection`, `CategoryTabs`,
   `publicApi.ts` endpoints and `savedImagesApi.ts`: `/discover` and the private page may still use them. If removing
   the page leaves an RTK Query endpoint with no consumer (`getPublicArtist`, `recordArtistView`,
   `getArtistReviews`), **leave the endpoint** and list it in the run report as dead-for-now.

**Tests.**
- Integration: `GET /api/v1/creators/{slug}` anonymous 200 with only visible tracks and releases (exclude a draft
  track, a track on a draft release, a soft-deleted track, a taken-down track, a release whose tracks are all hidden);
  tracks distinct; suspended creator → 404; soft-deleted creator → 404; a renamed creator slug → 301 to the new slug
  (the behaviour `seo.BuildAsync` gives the release page); the JSON has no `portfolioImages`, `averageRating`,
  `reviewCount`, `isOwnProfile`.
- Integration: `GET /api/v1/public/artists/{slug}` for a suspended creator → 404 (new); for an active one → 200
  unchanged (existing test, if any, still green).
- Unit: the validator.
- Vitest, `PublicCreatorPage`: loading, 404, error + retry, creator with tracks and releases, creator with no tracks
  (empty state, releases hidden), social links rendered, renders inside `PublicCatalogLayout`, no text matching
  `/tattoo|portfolio|review/i`, and no request to `artists/{slug}/view` (assert on the mocked fetch).
- Playwright: add `/artist/{fixture}` to the P1 themed-pages test (axe in both schemes).

**Help sync.**
1. `helpContent.ts` article `creator-page`: summary "Each creator has a public page with their tracks, their releases,
   their bio and any social accounts they've linked."; route `/charts/top-100`; steps: "Open a creator's page from
   their name on a chart, a track or a release, or from a link someone shared.", "The page lists their tracks, newest
   first, and their releases. Each track shows which AI generator made it.", "Linked social accounts appear at the top;
   a Verified badge means the creator proved the account is theirs.", "Open a track to see the full details of how it
   was made, or to report it."; keywords: drop `portfolio`, `reviews`; add `tracks`, `releases`, `music`;
   `relatedArticleIds: ["listener-ai-labels", "creator-social-verification", "listener-report-content"]`.
2. `user-manual/index.html` `<section id="creator-page">` (line ~453): the same text; **Where:** `/artist/<name>`;
   Related links updated to match.
3. `git grep -n -i "creator's page" frontend/src/features/help frontend/public/user-manual` and fix any sentence that
   says the creator page shows a portfolio or reviews (`discover-browse` step 4 only says the lightbox links to the
   creator's page: still true, leave it). List every changed sentence in the run report.
4. Tour: none. No tour step targets the public creator page (`listenerTour.ts` has Discover, Charts, Report, Help).

**Benchmark note.** Beatport's artist page: photo, name, follow, share, Featured / Tracks / Releases / Charts tabs, bio,
latest releases, a Top Ten column (ui-reference §8). SynthCrate v1 has tracks, releases, bio and verified social links;
follow, top tracks of the week and curator charts are deliberately absent until their data exists (ui-reference §16).
A creator page that respects suspension is the B2B-standard behaviour for moderated content: hidden everywhere at once.

---

### P4: Close

1. Full build, unit, integration, frontend (`tsc -b`, lint, vitest) and Playwright (both colour schemes). Record the
   counts against the baseline; the frontend count may drop only by the deleted `ArtistPortfolioPage` tests, and
   state that number.
2. `docs/claude/architecture.md` "AllowAnonymous Exceptions": one row per new endpoint (`GET /api/v1/tracks`,
   `GET /api/v1/genres`, `GET /api/v1/creators/{slug}`). Feature Module Map: add the three new endpoints to the rows for Charts/SEO/Catalog
   as they are organised there; note `PublicCatalogLayout` under the public frontend. Do not add Decisions Log rows
   for UX1–UX3 (they exist); add one only for a choice you made that this prompt did not dictate.
3. `docs/claude/ui-reference-2026-11-28.md`: in §1, mark `/`, `/artist/:slug` and the theme as done by this run (one
   line each, with the run report's name). Change nothing else in it.
4. Run report: progress ticked, counts, every flagged item (open decisions 1–4, dead-for-now endpoints, changed Help
   sentences, updated tests), and the self-check below.

---

## 5. Do not build blind (spec only; do not implement even if it looks small)

Release artwork on any public page (needs a signed URL/CDN path; ui-reference §16) · BPM, key, version, remixer ·
player, previews, play buttons · catalog search · curator charts · follow · "top tracks this week" on the creator page ·
JSON-LD for the home page · theming sign-in, marketing or policy pages · forced dark mode · any change to `/discover` ·
deleting portfolio, reviews or saved images · moving the listener's landing page to `/` · final marketing copy · a new
brand mark.

---

## 6. Final self-check (all must hold; record each in the run report)

- Clean Release build; no new warning codes. All suites green, counts recorded against the baseline.
- `git diff --stat main -- '*.csproj' package.json pnpm-lock.yaml` is empty (no packages).
- No drift into the do-not-touch list: `git diff --name-only main` shows no file under `Application/Charts`,
  `Application/Plays`, `Application/Seo/SeoPayloads.cs`, `SeoRendering.cs`, `layouts/`, `DiscoverPage.tsx`,
  `ArtistDetailPage.tsx`, dormant modules; `index.css` changed only in the line-176 comment.
- Every new endpoint is anonymous **and** rate-limited `public-read`, and reads through `WherePubliclyVisible`.
- No PII in logs (no new log lines are expected; if you added one, it carries ids only).
- `git grep -n -i -E "tattoo|studio" -- frontend/src/features/public/components/HomePage.tsx frontend/src/features/public/components/PublicPageHeader.tsx frontend/src/features/public/components/PublicCreatorPage.tsx frontend/src/shared/constants/legalEntity.ts frontend/index.html`
  returns nothing (the brand mark's SVG has no such text).
- Help: `catalog-home` added in both places; `creator-page` rewritten in both places; P1 "no Help change" stated.
- Axe clean on every themed public page in light and dark.

---

## 7. Final deliverable

**Files written or changed (expected):**
- Backend: `SynthCrate.Application/Seo/SeoQueries.cs` (three queries + validators), `SynthCrate.Contracts/Responses/SeoResponses.cs`
  (new records), `SynthCrate.API/Endpoints/CatalogEndpoints.cs` (`/tracks`), `SeoEndpoints.cs` (`/genres`,
  `/creators/{slug}`), `SynthCrate.Application/Public/Queries/GetPublicArtistQuery.cs` (suspension check), tests in
  `tests/SynthCrate.UnitTests` and `tests/SynthCrate.IntegrationTests`.
- Frontend: `features/public/components/PublicCatalogLayout.tsx` (new), `HomePage.tsx`, `PublicCreatorPage.tsx`
  (new), `PublicPageHeader.tsx`, `features/public/index.ts`, `features/tracks/components/PublicCatalogPages.tsx`,
  `PublicTrackPage.tsx`, `features/plays/components/ChartPage.tsx`, `features/tracks/tracksApi.ts`, `tracks.types.ts`,
  `app/router.tsx`, `shared/constants/legalEntity.ts`, `index.html`, `index.css` (comment only),
  `features/help/helpContent.ts`, `public/user-manual/index.html`, deleted `ArtistPortfolioPage.tsx` and its test
  (if unreferenced), tests beside each, `e2e/accessibility.spec.ts`.
- Docs: `docs/claude/frontend.md`, `docs/claude/architecture.md` (Module Map), `docs/claude/ui-reference-2026-11-28.md`
  (§1 status lines), `docs/claude/run-report-public-catalog-ux-2026-11-28.md` (new).

**Commits:** one per phase, `feat(public-ux): P1 shared public catalog layout with the After Hours palette`,
`feat(public-ux): P2 catalog front page at /`, `feat(public-ux): P3 music creator page at /artist/:slug`,
`docs(public-ux): P4 close and run report`.
