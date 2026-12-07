# Run report: genres, families and sub-genres (D50, 2026-12-07)

Prompt: `docs/claude/overnight-prompt-genres-2026-12-07.md` (Desktop's D50), run as Part B of the combined overnight
prompt `docs/claude/overnight-prompt-d49-d50-2026-12-07.md` (both copied in this commit). Spec: Desktop's genre spec,
revision 2 (`claude-shared\handoffs\desktop-spec-genres-2026-12-07.md`). Run by Claude Code, autonomously, on
2026-12-07 from 04:39 (Europe/Paris), after Part A (D49) was merged as #69. Decisions: PD99, PD101, PD104–PD108 (Phi),
GS1–GS9 and GS7b (Desktop). GitHub go-ahead: PD109, this branch only.

This report is in the branch's records commit, so it is written before the PR exists. The PR number, the 7 checks, the
merge commit and the post-merge runs are in `claude-shared\handoffs\code-report-genres-2026-12-07.md`.

**No phase hit a STOP.** Every GS decision is built. Fourteen Code decisions (D50-C1 to D50-C14) are recorded; the
ones Desktop should look at are in §9.

## 0. Live state and baseline

Run rule R2: Part A is merged (`3e4596f`, "Merge pull request #69 …"), its post-merge CI and CodeQL green. Live state
matched §0: `main` = `origin/main` = `3e4596f`, a clean tree, open PRs #56 and #63 (Dependabot) only. Branch
`feat/genres-2026-12-07` from `3e4596f`.

Baseline on `3e4596f` (run rule R4), suites one after another, green on the first run, equal to D49's final numbers:

| Suite | Measured |
|---|---|
| Build (Release, `--no-incremental`) | 0 errors, 0 warnings |
| Unit | 2067 passed |
| Integration | 498 passed |
| `dotnet format --verify-no-changes` | clean |
| `tsc -b` | clean |
| Lint | 0 errors / 7 warnings |
| Vitest | 1737 passed (164 files) |
| Playwright (both projects) | 288 passed (12.9 min) |
| `test:csp` | 14 passed |
| Entry chunk | 296.4 KB gzip of 325 KB |

## 1. P1. Domain, database, seed. Commit `ba68327`

- `Genre`: `IsActive` (default true), `IsFamily`, `Rename`, `SetActive`, `NameMaxLength = 100`.
- `Track`: `SubGenreId`; `Edit(title, genreId, subGenreId, now)`; `Publish` throws
  `BusinessRuleViolationException("Before publishing, choose a genre.")` after the provenance and AI-only checks
  (D50-C2).
- `GenreSlug` (`Application/Catalog/Genres`): `From`, `ForSubGenre`, `Unique`.
- `GenreSeed` (`GenreConfiguration.cs`): the 15 genres and 37 sub-genres of PD108 with fixed ids, applied by `HasData`.

### The migration (`20261207034736_AddGenreIsActiveSubGenreAndSeed`)

Additive. In order:

1. `ALTER TABLE tracks ADD SubGenreId char(36) NULL`
2. `ALTER TABLE genres ADD IsActive tinyint(1) NOT NULL DEFAULT TRUE` (existing rows become active)
3. `INSERT INTO genres (Id, IsActive, Name, ParentGenreId, Slug)`: 52 rows (15 with a null parent, 37 with one)
4. `CREATE INDEX ix_tracks_sub_genre_id ON tracks (SubGenreId)`
5. `CREATE INDEX ix_genres_is_active_name ON genres (IsActive, Name)`
6. `ALTER TABLE tracks ADD CONSTRAINT FK_tracks_genres_SubGenreId FOREIGN KEY (SubGenreId) REFERENCES genres (Id) ON DELETE RESTRICT`

`Down` drops the foreign key, the two indexes, the 52 rows and the two columns. Reviewed, and run forward and back on
a **copy** of the local dev database (D50-C6): 2 track rows and 0 genres before, 52 genres after, the tracks
untouched; back again, the copy matched the original schema. The dev database itself was not touched. No table is
rewritten beyond the two `ADD` columns, and no existing value changes.

A database that already has a genre with one of the 52 seeded slugs would fail step 3 (the unique slug index). The
local database has no genre, and there is no production database yet.

### Who calls `Track.Publish` (GS6)

One production caller: `PublishTrackHandler` (`Application/Tracks/Commands/ProvenanceCommands.cs`), then
`track.Release.Publish(now)` for a draft release. Hide and restore (creator and admin), moderation takedown and
reinstatement, and the restore of a deleted track change the status through `Restore` / `RestoreTo` and their own
methods; none calls `Publish`. So the genre rule can't block a track that was already published from coming back, and
tracks published before D50 with no genre stay public
(`GenreEndpointTests.ATrackPublishedBeforeTheRule_StaysPublishedAndVisible_WithoutAGenre`).

## 2. P2. API. Commit `67c18d9`

| Endpoint | Policy | Notes |
|---|---|---|
| `GET /api/v1/catalog/genres` | anonymous, `public-read` | The managed list. New row in "AllowAnonymous Exceptions" |
| `GET /api/v1/platform/genres` | `AdminOnly` | With `trackCount` and `visibleTrackCount` |
| `POST /api/v1/platform/genres` | `AdminOnly` | Audited `genre.created` (`slug`, `parentGenreId`) |
| `PUT /api/v1/platform/genres/{id}` | `AdminOnly` | Audited `genre.updated` (`renamed`, `isActive`) |
| `GET /api/v1/genres/{slug}?sub=` | anonymous (existing) | `subGenres` with counts; `sub` narrows the list |
| `PUT /api/v1/creator/tracks/{id}` | `CreatorAndAbove` (existing) | Takes `genreId` and `subGenreId`; audited `track.updated` |
| `POST /api/v1/creator/tracks` | `CreatorAndAbove` (existing) | Takes an optional `genreId` and `subGenreId` |
| `GET /api/v1/tracks/{slug}` | anonymous (existing) | Gains `subGenreName` |

The admin routes are under `/api/v1/platform`, not `/api/v1/admin` (D50-C1). Every endpoint has a validator.

### The API contract change (GS7, D50-C3)

`PUT /api/v1/creator/tracks/{id}` now needs `genreId` and `subGenreId` in the body, beside `title`. `null` is a value
(it clears the field); a **missing key is a 400**. Before D50 a body of `{ "title": "…" }` was accepted and silently
cleared the genre. The app's own frontend never called this endpoint before D50, so nothing in the product breaks;
any other client must send the two keys. `POST /api/v1/creator/tracks` keeps accepting `{ releaseId, title }`.

### Rules and their answers

- Unknown genre, a sub-genre as the genre, a sub-genre of another genre, a sub-genre without a genre, an inactive
  value that isn't the track's current one: 422, each with its own sentence (`TrackGenreRules`).
- After the first publish, a creator changing or clearing a filled genre or sub-genre: 422 "To change the genre of a
  published track, contact us." Filling an empty one: allowed. An admin: allowed (GS7b, GS9).
- Publishing without a genre: 422 "Before publishing, choose a genre."
- Another creator's track: 404 (the ownership guard;
  `GenreEndpointTests.AnotherCreator_SettingAGenre_Gets404_AndTheTrackKeepsItsOwn`).
- A duplicate name among genres, or among one genre's sub-genres: 409. A sub-genre of a sub-genre: 422.
- A sub-genre's slug as a genre page: 404, in `GET /api/v1/genres/{slug}` and in the SEO payload (D50-C7). A `sub`
  that isn't the genre's: 422.

When a published track's genre or sub-genre changes, `CatalogChangeEffects` drops the old and the new genre page, the
track and the charts from the cache, enqueues the chart rebuild and the sitemap regeneration. A title-only edit of a
published track still drops nothing, as before (D50-C5; §9).

Logs: no log statement was added. Audit metadata holds ids, slugs and booleans only.

## 3. P3. Creator surfaces. Commit `c52187d`

- `TrackGenreForm` in a "Track details" card above "Publish" on `/creator/tracks/:id`: Genre and Sub-genre (native
  selects, 44 px), helper texts ("Required to publish. Don't see your genre? Tell us through Contact." / "Optional."),
  "(no longer offered)" on a current value that was switched off, read-only filled fields after the first publish with
  "Contact us to change the genre of a published track.", the notice for a published track without a genre, "Save
  genre" (inactive with a reason until something changed), loading, error with retry and "No genres yet: ask an
  admin."
- Publish: "Choose a genre to publish." as the button's reason and as a visible line, before the first publish only
  (D50-C12).
- My Tracks: "Choose a genre" on a published track with no genre (GS8).
- **Benchmark:** Bandcamp and SoundCloud ask for the genre from a fixed list at upload; Beatport requires one primary
  genre per track (the spec's §2, searched by Desktop on 2026-12-07; not re-fetched in this run).

## 4. P4. Admin genres page. Commit `19da823`

- `/platform/genres` (`GenresAdminPage`): one table, each genre followed by its sub-genres; Name, Slug, Status (Active /
  Inactive as text), Tracks, Visible tracks, Actions. "Add genre", "Add sub-genre" per genre, "Rename", "Deactivate"
  (confirmation: "Tracks that already have it keep it"), "Reactivate". The add dialog shows the slug the genre will
  get (D50-C10). Loading, error with retry, empty.
- Nav item "Genres" (`data-tour="admin-genres-nav"`).
- **An admin changing a published track's genre:** the creator track page, opened as an admin, keeps both fields
  enabled (Vitest `TrackGenre.test.tsx`; the server side in `GenreEndpointTests`). Nothing linked an admin to that
  page, so the public track page now shows admins a "Manage this track" link (D50-C9, not in the spec).
- **Benchmark:** deactivate instead of delete, with an audit trail, as the existing AI generators page does.

## 5. P5. Listener surfaces. Commit `910460a`

- Discover: the Genre filter lists the genres with at least one visible track (GS5). **Density guards re-run and
  unchanged:** unfiltered at least 10 rows above the fold at 1280×900 (list top at most 306), filtered at least 9
  (list top at most 374); `e2e/public-page-breakpoints.spec.ts` green.
- Genre page: the "Sub-genre" select and `?sub=` (D50-C11); `noindex,follow` on a `?sub=` view.
- Track page: "House › Deep House".
- Rows keep the genre (the family) in the Genre column.
- **Benchmark:** Beatport's genre pages filter by sub-genre (ui-reference §11).

## 6. Tests

Final self-check on `910460a` (the last code commit) with this commit's `docs/claude/` changes in the working tree,
suites one after another:

| Suite | Result |
|---|---|
| Build (Release, `--no-incremental`) | 0 errors, 0 warnings |
| Unit | 2119 passed (2067 before, +52) |
| Integration | 527 passed (498 before, +29) |
| `dotnet format --verify-no-changes` | clean |
| `tsc -b` | clean |
| Lint | 0 errors / 7 warnings (the baseline's seven) |
| Vitest | 1790 passed (166 files) (1737 before, +53; 164 files before, +2) |
| Playwright (both projects) | 304 passed (13.7 min) (288 before, +16: 8 tests × 2 projects) |
| `test:csp` | 14 passed |
| Entry chunk | 297.5 KB gzip of 325 KB (296.4 KB before) |

Every suite was green on its first run in the final self-check and in each phase's own check. No test outside the
change failed at any point, so PD65's rerun rule was never used.

New tests, by file:

- Unit: `Catalog/GenreTests.cs` (the slug helper, the entity, the seed list: 15 + 37, unique slugs, every sub-genre
  under a family), `Catalog/TrackGenreRulesTests.cs` (GS7 and GS7b, the handler as creator and as admin, audit
  metadata keys), `Tracks/ProvenanceTests.cs` (+1: publishing without a genre leaves track and release unpublished).
- Integration: `Infrastructure/GenreSeedMigrationTests.cs` (the migrated database has the list, the columns and the
  indexes), `Endpoints/GenreEndpointTests.cs` (26: the options list, admin-only 401 / 403, create / rename / off / on
  with audit rows, slug rules, 409 and 422 cases, another creator's track 404, the GS7 and GS7b matrices, the admin
  change with its cache keys and jobs, publish 422 then 200, the legacy track, the genre page's `sub`, sub-genre slugs
  404). Existing tests that published without a genre now set one, or publish "as before the rule" where the legacy
  state is the point.
- Vitest: `TrackGenre.test.tsx` (19), `GenresAdminPage.test.tsx` (24, with the slug preview), `DiscoverPage.test.tsx`
  (+2), `SeoPages.test.tsx` (+6, the genre page's filter), `TrackPages.test.tsx` (+2), `SuspendedCreator` and
  `TakenDownWork` (assertions added).
- Playwright: `e2e/track-genre.spec.ts` (6 × 2 projects: choose House and Deep House and publish; the reminder link at
  1280 and 360 px; Discover's filter; the genre page's filter at 1280 and 360 px with the track page line),
  `e2e/genres-admin.spec.ts` (2 × 2: add and deactivate a sub-genre and what the picker then shows; the page at
  360 px). axe (WCAG 2.1 AA) on the creator track page in three states, the admin page with each dialog open and at
  360 px, and `/genre/house?sub=house-deep-house`. `provenance-v2.spec.ts` and `risk-areas-flows.spec.ts` now carry
  or choose a genre before publishing; five specs that open Discover mock the managed list.

Failures during the run, all inside the change and fixed before the phase's commit:

- P1, unit: `PublishTrackHandlerTests.Publish_AlsoPublishesADraftRelease` published a track with no genre. The test
  gives it one; a new test covers the refusal.
- P1, integration: `ProvenanceEndpointTests.Owner_SavesProvenance_ThenPublishes…` the same; it now asserts the 422,
  sets a genre, then publishes.
- P1, format: the new migration file had a UTF-8 BOM (`dotnet format`: CHARSET). Removed.
- P4, Vitest: 6 of the new admin-page tests on their first run (the row header's accessible name lost a space; a
  second `role="status"`; focus after a confirmed deactivation went to "Add genre"). The component and the tests were
  corrected.
- P4, Playwright: the spec's mock returned sub-genres unsorted; it now sorts as the server does.

## 7. Help surfaces

| Phase | `helpContent.ts` | Manual (`public/user-manual/index.html`) | Tour |
|---|---|---|---|
| P1 | no Help change (no user surface) | | |
| P2 | no Help change (API only) | | |
| P3 | `creator-upload-track`: new step (choose a genre and a sub-genre under "Track details"; needed to publish; contact us to change it after publishing), two tips, keywords. `creator-ai-provenance`: the publish step and the "blocked until" tip name the genre. New FAQ `faq-choose-a-genre` | `#creator-upload-track` and `#creator-ai-provenance` the same. The manual has no FAQ section: the reminder is a tip in `#creator-upload-track` (D50-C13) | `creatorTour.ts` "Your tracks": "choose its genre on the track's page" added to what publishing needs |
| P4 | new article `admin-genres` (the list, add, rename, deactivate and reactivate, slugs never change, changing a published track's genre) | new section `#admin-genres` and its menu entry | `adminTour.ts`: new step on `admin-genres-nav` |
| P5 | `discover-browse`: "The Genre filter lists the genres that have tracks." `catalog-home`: the Sub-genre filter on a genre's page, a tip on the track page's genre line, keywords (no article covers the genre page, D50-C13) | `#discover-browse` and `#catalog-home` the same | none |

## 8. Decisions recorded (architecture.md Decisions Log)

PD104–PD109 (Phi, status page, 2026-12-07); PD99 and PD101 marked "built in D50" (their rows are from D49, as are
PD102 and PD103); GS1–GS9 and GS7b (Desktop spec, as built); D50-C1 to D50-C14 (Code). New row in "AllowAnonymous
Exceptions" for `GET /api/v1/catalog/genres` (in P2's commit). New "Genres" row in the Feature Module Map; new
"Genres" sections in `backend.md`, `database.md` and `frontend.md`.

## 9. Open items for Desktop

1. **The contract change (D50-C3):** `PUT /api/v1/creator/tracks/{id}` answers 400 without `genreId` and `subGenreId`.
   Accept, or ask for 422 with a field message instead.
2. **"Manage this track" on public track pages, for admins (D50-C9).** Not in the spec. Without it an admin could
   change a published track's genre only by typing `/creator/tracks/{id}`. Keep, move or replace by a track search in
   the admin area.
3. **A title-only edit of a published track drops no cache (D50-C5).** Older than D50, and no UI edits a title yet;
   to decide when one does.
4. **An admin can clear a published track's genre** (the same form, "Choose a genre"). The track stays public and gets
   the creator's reminder. Say if admins should be stopped from that.
5. **The crawler shell doesn't see `?sub=`** (D50-C11): a crawler gets the family page's head, whose canonical is the
   family page. The SPA sets `noindex,follow` on the narrowed view.
6. **Not built, as §5 of the prompt says:** a sub-genre filter on Discover, sub-genre pages and charts, two sub-genres
   per track, tags, merging genres, a "suggest a genre" form, non-electronic genres, DDEX genre mapping, audio-based
   genre detection.
7. **The one published track in the local database has no genre:** it shows the reminder on My Tracks.
8. New baseline: 2119 / 527 / 1790 / 304 / 14, lint 0 errors / 7 warnings, entry chunk 297.5 KB of 325 KB.

## 10. Known gaps

- Playwright runs on the Vite dev server in Chromium, with the API mocked; the rules are proved on a real database by
  the integration tests.
- The benchmarks (Beatport, Bandcamp, SoundCloud) are the spec's; they were not fetched again in this run.
- The migration was run on a copy of the dev database with two tracks, not on a large one. It adds two columns and
  two indexes; on a big `tracks` table the `ALTER`s would take a table rebuild's time.
- The admin table needs 704 px; below that it scrolls inside its frame (the page itself doesn't scroll sideways at
  360 px).
- The slug preview is a client copy of the server's rule (D50-C10): if `GenreSlug` changes, `genreSlug.ts` must
  follow. The table always shows the slug the server made.

## 11. Verify locally

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
dotnet ef database update --project SynthCrate.Infrastructure --startup-project SynthCrate.API   # adds the genres
cd frontend
pnpm exec tsc -b && pnpm lint && pnpm test
pnpm build && node scripts/check-bundle-size.mjs
PLAYWRIGHT_PORT=5098 pnpm exec playwright test e2e/track-genre.spec.ts e2e/genres-admin.spec.ts \
  e2e/public-page-breakpoints.spec.ts
PLAYWRIGHT_PORT=5098 pnpm exec playwright test      # both projects, about 15 minutes
pnpm test:csp                                       # Docker running
```

By eye:
- As a creator, open a track that isn't published: "Track details" has Genre and, after choosing "House",
  Sub-genre. Without a genre, "Publish track" says "Choose a genre to publish."
- Publish it: Genre and Sub-genre are read-only, with "Contact us to change the genre of a published track."
- As an admin, "Genres" in the menu: add a sub-genre, rename it (the slug stays), deactivate it.
- Signed out: `/discover` lists only genres with tracks under Genre; `/genre/house` has "Sub-genre" once a sub-genre
  of House has a public track; a track's page says "House › Deep House".
