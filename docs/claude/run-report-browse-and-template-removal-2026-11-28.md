# Run report: site-wide palette, `/discover` as music browse, template portfolio/reviews removal — 2026-11-28

**Prompt:** `docs/claude/overnight-prompt-browse-and-template-removal-2026-11-28.md` · **Branch:**
`feat/browse-and-template-removal` (from `main` at `755206a`) · **Decisions:** UX4–UX8 · **Run by:** Claude Code,
unattended, as stage 4 of `overnight-runbook-2026-11-28.md`.

## Before you deploy this branch

> This branch drops the tables for portfolio images, reviews and saved images
> (`RemoveTemplatePortfolioAndReviews`) and stops protecting portfolio objects from the orphaned-object sweep, so
> `OrphanedObjectSweepJob` will delete objects under the portfolio prefix on its next run wherever it is enabled.
> Decision UX5 assumes no deployed environment holds real data in these tables or that prefix. **Before deploying
> to any environment that has ever had users, confirm this; if it is not true, export the three tables and the
> prefix first.** Local and integration databases are unaffected (recreated from migrations).

## Progress

- [x] P1 After Hours on every SPA page (UX7); monogram placeholder (UX6)
- [x] P2 `/discover` as the music browse page (UX4)
- [x] P3 Remove portfolio images, reviews and saved images (UX5)
- [x] P4 Close

## §0.1 Git and gate

`git status --short` was empty (no checkpoint needed). Gate: `PublicCatalogLayout.tsx` and `PublicCreatorPage.tsx` are
on `main` (stage 2 merged locally by the runbook). `main` also contains the AI detection run (stage 3).

## §0.2 Baseline

`main` at `755206a` has exactly the tree of `feat/ai-detection` at `d51cc65` (`git diff --stat` empty), on which the
runbook's stage 3 gate had just run every suite:

| Suite | Result |
|---|---|
| Release build | 0 errors, 0 warnings |
| Unit | 1,876 passed |
| Integration (Docker MySQL) | 345 passed |
| Frontend `tsc -b` | clean |
| Frontend lint | 0 errors, 7 warnings |
| Vitest | 1,465 passed in 139 files |
| Playwright (both colour-scheme projects) | 172 passed |

These differ from the UX1–UX3 run report's final counts (unit 1,805, integration 323, vitest 1,441, e2e 162) by the
AI detection run that landed in between. Local note: port 5173 is another app on this machine; e2e runs use
SynthCrate's Vite on 5199 with `PLAYWRIGHT_BASE_URL=http://localhost:5199`.

## P1: After Hours on every SPA page (UX7); monogram placeholder (UX6) — done

- New `shared/components/AppThemeScope.tsx`: `<div data-theme="after-hours" className="min-h-screen bg-background">`, a
  real box that paints the canvas. `main.tsx` wraps everything inside `<Provider>` in it (banner, router, toaster,
  cookie banner, traffic beacon).
- `data-theme="after-hours"` removed from `AdminLayout`, `ArtistLayout`, `ClientLayout`, `OwnerLayout` and
  `PublicCatalogLayout` (their `bg-background` kept).
- `index.css`: the After Hours comment now describes one wrapper in `main.tsx` covering every SPA page, embeds and the
  crawler shell on the unscoped tokens, `<html>`/`<body>` carrying nothing. Comments only.
- `Wordmark.tsx`: `variant?: "full" | "monogram"`; the monogram is "S" in the same family and weight, `aria-hidden`.
  `wordmarkFont.test.ts` (in `typography.test.tsx`) unchanged and green (still one consumer file).
- `BrandMark`: the pen SVG is gone; `<Wordmark variant="monogram" className="text-lg leading-none min-[400px]:hidden" />`
  plus the full wordmark. **Choice recorded:** the monogram shows **only** where the full wordmark is hidden, so the
  brand never shows twice. The breakpoint is **400 px, not the prompt's 360**: the AI detection run (stage 3, P7) had
  moved the full wordmark's cut to 400 px because the signed-out header overflowed a 360 px screen by 16 px; this run
  follows the live code (prompt: "follow what is actually there"). The link keeps `aria-label="SynthCrate home"`.
- `docs/claude/frontend.md`: new "Theme scope and brand mark" section (one wrapper; layouts must not set `data-theme`;
  the monogram is a placeholder pending a real logo); the "Public catalog layout" paragraph no longer says the layout
  sets the theme.
- Tests: vitest `AppThemeScope.test.tsx` (one scope with `bg-background` and `min-h-screen` wrapping its children; the
  monogram renders "S", `aria-hidden`, the family classes; the full name by default); the four layout tests and the
  `PublicCatalogLayout` test now assert the component sets **no** `data-theme` itself (not deleted); the stage 2/3
  page assertions likewise; `PublicPageHeader.test.tsx`: the brand link has no `<svg>` and contains the monogram.
  Playwright `accessibility.spec.ts`: "public pages outside the four layouts keep the unscoped palette" replaced by
  "every SPA page renders the After Hours palette and passes axe" (`/login`, `/register`, `/creator-register`,
  `/features`, `/faq`, `/privacy`, `/discover`, a 404 URL, and a signed-in creator profile; one scope, the After Hours
  canvas, no `data-theme` on `<html>`, axe clean; both projects). The toast test lost its "out of scope" half (there is
  no unscoped SPA page left) and now expects the toaster **inside** the scope (it mounts inside `AppThemeScope`); the
  unscoped toast tokens stay covered by `toastTheme.test.ts`, unchanged. `hardcodedTextColourContrast`,
  `afterHoursTheme`, `toastTheme` and `overlayAfterHoursScope` stayed green unchanged.

**Help:** no Help change. No article or manual section describes colours or the logo, the manual has no images, and no
tour target changed.

## P2: `/discover` as the music browse page (UX4) — done

- Backend: UX2's `GetLatestPublicTracksQuery` is now `GetPublicTrackListQuery(Page, PageSize, Genre, Generator, Vocals)`
  in `SeoQueries.cs`, all through `WherePubliclyVisible()`: genre = the genre or a direct child (`ParentGenreId`),
  generator = `Provenance.GeneratorId` (inactive generators still filter), vocals = `Provenance.VocalsMode`; a track
  without provenance is left out whenever generator or vocals is set; unknown genre or generator slug → 404; order
  `PublishedAt` desc then `Id` desc. `PublicTrackListResponse` gains `Page`, `PageSize`, `TotalCount`. The endpoint takes
  `page` (default 1), `pageSize` (default 12, 1–50, replacing `limit`), `genre`, `generator`, `vocals`. The home page
  now calls `tracks?page=1&pageSize=12`.
- **Deviation:** invalid `vocals`, `pageSize` 0/51 and `page` 0 answer **422**, not 400: the app answers every
  validation failure with 422 (`ExceptionMiddleware`), as the UX2 run also recorded.
- Frontend: `DiscoverPage.tsx` rewritten inside `PublicCatalogLayout` (narrow), with the shared header. The page's own
  header and nav, the keyword search and its debounce `useEffect`, the "Content type" tabs and the `PortfolioFeed`
  import are gone. `h1` "Discover" and the exact placeholder lede; three shadcn `Select`s ("Genre", "Made with",
  "Vocals", each with "All") fed by `getPublicGenreList`, `getAiGenerators` and `VOCALS_LABELS`; "Clear filters" when
  any filter is set; all state in the URL, a filter change resets `page`; the row pattern (title, creator, "Made with
  {generator}"); numbered pagination as real links (`aria-label="Pagination"`, First / Previous / a window of ±2 /
  Next / Last, `aria-current="page"`); loading, error with Try again, empty catalog, empty filter result, and "That
  filter doesn't exist" for a 404.
- **Choices recorded:** 20 tracks per page on `/discover` (the prompt names no page size; the API default stays 12 for
  the home page). `getAiGenerators` already existed in `tracksApi.ts` (`GET /api/v1/ai-generators`, active generators by
  `SortOrder`) and is reused rather than duplicated. The Radix `Select` cannot hold an empty value, so "All" uses an
  internal sentinel that maps to "no filter".
- Head: `ROUTE_META["/discover"].description` is the exact placeholder; canonical `/discover` or `/discover?page=N`;
  filtered views `robots: "noindex,follow"`. `useDocumentMeta` gained `robots?: string` (injected like the other tags,
  removed on unmount) with its own unit test.
- `listenerTour.ts` step 1 body is the exact new text (selector unchanged).
- Tests: integration `PublicTrackBrowseEndpointTests` (5: each filter alone and combined; a genre includes its direct
  child; tracks without provenance excluded under generator and vocals; stable paging with a correct total on every
  page; unknown genre/generator 404; bad vocals, page size and page 422; an inactive generator still filters) and the
  UX2 test moved from `limit` to `pageSize`. Unit: the validator (page size, page, vocals names) and the robots field.
  Vitest: `DiscoverPage.test.tsx` **replaced** (11: every state, URL filters reach the API, a chosen filter writes the
  URL and resets the page, pagination links carry the filters with `aria-current`, noindex and canonical, no
  tattoo/portfolio/studio/review copy, inside the layout); `HomePage.test.tsx` updated for `pageSize`;
  `HelpMenu.test.tsx` follows the new article title. Playwright: "Discover with a feed" became "Discover with tracks and
  filters has no violations" (the three reads mocked); the breakpoints spec's feed-column test became "the filter bar
  wraps below 800 and nothing scrolls sideways at 320", and its overflow pass mocks the new reads. The "every SPA page"
  test mocks them too.

**Help sync:** `discover-browse` rewritten in `helpContent.ts` and the manual (title "Browse all music on Discover",
summary, steps, keywords, related exactly as given; the location tip dropped; the manual's table of contents and the
Related links that named the old title follow it). Tour: listener step 1 body.

## P3: Remove portfolio images, reviews and saved images (UX5) — done

**Why.** User content with no moderation path (`ModerationTargetType` has Track, Release, CreatorProfile, Comment,
Playlist, Report: no portfolio image or review), portfolio entries accepted any URL (the reference reader's own
comment said so), shown publicly until UX3, and not music.

**Backend deleted:** entities `PortfolioImage`, `Review`, `SavedPortfolioImage`, `PortfolioImageCategory` (no
`TattooStyle` constants existed on the backend any more); `Artist.Portfolio`; `Application/Reviews/**`,
`Application/Saved/**`, the four public queries (`GetArtistReviewsQuery`, `GetPortfolioFeedQuery`,
`GetPortfolioImageReviewsQuery`, `GetPublicArtistQuery`), `RatingDisplay`, `UpdateArtistPortfolioCommand` and its
validator; endpoints `/api/v1/public/artists/{slug}`, `/artists/{slug}/reviews`, `/artists/{slug}/view` (with the Redis
`portfolio:views:{artistId}` counter), `/portfolio/feed`, `/portfolio/{imageId}/reviews` (GET and POST),
`PUT /api/v1/artists/{id}/portfolio-images`, and `SavedImagesEndpoints.cs`, `ReviewEndpoints.cs` whole (their
`Program.cs` mappings removed); contracts `ArtistPortfolioImageResponse`, `PortfolioImageResponse`,
`PublicArtistResponse`, `ReviewResponse`, `ReviewListResponse`, `CreateReviewRequest`, `RespondToReviewRequest`,
`UpdateArtistPortfolioRequest` and `ArtistResponse.PortfolioImages`; the three `DbSet`s, the portfolio soft-delete
filter, the saved-image and review model blocks and `PortfolioImageConfiguration`; the `.Include(a => a.Portfolio)` in
`GetArtistQuery`, `GetMyArtistQuery` (not in the prompt's list; found by the build) and `UpdateArtistCommand`.
**Edited:** `DeleteMyAccountCommand` (saved-image delete and review anonymisation gone; doc comment no longer lists
them), `StoredObjectReferenceReader` (source 1 removed, comments updated; every other source kept),
`RateLimitingExtensions` comment. The stage 2 helper `PublicSocialLinks` stays (the creator page uses it).

**Migration `RemoveTemplatePortfolioAndReviews`:** `Up` drops exactly `reviews`, `saved_portfolio_images`,
`portfolio_images` (their indexes and FKs go with them); `Down` recreates exactly those three tables with
`ix_portfolio_images_artist_id`, `IX_reviews_ArtistId`, `IX_reviews_AuthorUserId_ArtistId`,
`IX_reviews_AuthorUserId_PortfolioImageId`, `IX_reviews_PortfolioImageId`, `IX_saved_portfolio_images_PortfolioImageId`,
`IX_saved_portfolio_images_UserId_PortfolioImageId` and the three FKs. Nothing else. `MigrationDiscoveryTests` pass.

**Backend tests deleted with their code:** `PublicPortfolioIntegrationTests`, `PublicRatingAverageIntegrationTests`,
`UpdateArtistPortfolioHandlerTests`, `UpdateArtistPortfolioValidatorTests`, `GetPortfolioFeedHandlerTests`,
`GetPublicArtistHandlerTests`, `RatingDisplayTests`, `CreatePortfolioImageReviewHandlerTests`,
`GetArtistReviewsHandlerTests`, `RespondToReviewHandlerTests`, and UX3's old-endpoint test inside
`PublicCreatorEndpointTests` (the method only). **Edited, not deleted:** `AccountDeletionIntegrationTests`,
`DeleteMyAccountHandlerTests`, `OwnershipEndpointTests` (portfolio, review-response and saved-image cases and helpers
removed; the rest kept), `StoredObjectReferenceReaderTests`, `StoredObjectReferenceReaderIntegrationTests` and
`OrphanedObjectSweepJobTests` (they used portfolio rows as the generic "referencing row"; they now use a creator's
profile photo, source 9, so every sweep rule keeps its test), `FakeDbContext`, `TableNamingTests` (example input
changed), `TableNamingIntegrationTests` (expects the three tables gone), and `clock-reads-baseline.txt` (three lines
for deleted files removed, as `ClockReadRatchetTests` asks). **Added:** `RemovedTemplateRoutesTests`: with the public
and artist groups still mapped, every removed route answers 404 while `/api/v1/public/plans` still answers.

**Frontend deleted:** `PortfolioFeed.tsx`, `ReviewSection.tsx`, `CategoryTabs.tsx`, `categoryConstants.ts` (no other
importer), `shared/constants/tattooStyles.ts`, `savedImagesApi.ts` and `features/reviews/reviewsApi.ts` (both
unregistered from `app/store.ts`), the `publicApi` endpoints `getPublicArtist`, `getPortfolioFeed`,
`recordArtistView`, `getArtistReviews`, `getPortfolioImageReviews`, `createPortfolioImageReview` and their types, and
the tests `PortfolioFeed.test.tsx`, `ReviewSection.test.tsx`.
**Frontend edited:** `ArtistDetailPage.tsx` (Portfolio tab, its handlers, style/category constants and the upload hook
gone; `VALID_TABS = ["profile", "social"]`, `?tab=portfolio` falls back to Profile); `artistsApi.ts` (portfolio type,
field and mutation gone); `artistNavSections.tsx` / `ArtistLayout.tsx` ("My Portfolio" → "My profile",
`portfolioHref` → `profileHref`, icon `UserRound`); `creatorTour.ts` step 1 body (exact text); tests
`ArtistDetailPage.test.tsx`, `artistNavSections.test.tsx`, `ArtistLayout.test.tsx`, `OwnerLayout.test.tsx`,
`store.test.ts`, `creatorTour.test.ts`, `useOnboardingTour.test.tsx`, `HelpMenu.test.tsx` (its search example used the
deleted saved-work article; it now searches "detector").
- **Recorded:** the nav item keeps `tourId: "creator-portfolio-nav"` so tours and tests keep their hook; the id is now
  a misnomer.
- e2e: `helpers.ts` `artistFixture` drops `portfolioImages`; `artist-profile-page.spec.ts` iterates Profile and
  Social; `accessibility.spec.ts` `openOwnProfile` no longer uses `?tab=portfolio` or the "Portfolio category" select.
  **Overlay used instead:** the header's "More: help and more" dropdown (a Radix `DropdownMenu`, which renders when
  the header folds at 375 px), checked for the After Hours surface and axe; the help-sheet half is kept (at 1280 px).
  The breakpoints spec's portfolio test had already gone with UX3.
- **Links removed from marketing/policy pages:** none. No link in `FeaturesPage`, `FaqPage`, `MarketingCtaRow`,
  `NotFoundPage` or the policy pages pointed at a deleted feature (the Features page *mentions* portfolios and
  reviews in copy: UX8, left as is; stage 5 unpublishes it).
- **Policy sentences for Legal (not edited, UX8):** `PrivacyPolicyPage.tsx`: "Account and contact details (name,
  email, phone), booking and appointment records, uploaded designs and portfolio images, and signed consent records."
  and "…we receive the account's username and recent photo posts through Instagram's official API… We use them only
  to show those photos on the artist's public portfolio and to display a Verified badge…".
- **Self-check grep note:** `git grep -E "PortfolioImage|SavedPortfolio|\bReview\b|…"` still matches outside
  migrations: the English word "Review" in unrelated strings (`Review the audit log`, `Review Help search insights`,
  the dormant billing message "Review what the cancellation will do", Meta "App Review", fixture text in
  `hardcodedTextColourContrast.test.ts` and `overlayAfterHoursScope.test.tsx`, which the prompt says stay unchanged),
  the removed-route URLs in `RemovedTemplateRoutesTests` (which must name them), the prompts and earlier run reports
  (history), and the docs P4 updates. No code references the removed entities, endpoints or keys.

**Help sync (all changes):**
- `helpContent.ts`: deleted articles `discover-save`, `portfolio-review`, `creator-portfolio` and FAQs
  `faq-where-saved`, `faq-edit-review`, `faq-review-twice`; their ids removed from every `relatedArticleIds`
  (FAQ count 21 → 18, still ≥ the help test's 18). Sentence changes: `sign-up-listener` summary ("lets you save work
  you like and leave reviews" → "makes your plays count toward the charts"); `sign-up-creator` keywords ("portfolio" →
  "tracks"), summary ("a portfolio you can add work to" → "lets you upload and publish tracks"), step ("open My
  Portfolio … add work" → "open My profile … and My Tracks to add music"), related (`creator-portfolio` →
  `creator-ai-provenance`); `account-delete` tips ("your saved images" and "reviews and" removed); `creator-profile`
  keywords ("my portfolio" → "my profile"), step ("Open My Portfolio (owners: My profile)" → "Open My profile"),
  related (`creator-portfolio` → `creator-page`); `creator-social-verification` step ("My Portfolio" → "My profile");
  FAQ answers `faq-what-is-synthcrate`, `faq-need-account`, `faq-listener-or-creator` (saving, reviews and the
  portfolio replaced by browsing, charts and publishing tracks) and the public-address FAQ ("My Portfolio" → "My
  profile"). These replacement sentences are factual placeholders (UX8); they are added to the copy list in P4.
- `user-manual/index.html`: sections `#discover-save`, `#portfolio-review`, `#creator-portfolio` and their
  table-of-contents entries deleted, Related links to them removed; the same sentence changes; the intro ("browsing
  creators' work, publishing a portfolio" → "browsing and charting music, publishing tracks") and the role list
  (listener and creator lines) updated.
- Tours: creator step 1 body (above). Listener tour unchanged after P2.

## P4: Close — done

### Counts against the baseline (§0.2)

| Suite | Baseline (`755206a`) | Now | Why it moved |
|---|---|---|---|
| Release build | 0 errors, 0 warnings | 0 errors, 0 warnings | |
| `dotnet format --verify-no-changes` | clean | clean | |
| Unit | 1,876 | 1,805 | −71: the eight deleted unit test files (`UpdateArtistPortfolioHandlerTests`, `UpdateArtistPortfolioValidatorTests`, `GetPortfolioFeedHandlerTests`, `GetPublicArtistHandlerTests`, `RatingDisplayTests`, `CreatePortfolioImageReviewHandlerTests`, `GetArtistReviewsHandlerTests`, `RespondToReviewHandlerTests`) and one portfolio-only case in `StoredObjectReferenceReaderTests`: 60 facts and 16 theory cases removed; P2's validator theory added 5 cases |
| Integration (Docker MySQL) | 345 | 333 | −12: `PublicPortfolioIntegrationTests` and `PublicRatingAverageIntegrationTests` deleted (facts and the rating-midpoint theory), four portfolio/review/saved cases in `OwnershipEndpointTests` and UX3's old-endpoint case in `PublicCreatorEndpointTests` removed with their endpoints (11 facts and one theory in all); `PublicTrackBrowseEndpointTests` (5) and `RemovedTemplateRoutesTests` (1) added |
| Frontend `tsc -b` | clean | clean | |
| Frontend lint | 0 errors, 7 warnings | 0 errors, 7 warnings | the same seven, none new |
| Vitest | 1,465 in 139 files | 1,408 in 138 files | −57 tests: `PortfolioFeed.test.tsx` (30) and `ReviewSection.test.tsx` (23) deleted, the old Discover feed tests replaced by 11 browse tests, portfolio-tab cases dropped from `ArtistDetailPage.test.tsx`; P1 and P2 added `AppThemeScope.test.tsx`, robots and layout tests (87 removed, 30 added). Files: −2 deleted, +1 new |
| Playwright (both colour-scheme projects) | 172 | 172 passed (15.2 min) | unchanged: five tests were rewritten one for one (Discover axe scan, overlay test, toast test, "every SPA page" palette test replacing the unscoped-pages test, Discover filter-bar breakpoint test replacing the feed-column test); none added or removed |

### Docs

- `architecture.md`: Module Map "Creator profile and portfolio" → "Creator profile" (portfolio removed, UX5 noted);
  "Public catalog" row updated (what `PublicEndpoints` still serves, `DiscoverPage`, `AppThemeScope`); "Reviews" and
  "Saved images" rows removed. AllowAnonymous: the row for `/public/artists/{slug}`, `/reviews`, `/portfolio/*` now
  covers only `/public/plans`; the `/artists/{slug}/view` half of the view-counter/beacon row removed; the
  `/api/v1/tracks` row lists `page`, `pageSize`, `genre`, `generator`, `vocals`. IgnoreQueryFilters section: seven
  filters, 34 calls (11 effective, 23 no-ops), the eight rows for deleted files removed, the reference reader row ×3 →
  ×2. No new Decisions Log row: every choice was dictated except the e2e overlay and the 400px breakpoint, both
  recorded in this report.
- `CLAUDE.md` rule 1: "eight soft-delete filters" → "seven" (live source beats docs).
- `database.md`: the three entities removed from the entity table; the filter paragraph says seven; the example
  migration name in "Migrations" no longer names `PortfolioImage`.
- `conventions.md`: the test-naming example no longer names a deleted test. `docs/infra/backup-dr-runbook.md`: the
  restore integrity check counts `tracks` instead of the dropped `PortfolioImages` table.
- `ui-reference-2026-11-28.md` §1: one status line each for `/discover`, the palette and the brand mark.
- `copy-placeholders-2026-11-28.md`: rows 9–13 (Discover lede and description, empty states, both tour bodies) were
  already listed by the consultation and ship with this run's merge (the file's rule: a row is shipped once its run is
  merged, so there is no separate tick mark). Added rows 22 ("My profile" menu label) and 23 (the Help and FAQ
  sentences P3 had to rewrite).

### Flagged items

1. **Data gate (open decision 1).** The migration drops three tables. The "Before you deploy this branch" section at
   the top of this report is the gate; nothing else was done about deployed environments.
2. **Genre filter (open decision 2).** Implemented as written: the select offers `GET /api/v1/genres`; a thin genre
   passed in the URL still filters; an unknown slug answers 404 ("That filter doesn't exist").
3. **Robots (open decision 3).** Filtered views send `noindex,follow`; unfiltered pages stay indexable and
   self-canonical. `DocMeta.robots` added with its own test.
4. **Links (open decision 4).** No marketing or policy link pointed at a deleted feature; none removed.
5. **E2E overlay.** The After Hours overlay test now opens the header's "More: help and more" dropdown (Radix
   `DropdownMenu`) at 375px instead of the deleted Portfolio category select; the help-sheet half is unchanged.
6. **`creator-portfolio-nav` misnomer.** The creator nav item is "My profile" but keeps the tour id
   `creator-portfolio-nav` so tours and their tests keep their hook. Rename it in a later change if wanted.
7. **Policy sentences for Legal.** Two sentences in `PrivacyPolicyPage.tsx` still mention portfolio images and the
   artist's public portfolio (quoted in P3). Not edited (UX8).
8. **Copy.** The Features page still describes portfolios and reviews (marketing copy, UX8; the tattoo-remnant run
   handles that page).
9. **Monogram breakpoint.** The header shows the "S" monogram below 400px and the full wordmark from 400px (P1).

### Final self-check

- [x] Clean Release build, no new warning codes; all suites green; counts explained (table above).
- [x] `git diff --stat main -- '*.csproj' package.json frontend/package.json pnpm-lock.yaml frontend/pnpm-lock.yaml` empty.
- [x] Inventory grep: outside migrations and this report it matches only the English word "Review" in unrelated
  strings, the removed-route URLs in `RemovedTemplateRoutesTests`, prompts, earlier run reports, and docs lines that
  say the code was removed (details in P3). No code references a removed entity, endpoint or key.
- [x] `git grep -n 'data-theme="after-hours"' -- frontend/src ':!**/__tests__/**' ':!**/*.css'` → exactly
  `frontend/src/shared/components/AppThemeScope.tsx`.
- [x] No change under `Application/Charts`, `Application/Plays`, `Application/Seo/SeoPayloads.cs`, `SeoRendering.cs`,
  `Application/Moderation`, `Application/Uploads` or the dormant modules; `index.css` changed only in comments.
- [x] Every remaining anonymous endpoint has its AllowAnonymous row; no row names a deleted endpoint except as
  "deleted" history inside a surviving row.
- [x] No PII in logs (no log lines added; the deleted code's logging went with it).
- [x] Help: `discover-browse` rewritten (P2); the six articles deleted in both places (P3); both tour bodies updated;
  P1 stated "no Help change".
- [x] Axe clean on every SPA page tested, light and dark (the P1 every-page test and the e2e run above).
- [x] "Before you deploy this branch" present at the top, verbatim.

### Local verify commands

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # Docker running
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test
pnpm exec vite --port 5199 --strictPort &   # 5173 is taken on this machine
PLAYWRIGHT_BASE_URL=http://localhost:5199 pnpm exec playwright test
```
