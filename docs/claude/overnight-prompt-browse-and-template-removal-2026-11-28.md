# Overnight master prompt: site-wide palette, `/discover` as music browse, template portfolio/reviews removal (2026-11-28)

**Requester:** Phi · **Origin:** Engineering Consultation chat 2026-11-28, decisions **UX4–UX8** (Decisions Log,
`docs/claude/architecture.md`, rows dated 2026-11-28) · **Mode:** fully autonomous, no user present. Take the most
reasonable reading, record it in the run report, never stop to ask, except where a rule below says STOP.
**Assumed tenancy model:** global catalog + ownership guards (2026-11-24). **Assumed soft delete:** non-tenant
`DeletedAt` filter (2026-11-27). **Visibility:** `CatalogVisibility` + D11b. Do not change any of them.
**Depends on:** `overnight-prompt-public-catalog-ux-2026-11-28.md` (UX1–UX3) **merged into `main`**. Section 0.1
checks this and stops if it is not.
**Verified against live source** on `main` HEAD `9e93329` (2026-11-28), i.e. **before** UX1–UX3 ran. Files that run
touched (`PublicPageHeader.tsx`, `HomePage.tsx`, `router.tsx`, `ChartPage.tsx`, `PublicCatalogPages.tsx`,
`PublicTrackPage.tsx`, `legalEntity.ts`, `index.html`, `e2e/accessibility.spec.ts`, the new `PublicCatalogLayout.tsx`,
`PublicCreatorPage.tsx`, `SeoQueries.cs`, `CatalogEndpoints.cs`, `SeoEndpoints.cs`) are described by their expected
post-UX1–UX3 state: **re-read them before editing** and follow what is actually there. Line numbers elsewhere are from
`9e93329`; re-find by content if they moved.
**Reference:** `docs/claude/ui-reference-2026-11-28.md` (§0 rules; §11 for browse).

**Purpose.**
- **P1 (UX7, UX6):** the After Hours palette on every SPA page from one wrapper; a neutral monogram replaces the
  header's tattoo-pen icon.
- **P2 (UX4):** `/discover` becomes the music browse page (all visible tracks, filters, numbered pages).
- **P3 (UX5):** delete the template's portfolio images, reviews and saved images, end to end.
- **P4:** close, docs, run report. (UX8, the copy list, is a doc already written: `docs/claude/copy-placeholders-2026-11-28.md`.)

---

## 0. Before anything

### 0.1 Git: gate, checkpoint, then branch or resume
Run exactly this, inside `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`:

```bash
git status --short
# if non-empty: commit a checkpoint (never stash)
git add -A && git commit -m "chore: checkpoint before browse and template removal"
git checkout main
# Gate: UX1–UX3 must be on main.
git cat-file -e main:frontend/src/features/public/components/PublicCatalogLayout.tsx \
  && git cat-file -e main:frontend/src/features/public/components/PublicCreatorPage.tsx \
  || { echo "ABORT: public catalog UX run (UX1-UX3) is not on main"; exit 1; }
git branch --list feat/browse-and-template-removal | grep -q . && git checkout feat/browse-and-template-removal || git checkout -b feat/browse-and-template-removal
```
- If the gate aborts: write the reason to `docs/claude/run-report-browse-and-template-removal-2026-11-28.md` on the
  current branch, commit it, and STOP.
- If the branch exists, resume from the run report's first unchecked phase. Never recreate it.
- If the checkpoint contains anything outside `docs/` and `AGENTS.md`, list it in the run report and STOP.
- Do not push. Do not open a PR. Do not run any migration against a database other than the local/dev one and the
  integration fixture.

### 0.2 Baseline
Same commands as the UX1–UX3 prompt §0.2 (build, unit, integration, `tsc -b`, lint, vitest, Playwright in both colour
schemes). Use the UX1–UX3 run report's final counts as the expected baseline; record yours. Anything red: record it and
STOP.

### 0.3 Run report
Create `docs/claude/run-report-browse-and-template-removal-2026-11-28.md`: progress checklist (P1–P4), baseline,
one section per phase, and a top-level **"Before you deploy this branch"** section (see P3, data gate).

---

## 1. Decisions already made / open decisions

| Decision | Source |
|---|---|
| UX4: `/discover` = music browse; same URL; filters genre, generator, vocals; numbered pages; portfolio feed goes | Decisions Log 2026-11-28 |
| UX5: delete portfolio images, reviews, saved images end to end; keep profile photo, bio, social links | Decisions Log 2026-11-28 |
| UX6: neutral "S" monogram from `Wordmark.tsx` replaces the pen icon | Decisions Log 2026-11-28 |
| UX7: one `data-theme="after-hours"` wrapper in `main.tsx` for every SPA page; embeds stay neutral | Decisions Log 2026-11-28 |
| UX8: copy is Marketing's, legal text is Legal's; placeholders listed in `copy-placeholders-2026-11-28.md` | Decisions Log 2026-11-28 |
| UX1–UX3 (shared catalog layout, catalog home, creator page) | Decisions Log 2026-11-28 |

**Open, decide as written and flag in the run report:**
1. *Data gate (UX5 assumption).* This run assumes no deployed environment holds real portfolio, review or
   saved-image rows, or real objects under the portfolio storage prefix. You cannot verify deployed environments.
   Write the "Before you deploy this branch" section exactly as specified in P3 and do nothing else about it.
2. *Genre filter values.* The genre filter offers the genres returned by `GET /api/v1/genres` (UX2's list, thin
   genres excluded). A genre slug passed in the URL that exists but is thin still filters correctly; a slug that does
   not exist answers 404.
3. *Filtered views and search engines.* Filtered `/discover` views get `noindex,follow`; unfiltered pages stay
   indexable with a self-canonical (`/discover`, `/discover?page=2`, …). `useDocumentMeta` has no robots field today:
   add an optional `robots?: string` to `DocMeta` (`frontend/src/shared/utils/useDocumentMeta.ts`, injected like the
   other tags, removed on unmount) with its own unit test.
4. *Copy.* Use the placeholder strings given in this prompt exactly. Do not write marketing copy. Do not edit the
   privacy policy, terms or refund policy even where they mention portfolios or reviews: list each such sentence in
   the run report for Legal (UX8).

---

## 2. Do not touch (with reasons)

- **After Hours token values and the overlay/toast selectors** in `index.css`: measured for AA; UX7 moves where the
  attribute sits, not what it means.
- **Embeds and the crawler shell** (`/embed/*`, `/seo-shell/*`, `SeoRendering`): API-rendered, shown on third-party
  sites; stay neutral (UX7).
- **The generic upload/presign path** (`GetPresignedUploadUrl*`, `Application/Uploads`, `Application/Files`): it
  serves profile photos and audio too; only the frontend's portfolio use of it goes. `UploadTests.cs` line ~372
  (`"portfolio/3f2c9a/…"`) tests folder-name validation, not the portfolio feature: leave it.
- **`Artist.ProfileImageUrl`, `Artist.Bio`, social links** (`SocialAccountLink`, `ArtistSocialTab`, `VerifiedSocialBadge`):
  kept by UX5.
- **The private profile page's Profile and Social tabs** (`ArtistDetailPage.tsx`): only the Portfolio tab goes.
- **Charts, plays, SEO payloads, sitemaps** (`Application/Charts`, `Application/Plays`, `Application/Seo/SeoPayloads.cs`,
  sitemap code): `/discover` stays in `SitemapPaths.Marketing`; nothing else changes there.
- **Moderation** (`Application/Moderation`, `ModerationTargetType`): reviews were never a moderation target; nothing
  to migrate. Do not add a target.
- **Marketing, policy and FAQ page copy** (`FeaturesPage.tsx`, `FaqPage.tsx`, `MarketingCtaRow.tsx`, `NotFoundPage.tsx`,
  `PrivacyPolicyPage.tsx`, `TermsOfServicePage.tsx`, `RefundPolicyPage.tsx`): UX8. Exception: links in them that point
  at deleted features (e.g. a "saved work" link) are removed, and each removal is listed.
- Dormant modules (Billing, Payments, PromoCodes, Referrals), `IDormantStudioContext`, `StudioId`.
- Packages: **no new npm or NuGet package.**

---

## 3. Constraints (restated every time)

No new npm/NuGet packages without flagging them (none are needed). No `useEffect` for data fetching; approved
`useEffect` uses are DOM events and timers with a code comment saying why (e.g. `PublicPageHeader.tsx` outside-click);
`frontend.md` keeps no separate list. This run deletes the `DiscoverPage.tsx` keyword debounce with the feed and adds
none (filters change on select, not on typing). TypeScript strict, no `any`. Explicit C# types per `conventions.md`.
MediatR + FluentValidation, no logic in endpoints. Every endpoint `.RequireAuthorization()` with the right policy, or
`.AllowAnonymous().RequireRateLimiting("public-read")` for a public catalog read, with its row in `architecture.md`
"AllowAnonymous Exceptions" (and rows for deleted endpoints removed). Ownership enforcement per the recorded tenancy
decision. Public reads through `WherePubliclyVisible`. Never log PII; Serilog structured logs only. Tests ship with every
change; deleted features take their tests with them, and every deleted test file is listed in the run report. Tailwind
only, semantic tokens, shadcn/ui first, `page-*` breakpoints, 44px/46px targets.

---

## 4. Phases

Commit once per phase, message `feat(browse): P<n> <what>` (P3: `refactor(template): P3 …`). After each phase run the
full build and the suites it touches; fix before moving on.

### P1: After Hours on every SPA page (UX7); monogram placeholder (UX6)

**Current state.**
- `frontend/src/main.tsx` renders, inside `<Provider store={store}>`: `<StagingBanner />`, `<RouterProvider router={router} />`,
  `<Toaster />`, `<CookieConsentBanner />`, `<TrafficBeacon />`. No theme attribute.
- `data-theme="after-hours"` sits on the root div of `layouts/AdminLayout.tsx` (line 88), `ArtistLayout.tsx` (52),
  `ClientLayout.tsx` (56), `OwnerLayout.tsx` (72), and (after UX1) `features/public/components/PublicCatalogLayout.tsx`.
- Tests that count or require exactly one themed element: `layouts/__tests__/{Admin,Artist,Client,Owner}Layout.test.tsx`
  (`querySelectorAll('[data-theme="after-hours"]')`), `e2e/accessibility.spec.ts` (`toHaveCount(1)` at ~line 168; the
  UX1 themed-catalog test), and tests that require an **unscoped** SPA page: the e2e "public pages outside the four
  layouts keep the unscoped palette" (`/login`, `/features`, `/discover` after UX1) and the toast e2e test whose
  "Out of scope" half uses `/register` (~line 209).
- `PublicPageHeader.tsx` `BrandMark` (lines ~11–40 at `9e93329`): an inline 24×24 SVG pen mark
  (`<path d="M10 16 L12 22 L14 16" />` …) followed by `<Wordmark className="text-sm max-[359px]:hidden" />`. Below
  360px the SVG is the only visible brand element.
- `shared/components/Wordmark.tsx` is the only consumer of `font-wordmark` (`wordmarkFont.test.ts` enforces it).

**Target.**
1. `main.tsx`: wrap everything inside `<Provider>` in `<AppThemeScope>`, a new
   `shared/components/AppThemeScope.tsx` rendering `<div data-theme="after-hours" className="min-h-screen bg-background">`.
   It must be a real box that paints the canvas, not `display: contents`: `<body>` resolves `--color-background`
   unscoped (index.css comment above the After Hours block), so pages whose own root has no `bg-background` (sign-in,
   sign-up, marketing) would otherwise show the unscoped white or near-black behind them. Nested `min-h-screen` roots
   in the layouts are harmless. Fixed-position children (Sonner, cookie banner) are unaffected.
2. Remove `data-theme="after-hours"` from the four role layouts and from `PublicCatalogLayout`. Keep their
   `bg-background` etc.
3. `index.css`: update the After Hours comment (line ~176, as amended by UX1) to say the scope is one wrapper in
   `main.tsx` covering every SPA page (UX7), that embeds and the crawler shell are API-rendered and use the unscoped
   tokens, and that `<html>`/`<body>` still carry nothing. Comment only.
4. `Wordmark.tsx`: add `variant?: "full" | "monogram"` (default `"full"`). `"monogram"` renders the letter "S" in the
   same family and weight, `aria-hidden="true"` (the link carries the accessible name), sized by `className`. Update
   the component's doc comment; `wordmarkFont.test.ts` must still pass unchanged (still one consumer file).
5. `BrandMark`: replace the SVG with `<Wordmark variant="monogram" className="text-lg leading-none" />`, keep the full
   wordmark beside it with its `max-[359px]:hidden`. Below 360px only the monogram shows; from 360px both show. If both
   at once looks redundant, show the monogram **only** below 360px (`min-[360px]:hidden`) and record the choice.
   Keep the link's `aria-label` (UX2 set it to "SynthCrate home") and update the code comment that mentions "the pen
   mark".
6. `docs/claude/frontend.md`: a short paragraph: one theme wrapper in `main.tsx`; layouts must not set `data-theme`;
   the monogram is a placeholder pending a real logo.

**Tests.**
- Vitest: `shared/components/__tests__/AppThemeScope.test.tsx` asserts one `[data-theme="after-hours"]` element
  carrying `bg-background` and `min-h-screen`, wrapping its children.
- Vitest: the four layout tests and the UX1 `PublicCatalogLayout` test change from "has the attribute" to "does not
  set `data-theme` itself" (the scope now comes from the root). Do not delete them.
- Vitest: `Wordmark` monogram variant renders "S", `aria-hidden`, and the family classes; `PublicPageHeader.test.tsx`:
  the brand link has no `<svg>` and contains the monogram.
- Playwright, `accessibility.spec.ts`:
  - Replace "public pages outside the four layouts keep the unscoped palette" with "every SPA page renders the After
    Hours palette": `/login`, `/register`, `/creator-register`, `/features`, `/faq`, `/privacy`, `/discover`, a 404 URL,
    plus one signed-in screen; on each, `[data-theme="after-hours"]` count is 1, painted canvas is
    `AFTER_HOURS[mode].canvas`, `<html>` has no `data-theme`, and axe is clean. Both colour-scheme projects.
  - Toast test: drop the "out of scope" half (there is no unscoped SPA page left); keep the in-scope half; add a line
    to the run report that unscoped toast tokens are still covered by `toastTheme.test.ts` (unit, CSS parsing), which
    stays unchanged.
  - The `toHaveCount(1)` assertions still hold (one wrapper).
- `hardcodedTextColourContrast.test.ts`, `afterHoursTheme.test.ts`, `toastTheme.test.ts`, `overlayAfterHoursScope.test.tsx`
  stay green unchanged. If one fails, the wrapper is wrong; fix the wrapper, not the test.

**Help sync.** No Help change: no article or manual section describes colours or the logo, and the manual has no
images. No tour change: tour targets are unchanged. State this in the run report.

**Benchmark note.** Beatport and Traxsource each present one dark palette across every catalog page captured on
2026-11-28 (their sign-in pages were not captured). SynthCrate now uses one palette everywhere in the app, still
following the visitor's OS light/dark setting (deliberate divergence from their dark-only sites, UX1).

---

### P2: `/discover` as the music browse page (UX4)

**Current state.**
- `features/public/components/DiscoverPage.tsx` (193 lines at `9e93329`) renders its **own** header and nav (line
  ~69 `aria-label="Site navigation"`), a keyword search (`aria-label="Search styles or creator names"`, debounced with
  a timer), a "Content type" tab list, `h1` "Discover" (line ~156) and `PortfolioFeed` (638 lines: tattoo style filter,
  "Tattoo by {name}" alts, saved-image bookmarks, a lightbox with reviews).
- `ROUTE_META["/discover"]` (`shared/seo/siteRoutes.ts` ~line 44): title "Discover — SynthCrate", description
  "Browse creators' work, search it by style or creator, and open a creator's page."
- After UX2: `GET /api/v1/tracks?limit={n}` (newest visible tracks, `ChartTrackResponse` items, wrapper
  `PublicTrackListResponse(List<ChartTrackResponse> Tracks)`), `GET /api/v1/genres` (genres meeting the
  `Seo:MinVisibleItemsToIndex` threshold), and the home page calls `tracks?limit=12`.
- Public generator list: `GET /api/v1/ai-generators` (`CatalogEndpoints.cs`, anonymous). `AiGenerator` has `Name`,
  `Slug`, `IsActive`, `SortOrder` (`SynthCrate.Domain/Provenance/AiGenerator.cs`).
- `VocalsMode` (`SynthCrate.Domain/Provenance/ProvenanceEnums.cs`): `Instrumental`, `SyntheticVocals`, `HumanVocals`,
  `MixedVocals`; labels in `frontend/src/features/tracks/tracks.types.ts` `VOCALS_LABELS`.
- `ClientLayout.tsx` line 28: nav entry "Discover" → `/discover`, `tourId: "listener-discover-nav"`.
  `listenerTour.ts` step 1 body: "Browse creators' work here, search it, and open a creator's page. Signed in, you can
  save pieces and leave reviews."

**Target, backend.** Extend UX2's `GET /api/v1/tracks` (re-read `GetLatestPublicTracksQuery` first):
1. Query: `page` (default 1, ≥1), `pageSize` (default 12, 1–50; **replaces** `limit`), `genre` (genre slug),
   `generator` (AI generator slug), `vocals` (`VocalsMode` name). Rename the query to `GetPublicTrackListQuery`.
2. Filtering, all through `WherePubliclyVisible()`:
   - `genre`: tracks whose genre is that genre **or a direct child** of it (`Genre.ParentGenreId`). Unknown slug →
     `NotFoundException` (404).
   - `generator`: tracks whose `Provenance.GeneratorId` is that generator. Unknown slug → 404. Inactive generators
     still filter (old tracks keep their generator).
   - `vocals`: `Provenance.VocalsMode == value`. Invalid name → 400 (validator).
   - Tracks with no provenance row are excluded whenever `generator` or `vocals` is set.
3. Order: `PublishedAt` descending, then `Id` (stable paging). Response `PublicTrackListResponse(List<ChartTrackResponse>
   Tracks, int Page, int PageSize, int TotalCount)` (additive fields).
4. Update the UX2 home page call to `tracks?pageSize=12`.

**Target, frontend.**
1. Rewrite `DiscoverPage.tsx` inside `PublicCatalogLayout` (narrow width), using the shared `PublicPageHeader` the
   layout provides. Delete the page's own header/nav, keyword search, "Content type" tabs and the `PortfolioFeed`
   import.
2. `h1` "Discover"; lede (placeholder, exact): "Every track on SynthCrate, newest first. Filter by genre, by the AI that
   made it, or by its vocals."
3. Filters: three shadcn `Select`s labelled "Genre", "Made with", "Vocals", each with an "All" option; options from
   `getPublicGenreList`, a new `getAiGenerators` RTK query (active generators, by `SortOrder`), and `VOCALS_LABELS`.
   A "Clear filters" button when any filter is set. All state in the URL via `useSearchParams`
   (`?genre=&generator=&vocals=&page=`); changing a filter resets `page`.
4. List: the existing row pattern (title → `/track/{slug}`, creator → `/artist/{slug}`, "Made with {generator}").
   No artwork, BPM, key, play or price (ui-reference §16).
5. Pagination: numbered links rendered as real `<Link to="?…&page=N">` anchors (first, previous, a window of pages,
   next, last), `aria-label="Pagination"`, current page `aria-current="page"`. No infinite scroll, no "Load more".
6. States: loading (`role="status"`); error with "Try again"; empty catalog ("No tracks yet" / "New tracks appear here
   as creators publish them."); empty filter result ("No tracks match these filters" with a "Clear filters" button);
   unknown genre/generator slug (404 from the API) → "That filter doesn't exist" + "Clear filters".
7. Head: `ROUTE_META["/discover"].description` → (placeholder, exact) "Browse every track on SynthCrate: filter by
   genre, AI generator or vocals."; canonical `/discover` (page 1) or `/discover?page=N`; filtered views
   `robots: "noindex,follow"` (open decision 3).
8. `listenerTour.ts` step 1 body → (exact) "Browse every track here, newest first, and filter by genre, the AI that
   made it, or vocals." (target selector unchanged).

**Tests.**
- Integration: `GET /api/v1/tracks` anonymous; visibility exclusions as UX2's test; each filter alone and combined;
  genre includes direct children; unknown genre/generator → 404; invalid vocals → 400; `pageSize` 0/51 → 400; paging is
  stable and `TotalCount` is right across pages; tracks without provenance excluded under generator/vocals filters.
- Unit: the validator; `useDocumentMeta` robots field.
- Vitest, `DiscoverPage`: each state in item 6; filters write the URL and reset `page`; pagination links carry the
  filters; `aria-current` on the current page; no text matching `/tattoo|portfolio|studio|review/i`; renders inside
  `PublicCatalogLayout`. Replace `DiscoverPage.test.tsx`; delete `PortfolioFeed.test.tsx` with `PortfolioFeed.tsx` (P3).
- Vitest: home page test updated for `pageSize`. `listenerTour` test (if any asserts the body) updated.
- Playwright: `accessibility.spec.ts` "Discover with a feed has no violations" becomes "Discover with tracks and
  filters has no violations" (mock the three list reads); `public-page-breakpoints.spec.ts` "Discover: the feed is one
  column below 800 …" is replaced by one check that the filter bar wraps below `page-md` without horizontal scroll at
  320px.

**Help sync.**
1. `helpContent.ts` `discover-browse`: title "Browse all music on Discover"; summary "Discover lists every track on
   SynthCrate, newest first. Filter it by genre, by the AI that made it, or by its vocals."; steps: "Open Discover.
   You don't need an account.", "Use Genre, Made with and Vocals to narrow the list. Clear filters to see everything
   again.", "Open a track to see how it was made, or a creator to hear more of their music.", "Use the page numbers at
   the bottom for older tracks."; keywords `["discover", "browse", "all tracks", "new music", "filter", "genre",
   "generator", "made with", "vocals", "instrumental"]`; drop the tip about location;
   `relatedArticleIds: ["catalog-home", "listener-charts", "listener-ai-labels"]`.
2. `user-manual/index.html` `<section id="discover-browse">` (line ~436): same text.
3. Tour: listener step 1 body changed (item 8). Creator tour unaffected in P2.

**Benchmark note.** Traxsource "Just Added" (Releases/Tracks toggle, per-page, date presets, numbered pages) and
Beatport's genre Tracks tab (BPM, key, sub-genre filters, numbered pages), ui-reference §11. SynthCrate filters by
generator and vocals instead of BPM and key, which it does not have: a deliberate divergence. Numbered `?page=N` links
keep the whole catalog crawlable from one entry point (traffic first); filtered combinations are `noindex,follow` so they
don't compete with genre pages.

---

### P3: Remove portfolio images, reviews and saved images (UX5)

**Why (record in the run report).** User content with no moderation path (`ModerationTargetType`: Track, Release,
CreatorProfile, Comment, Playlist, Report), portfolio entries accept any URL
(`StoredObjectReferenceReader.cs` line ~11 comment), shown publicly until P2, and not music.

**Inventory (verified at `9e93329`; re-run `git grep -n -E "PortfolioImage|SavedPortfolio|\bReview\b|portfolio/feed|saved-images|RatingDisplay|portfolio:views"` and treat its output as the checklist).**

Backend, delete:
- Entities `Domain/Entities/PortfolioImage.cs`, `Review.cs`, `SavedPortfolioImage.cs`; `Domain/Constants/PortfolioImageCategory.cs`
  (and any `TattooStyle` constants); `Artist.Portfolio` navigation (`Artist.cs` line 73).
- `Application/Reviews/**` (`CreatePortfolioImageReviewCommand`, `RespondToReviewCommand`), `Application/Saved/**`,
  `Application/Public/Queries/{GetArtistReviewsQuery,GetPortfolioFeedQuery,GetPortfolioImageReviewsQuery,GetPublicArtistQuery}.cs`,
  `Application/Public/RatingDisplay.cs`, `Application/Artists/Commands/UpdateArtistPortfolioCommand.cs` and its
  validator.
- Endpoints: `PublicEndpoints.cs` `/artists/{slug}`, `/artists/{slug}/reviews`, `/artists/{slug}/view` (the Redis
  `portfolio:views:{artistId}` counter), `/portfolio/feed`, `/portfolio/{imageId}/reviews` GET and POST;
  `ArtistEndpoints.cs` `PUT {id}/portfolio-images`; `SavedImagesEndpoints.cs` and `ReviewEndpoints.cs` whole, with
  `app.MapSavedImagesEndpoints()` (Program.cs line ~259) and `app.MapReviewEndpoints()` (~271).
- Contracts: `ArtistPortfolioImageResponse`, `PublicArtistResponse`, review and saved-image request/response records,
  and the `PortfolioImages` member of `ArtistResponse` (built in `Application/Artists/ArtistMapping.cs` line ~14).
- Persistence: `DbSet`s in `IAppDbContext.cs` (lines 36, 52, 55) and `AppDbContext`; `PortfolioImageConfiguration`
  and the review/saved configurations; `.Include(a => a.Portfolio)` in `GetArtistQuery.cs` (~19),
  `UpdateArtistCommand.cs` (~27).
- `Application/Account/Commands/DeleteMyAccountCommand.cs`: remove the saved-images delete (line ~59) and the review
  anonymisation loop (~71–72) and update its doc comment (lines ~18–23) so it no longer lists them.
- `Infrastructure/Services/StoredObjectReferenceReader.cs`: remove block "1. PortfolioImage.ImageUrl" (~line 49) and
  the portfolio mentions in its comments; keep every other reference source (profile photos, audio, covers).
- `API/Extensions/RateLimitingExtensions.cs` line ~51 comment: drop "portfolio feed".
- **Migration:** `dotnet ef migrations add RemoveTemplatePortfolioAndReviews --project SynthCrate.Infrastructure --startup-project SynthCrate.API`.
  It must drop exactly the three tables (and their indexes/FKs) and nothing else; read the generated `Up` and `Down`
  and paste both table lists into the run report. `MigrationDiscoveryTests` must pass. Update `TableNamingTests`
  expectations.

Backend tests: delete the tests of deleted code (at `9e93329`: `PublicPortfolioIntegrationTests`,
`PublicRatingAverageIntegrationTests`, `UpdateArtistPortfolioHandlerTests`, `UpdateArtistPortfolioValidatorTests`,
`GetPortfolioFeedHandlerTests`, `GetPublicArtistHandlerTests`, `RatingDisplayTests`, `CreatePortfolioImageReviewHandlerTests`,
`GetArtistReviewsHandlerTests`, `RespondToReviewHandlerTests`, and UX3's suspended-creator test on the old endpoint).
**Edit, don't delete:** `AccountDeletionIntegrationTests`, `DeleteMyAccountHandlerTests`, `OwnershipEndpointTests`
(drop only the removed routes), `StoredObjectReferenceReader{,Integration}Tests`, `OrphanedObjectSweepJobTests`,
`FakeDbContext`, `TableNamingTests`. Add one integration test: each removed route now answers 404.

Frontend, delete: `PortfolioFeed.tsx`, `ReviewSection.tsx`, `CategoryTabs.tsx` and `categoryConstants.ts` (if
`git grep` finds no other importer), `shared/constants/tattooStyles.ts`, `savedImagesApi.ts` and its registration in
`app/store.ts`, the publicApi endpoints `getPublicArtist`, `getPortfolioFeed`, `recordArtistView`, `getArtistReviews`,
`getPortfolioImageReviews`, `createPortfolioImageReview` and their types, and their tests (`PortfolioFeed.test.tsx`,
`ReviewSection.test.tsx`).
Frontend, edit:
- `features/artists/components/ArtistDetailPage.tsx`: remove the Portfolio tab (`VALID_TABS` line ~97 becomes
  `["profile", "social"]`; `?tab=portfolio` falls back to `profile`), `useUpdateArtistPortfolioMutation`, the category
  constants (line ~67), and the portfolio types in `artists` types/API. Update `ArtistDetailPage.test.tsx`.
- `layouts/artistNavSections.tsx` / `ArtistLayout.tsx`: the "My Portfolio" entry becomes "My profile" (same href,
  same `tourId: "creator-portfolio-nav"` so tours and tests keep their hook; record that the id is now a misnomer).
  Rename `portfolioHref` to `profileHref`. Update `artistNavSections.test.tsx`, `ArtistLayout.test.tsx`,
  `OwnerLayout.test.tsx`.
- `creatorTour.ts` step 1 body → (exact) "Your public profile and your linked social accounts live here." Update
  `creatorTour.test.ts`.
- `app/store.test.ts`: drop the saved-images reducer expectation.
- e2e: `helpers.ts` `artistFixture` drops `portfolioImages`; `artist-profile-page.spec.ts` drops its portfolio
  cases; `public-page-breakpoints.spec.ts` drops "artist page: the portfolio is two columns…"; `accessibility.spec.ts`
  `openOwnProfile` no longer uses `?tab=portfolio` or the "Portfolio category" select: for the "portalled overlays"
  test use another Radix overlay on a themed screen (the user menu dropdown, or any shadcn `Select` on the Profile
  tab), keep the help-sheet half, and record which overlay you used.
- Links in marketing/policy pages that point at deleted features: remove the link only (open decision 4), list each.

**Help sync.**
1. `helpContent.ts`: delete `discover-save`, `portfolio-review`, `creator-portfolio`, `faq-where-saved`,
   `faq-edit-review`, `faq-review-twice`; remove those ids from every `relatedArticleIds`; update the help
   search/index tests' counts. `creator-profile` and `creator-page`: remove any sentence about portfolio or reviews
   (`git grep -n -i -E "portfolio|review" frontend/src/features/help`), list each change.
2. `user-manual/index.html`: delete `<section id="discover-save">` (~468), `id="portfolio-review"` (~482),
   `id="creator-portfolio"` (~610), and their table-of-contents/nav entries; fix any `#…` link to them; same grep.
3. Tours: creator step 1 body (above). Listener tour: no further change after P2.

**Data gate (write this verbatim into the run report's "Before you deploy this branch" section).**
> This branch drops the tables for portfolio images, reviews and saved images
> (`RemoveTemplatePortfolioAndReviews`) and stops protecting portfolio objects from the orphaned-object sweep, so
> `OrphanedObjectSweepJob` will delete objects under the portfolio prefix on its next run wherever it is enabled.
> Decision UX5 assumes no deployed environment holds real data in these tables or that prefix. **Before deploying
> to any environment that has ever had users, confirm this; if it is not true, export the three tables and the
> prefix first.** Local and integration databases are unaffected (recreated from migrations).

**Benchmark note.** User content needs a report path before it is shown (B2B trust-and-safety baseline, and the
moderation queue SynthCrate already built). No user reviews appeared on any Beatport or Traxsource catalog page
captured on 2026-11-28. Removing an unmoderated surface is cheaper than retrofitting moderation to tattoo-era data; future comments
start on the existing `Comment` moderation target.

---

### P4: Close

1. Full build, unit, integration, frontend, Playwright (both schemes). Counts against the baseline; every drop is
   explained by a deleted test file listed in the run report.
2. `architecture.md`: Feature Module Map rows for the removed modules updated or removed; "AllowAnonymous Exceptions"
   rows removed for deleted endpoints; the `/api/v1/tracks` row updated for its new parameters. No new Decisions Log
   row unless you made a choice this prompt did not dictate.
3. `docs/claude/database.md`: if it lists tables or entities, remove the three.
4. `docs/claude/ui-reference-2026-11-28.md` §1: one status line each for `/discover`, the palette and the brand mark
   (with the run report's name). Nothing else.
5. `docs/claude/copy-placeholders-2026-11-28.md`: tick the strings this run shipped (Discover lede and description,
   tour bodies); add any new placeholder you had to write.
6. Run report: progress, counts, flagged items (open decisions 1–4, the overlay used in the e2e test, the
   `creator-portfolio-nav` misnomer, removed links, policy sentences for Legal), the data gate section, self-check.

---

## 5. Do not build blind

Comments or ratings on tracks (design on the `Comment` moderation target first) · catalog search · BPM/key filters ·
release artwork · player · curator charts · follow · a real logo · folding the After Hours tokens into the default
`@theme` and deleting the scoped blocks (optional later cleanup) · rewriting marketing, FAQ or policy copy · exporting
or deleting data in any deployed environment.

---

## 6. Final self-check (record each)

- Clean Release build, no new warning codes; all suites green; counts explained.
- `git diff --stat main -- '*.csproj' package.json pnpm-lock.yaml` empty.
- `git grep -n -E "PortfolioImage|SavedPortfolio|\bReview\b|portfolio/feed|saved-images|RatingDisplay|portfolio:views|TATTOO_STYLE"`
  returns only migrations (old and the new drop) and the run report.
- `git grep -n 'data-theme="after-hours"' -- frontend/src ':!**/__tests__/**' ':!**/*.css'` returns exactly one hit
  (`AppThemeScope.tsx`).
- No change under `Application/Charts`, `Application/Plays`, `Application/Seo/SeoPayloads.cs`, `SeoRendering.cs`,
  `Application/Moderation`, `Application/Uploads`, dormant modules; `index.css` changed only in comments.
- Every remaining anonymous endpoint has its AllowAnonymous row; no row for a deleted endpoint.
- No PII in logs.
- Help: `discover-browse` rewritten; six articles deleted in both places; tour bodies updated; P1 "no Help change"
  stated.
- Axe clean on every SPA page tested, light and dark.
- The run report's "Before you deploy this branch" section is present, verbatim.

---

## 7. Final deliverable

**Files (expected):** `frontend/src/main.tsx`, `shared/components/AppThemeScope.tsx` (new), `shared/components/Wordmark.tsx`,
`features/public/components/{PublicPageHeader,PublicCatalogLayout,DiscoverPage}.tsx`, `layouts/{Admin,Artist,Client,Owner}Layout.tsx`,
`layouts/artistNavSections.tsx`, `features/artists/components/ArtistDetailPage.tsx`, artists types/API, `features/public/publicApi.ts`,
`app/store.ts`, `shared/utils/useDocumentMeta.ts`, `shared/seo/siteRoutes.ts`, `features/tracks/tracksApi.ts`,
`tracks.types.ts`, the home page, `features/help/{helpContent.ts,tours/listenerTour.ts,tours/creatorTour.ts}`,
`public/user-manual/index.html`, `index.css` (comments), deleted frontend files listed in P3, e2e specs and helpers;
backend files listed in P3 (deleted and edited), `SeoQueries.cs` (track list query), `CatalogEndpoints.cs`, the new
migration and snapshot, tests; docs `architecture.md`, `frontend.md`, `database.md` (if it lists tables),
`ui-reference-2026-11-28.md` (§1), `copy-placeholders-2026-11-28.md`, the new run report.

**Commits:** `feat(browse): P1 After Hours on every page and monogram placeholder`,
`feat(browse): P2 Discover as the music browse page`,
`refactor(template): P3 remove portfolio images, reviews and saved images`,
`docs(browse): P4 close and run report`.
