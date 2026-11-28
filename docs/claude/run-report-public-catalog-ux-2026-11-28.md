# Run report: public catalog UX (theme, catalog home, creator page) — 2026-11-28

**Prompt:** `docs/claude/overnight-prompt-public-catalog-ux-2026-11-28.md` · **Branch:** `feat/public-catalog-ux` (from
`main` at `16f4c7c`, the checkpoint that committed `AGENTS.md`) · **Decisions:** UX1, UX2, UX3 · **Run by:** Claude
Code, unattended, as stage 2 of `overnight-runbook-2026-11-28.md`.

## Progress

- [x] P1 Shared public catalog layout with the After Hours palette (UX1) — `110b261`
- [x] P2 `/` as the catalog front page (UX2) — `2466185`
- [x] P3 `/artist/:slug` as a music creator page (UX3) — `2cb69f0`
- [x] P4 Close — `docs(public-ux): P4 close and run report`

## Baseline (before any change, `16f4c7c`)

| Suite | Result |
|---|---|
| `dotnet build SynthCrate.slnx -c Release` | 0 errors, 0 warnings |
| Unit | 1,795 passed |
| Integration (Docker) | 314 passed |
| Frontend `tsc -b` | clean |
| Frontend lint | 0 errors, 7 warnings |
| Frontend vitest | 1,448 passed in 135 files |
| Playwright (both colour-scheme projects) | 148 passed |

Differences from the counts the prompt quotes (frontend 1,446, e2e 160): this checkout has 1,448 vitest tests and 148
Playwright runs (74 per project). Recorded and used as the baseline, per §0.2.

**How e2e ran locally.** Port 5173 on this machine belongs to another app, and `playwright.config.ts` reuses whatever
answers there. Every e2e run in this report used SynthCrate's own Vite on 5199 with `PLAYWRIGHT_BASE_URL=http://localhost:5199`
(as `.claude/skills/run-synthcrate-app/SKILL.md` documents). The baseline ran from a throwaway worktree at `16f4c7c`.
Tools were invoked as `node node_modules/...` rather than `corepack pnpm exec`, because pnpm re-verifies (and
reinstalls) `node_modules` before `exec`, which once interrupted a running e2e suite.

---

## P1: Shared public catalog layout (UX1) — done (`110b261`)

- New `features/public/components/PublicCatalogLayout.tsx` (`width: "narrow" | "wide"`), exported from
  `features/public/index.ts`. `data-theme="after-hours"` on its root, then `PublicPageHeader`, `main#main-content`,
  `SiteFooter`.
- `PublicCatalogPages.tsx` (`Shell` removed), `PublicTrackPage.tsx` and `ChartPage.tsx` use it. ChartPage keeps its
  `space-y-6` through a wrapper `div`.
- `index.css`: the comment above the After Hours block only (no token or selector change).
- `docs/claude/frontend.md`: new "Public catalog layout (UX1, 2026-11-28)" section.
- **Found by the new axe scan, fixed:** the chart's "New" badge was `text-primary`, 3.47:1 on the After Hours dark
  canvas (`#863BFF` on `#19161D`). It now uses `text-link` (the scope's text-in-brand-colour token, 9.82:1 dark). One
  class in `ChartPage.tsx`; no token changed.
- Tests: `PublicCatalogLayout.test.tsx` (2); one in-layout assertion each in `SeoPages.test.tsx` (release, genre),
  `TrackPages.test.tsx`, `PlayPages.test.tsx`. Playwright: "public pages outside the four layouts" now iterates
  `/login`, `/features`, `/discover`; new "public catalog … renders the After Hours palette and passes axe" per page,
  and the track page's Report dialog test. `hardcodedTextColourContrast.test.ts` green with no new `ALLOWED` entry.
- **Deviation:** the prompt asks the Report dialog to paint `AFTER_HOURS[mode].surface`. `DialogContent` paints
  `bg-background`, the After Hours **canvas** (the existing help-sheet test asserts the same for its dialog). The test
  asserts the canvas, which still proves the portal scoping reaches public pages.
- **Help:** no Help change. No Help article or manual section describes colours, the manual has no images
  (`grep -c "<img" frontend/public/user-manual/index.html` = 0), and no tour runs on public pages.

## P2: `/` as the catalog front page (UX2) — done (`2466185`)

- Backend: `GetLatestPublicTracksQuery` (+ validator, `Limit` 1–50, endpoint default 12) and `GetPublicGenreListQuery`
  (+ validator, threshold `Seo:MinVisibleItemsToIndex`, the genre sitemap predicate, ordered by name) in `SeoQueries.cs`;
  `PublicTrackListResponse`, `PublicGenreListResponse`, `PublicGenreListItemResponse` in `SeoResponses.cs`;
  `GET /api/v1/tracks` in `CatalogEndpoints.cs`, `GET /api/v1/genres` in `SeoEndpoints.cs`, both
  `.AllowAnonymous().RequireRateLimiting("public-read")`, not cached. Newest-first ties break on `Id` so the order is
  stable.
- Frontend: `getLatestPublicTracks`, `getPublicGenreList` (`tracksApi.ts`, types in `tracks.types.ts`); `getChart`
  gained an optional `limit` (default 100, so `ChartPage` is unchanged) for the home page's `limit=10`. `HomePage.tsx`
  rewritten inside `PublicCatalogLayout width="wide"`: the exact lede, five sections each with loading, error + retry
  and empty states, three chart columns at `page-lg`, the all-empty `ResourceEmptyState` ("Upload your music" →
  `/creator-register`), Genres hidden when empty, no "Explore" nav, no `/features` `/pricing` `/faq` links. Head via
  `useDocumentMeta` (what `PublicContentLayout` used), canonical `/`.
- `legalEntity.ts` and `index.html` (title, description, og:title, og:description, twitter:title, twitter:description):
  the new tagline and description, exactly as given.
- `PublicPageHeader.tsx`: brand mark → `/`, `aria-label="SynthCrate home"`; Sign up → `/register`; "For creators" →
  `/creator-register` (`border-2 border-primary text-link hover:bg-accent`); header comments updated.
- `router.tsx`: comment only.
- Tests: integration `PublicCatalogHomeEndpointTests` (4: visibility exclusions — draft track, track on a draft
  release, suspended creator, soft-deleted, taken down; newest first; default 12; limit 0 and 51 rejected; genre
  threshold, order, all-hidden genre absent; both routes anonymous with the `public-read` policy). Unit: both
  validators. Vitest: `HomePage.test.tsx` (7), `PublicPageHeader.test.tsx`, `router.test.tsx` (guest at `/`, listener
  → `/discover`). Playwright: `/` with data and all-empty added to the themed-pages test.
- **Deviation:** the prompt expects `limit=0` / `limit=51` → 400. The app answers every validation failure with **422**
  (`ExceptionMiddleware`; the chart endpoint's existing test asserts 422 too). The tests assert 422.
- **Deviation:** the suite has no 429 test for any public read; it asserts the policy name on the endpoint metadata
  (`PlayEndpointTests.PlayRoutes_CarryThePlaysRateLimitPolicy`). The new tests follow that pattern, as the prompt allows.
- **Tests updated to new strings (not deleted):** `PublicPageHeader.test.tsx` (brand mark → `/` "SynthCrate home";
  Sign up → `/register`; "Register studio" → "For creators" `/creator-register`; signed-in "no For creators link"; new
  "no studio text"); `ArtistPortfolioPage.test.tsx` (the same two header strings; the file was deleted in P3 with its
  page). `PublicContentPages.test.tsx`: Home left its `it.each`, and its "Explore nav" and "no duplicate footer links"
  tests moved into `HomePage.test.tsx` (Home now reads the catalog API, which that file's store does not mock); the
  Explore test is inverted (no Explore nav, no marketing links, per UX9). `NotFoundPage`'s "Discover studios" link and
  its router test are unchanged (open decision 4).
- **Help:** new article `catalog-home` in `helpContent.ts` and `<section id="catalog-home">` in the manual, before
  `#discover-browse`, with its nav entry. Tour: none. No Help test counts articles (the manual-sync test compares ids).
  The P3 `creator-page` rewrite landed in this commit too (same two files).

## P3: `/artist/:slug` as a music creator page (UX3) — done (`2cb69f0`)

- Backend: `GetPublicCreatorQuery` (+ validator, slug 1–120) in `SeoQueries.cs`, modelled on the release handler
  (`WherePubliclyVisible()`; on a miss `seo.BuildAsync(SeoPageType.Creator, …)` throws the 301/404, then
  `NotFoundException`). `PublicCreatorResponse` / `PublicCreatorReleaseResponse` in `SeoResponses.cs`. Tracks: visible,
  newest first, at most 50, `ChartTracks.Map`, distinct by id. Releases: visible with at least one visible track,
  newest first, with that count. `GET /api/v1/creators/{slug}` in `SeoEndpoints.cs`, anonymous + `public-read`.
- Social links: the mapping moved to `Application/Social/PublicSocialLinks.ForArtistAsync`, used by both the old
  public artist handler and the new query (no copy).
- **Defect fixed:** `GetPublicArtistHandler` adds `&& a.SuspendedAt == null` (the `IgnoreQueryFilters()` and its
  approval comment stay). A suspended creator is now 404 there too.
- Frontend: `PublicCreatorPage.tsx` inside `PublicCatalogLayout` with `SeoHead type="creator"`: photo
  (`ImageWithFallback`, alt = name; an icon placeholder when there is no photo), `h1`, bio (`ShowMoreText`), social
  links with `VerifiedSocialBadge`, Tracks (empty state "No tracks yet"), Releases (hidden when empty), loading, 404
  ("Creator not found", link to `/charts/top-100`), other error with "Try again". No view counting, reviews, portfolio
  or nudges. `router.tsx`: `/artist/:slug` → `PublicCreatorPage`. `getPublicCreator` in `tracksApi.ts`.
- Deleted `ArtistPortfolioPage.tsx` and `ArtistPortfolioPage.test.tsx` (26 tests): after the route change `git grep`
  found no importer, only a comment in `CategoryTabs.tsx` (updated). This also deletes the page's artist-view
  `useEffect`, as §3 says. `ReviewSection`, `CategoryTabs`, `publicApi.ts` and `savedImagesApi.ts` kept.
- **Dead-for-now RTK Query endpoints (left in place):** `getPublicArtist` (`useGetPublicArtistQuery`) and
  `recordArtistView` (`useRecordArtistViewMutation`) have no consumer. `getArtistReviews` is still used by
  `ReviewSection`.
- Tests: integration `PublicCreatorEndpointTests` (5: visible tracks and releases only, with every exclusion the
  prompt lists; distinct; newest first; suspended → 404; soft-deleted → 404; old slug → 301 `/artist/{current}`; no
  `portfolioImages` / `averageRating` / `reviewCount` / `isOwnProfile` in the JSON; anonymous + `public-read`; the old
  artist read null (→ 404) for a suspended creator and found for an active one). Unit: the validator (3). Vitest:
  `PublicCreatorPage.test.tsx` (6). Playwright: `/artist/ana` added to the themed-pages test.
- **Playwright spec updated for the replaced page:** `e2e/public-page-breakpoints.spec.ts` pinned the deleted portfolio
  page's layout ("the side column joins at 1100", "the portfolio is two columns below 800 and three from 800") and
  mocked `GET /api/v1/public/artists/maria-silva`. Those two tests went with the page; one new test pins the creator
  page's band that visibly changes (photo above the name below 800, beside it from 800, no overflow), and the
  ten-width overflow pass now mocks `GET /api/v1/creators/maria-silva`. Net: one test fewer per colour-scheme project.
- **Deviation:** the old public artist read is exercised through the host's real MediatR pipeline against the real
  database, not over HTTP: mapping all of `PublicEndpoints` in the test host fails startup (its other routes need the
  geo, currency and billing services). The endpoint turns `null` into 404 in one line (`PublicEndpoints.GetPublicArtist`).
- **Help:** `creator-page` rewritten in `helpContent.ts` and the manual (summary, steps, keywords, related exactly as
  given; manual **Where:** `/artist/<name>`). The article's `route` is `/charts`, not `/charts/top-100`: the Help test
  "every article's page is a real route" accepts only declared routes, and `/charts` is the declared route that
  redirects to `/charts/top-100` (`listener-charts` uses it too).
- **Changed Help sentences** (`git grep -i "creator's page"`): `portfolio-review` step 1 "Open a piece of work, from
  Discover or from a creator's page." → "Open a piece of work on Discover." (both surfaces): the creator page no longer
  shows portfolio pieces. `discover-browse` step 4 and the FAQ answer left as they are (still true). Tour: none.

## P4: Close — done

### Final counts (on `2cb69f0`, code identical to the branch head)

| Suite | Baseline | Final | Change |
|---|---|---|---|
| Release build | 0 errors, 0 warnings | 0 errors, 0 warnings | no new warning codes |
| `dotnet format --verify-no-changes` | — | clean | |
| Unit | 1,795 | 1,805 | +10 (validators: 6 + 1 + 3) |
| Integration | 314 | 323 | +9 (home 4, creator 5) |
| Frontend `tsc -b` | clean | clean | |
| Frontend lint | 0 errors / 7 warnings | 0 errors / 7 warnings | unchanged |
| Vitest | 1,448 in 135 files | 1,441 in 137 files | −7 net: −26 deleted `ArtistPortfolioPage` tests, −3 Home tests moved out of `PublicContentPages`, +22 new (layout 2, in-layout 4, `HomePage` 7, header +1, router 2, `PublicCreatorPage` 6) |
| Playwright (both projects) | 148 | 162 | +14: themed public pages ×7 (home, home empty, chart, genre, track, release, creator) + Report dialog = 8 per project, minus the breakpoints spec's net −1 per project |

The frontend count drops only through the deleted `ArtistPortfolioPage` tests (26); every other change adds or moves.

### Docs
- `architecture.md` "AllowAnonymous Exceptions": rows for `GET /api/v1/tracks`, `GET /api/v1/genres`,
  `GET /api/v1/creators/{slug}`; the `/api/v1/public/artists/{slug}` row notes the suspension check and that no page
  reads it now. Feature Module Map: the three endpoints under Catalog and SEO; `PublicCatalogLayout`, `HomePage` and
  `PublicCreatorPage` under Public catalog. No Decisions Log row: every choice above is either dictated by the prompt
  or a deviation recorded here, none is a new architectural decision.
- `ui-reference-2026-11-28.md` §1: three "done by run-report-public-catalog-ux-2026-11-28" lines (`/`, `/artist/:slug`,
  theme). Nothing else changed.
- `frontend.md`: "Public catalog layout" section (P1).

## Open decisions and flagged items

1. **Neutral copy (open decision 1).** The lede, section headings, empty states, tagline and meta description are the
   prompt's neutral strings, used exactly. Final wording is Marketing's (`docs/claude/copy-placeholders-2026-11-28.md`).
   The section empty-state lines ("No tracks have charted yet this week.", "No staff picks yet." reused from
   `ChartPage`; "No tracks have been published yet." for New tracks) and "This list could not be loaded." were not given
   by the prompt; they follow the chart page's wording and are Marketing's to replace too.
2. **Genre index threshold (open decision 2).** Implemented as written: the home page lists genres with at least
   `Seo:MinVisibleItemsToIndex` (default 3) visible tracks; with none, the section is hidden.
3. **Brand mark pen icon (open decision 3).** Left as is (`PublicPageHeader.tsx`, `BrandMark` SVG). Design follow-up:
   it is a tattoo-era mark.
4. **Tattoo/studio copy outside this run's pages (open decision 4), not changed.** `git grep -n -i -E "tattoo|studio"
   -- frontend/src/features/public` (components and API, tests excluded), hits per file: `RefundPolicyPage.tsx` 13,
   `PortfolioFeed.tsx` 16, `FaqPage.tsx` 6, `ReviewSection.tsx` 5, `FeaturesPage.tsx` 4, `PrivacyPolicyPage.tsx` 4,
   `TermsOfServicePage.tsx` 3, `PricingPage.tsx` 2, `NotFoundPage.tsx` 2 (incl. the "Discover studios" link),
   `DiscoverPage.tsx` 2, `categoryConstants.ts` 2, `publicApi.ts` 2, `ContactPage.tsx` 1, `MarketingCtaRow.tsx` 1.
   (`ArtistPortfolioPage.tsx`, with 10, was deleted in P3.)
5. **Dead-for-now endpoints:** RTK Query `getPublicArtist` and `recordArtistView` have no consumer; the backend
   `GET /api/v1/public/artists/{slug}` and `POST /api/v1/public/artists/{slug}/view` stay (UX3).
6. **Deviations from the prompt** (each explained in its phase): 422 instead of 400 for an out-of-range `limit`; rate
   limit asserted by policy metadata, as the suite does elsewhere; Report dialog paints the canvas, not the surface;
   `creator-page` Help route `/charts` (a declared route) instead of `/charts/top-100`; the old artist read tested
   through MediatR rather than HTTP; the chart "New" badge recoloured to `text-link` (an AA failure the new scan found);
   `e2e/public-page-breakpoints.spec.ts` updated for the replaced page; `getChart` gained an optional `limit`.
7. **Phase commits:** the work was written P1 → P2 → P3 in one tree and committed per phase afterwards, using P1-only
   and P2-only variants of the shared files (`accessibility.spec.ts`, `SeoQueries.cs`, `SeoResponses.cs`,
   `SeoEndpoints.cs`, `SeoTests.cs`). The P2 backend was built on its own before its commit; the P1 commit was not
   built separately. The full suites ran on the combined P1+P2 state and on the final state. The P3 `creator-page` Help
   rewrite landed in the P2 commit (same two Help files).
8. **Benchmark gaps (rule 6), deliberate and recorded in ui-reference §16:** no artwork, BPM, key, player, follow,
   curator charts or creator "top tracks this week". The public catalog follows `prefers-color-scheme` where Beatport
   and Traxsource are dark by default (UX1).

## Final self-check (§6)

| Check | Result |
|---|---|
| Clean Release build, no new warning codes; all suites green, counts recorded | Pass (table above) |
| `git diff --stat main -- '*.csproj' package.json pnpm-lock.yaml` empty | Pass (also `frontend/package.json`, `frontend/pnpm-lock.yaml`) |
| No drift into the do-not-touch list (`Application/Charts`, `Application/Plays`, `SeoPayloads.cs`, `SeoRendering.cs`, `layouts/`, `DiscoverPage.tsx`, `ArtistDetailPage.tsx`, dormant modules); `index.css` only the comment | Pass (`git diff --name-only main` has none of them; the `index.css` diff is comment lines only) |
| Every new endpoint anonymous **and** `public-read`, reading through `WherePubliclyVisible` | Pass (integration tests assert the metadata; the genre list uses the visible-track predicate) |
| No PII in logs | Pass (no log line added) |
| `git grep -n -i -E "tattoo\|studio"` on `HomePage.tsx`, `PublicPageHeader.tsx`, `PublicCreatorPage.tsx`, `legalEntity.ts`, `index.html` | Pass (no output) |
| Help: `catalog-home` in both places; `creator-page` rewritten in both; P1 "no Help change" stated | Pass |
| Axe clean on every themed public page in light and dark | Pass (`accessibility.spec.ts`, both projects) |

## Local verify commands

```bash
git checkout feat/public-catalog-ux
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
cd frontend && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test
# e2e: SynthCrate's Vite on 5199 (5173 is another app on this machine)
corepack pnpm exec vite --port 5199 --strictPort &
PLAYWRIGHT_BASE_URL=http://localhost:5199 corepack pnpm exec playwright test
```
