# Overnight prompt: genres, families and sub-genres (D50, 2026-12-07)

**Requester:** Phi · **Origin:** D48 P4 (no genre exists, creators can't choose one) and Phi's answers on the status
page: PD99 (a fixed, seeded, admin-managed list), PD101 (genre required for new publishes; reminder on published tracks
without one), PD104 (electronic only, Beatport-style), PD105 (one level of sub-genres), PD106 (missing genres through
Contact), PD107 (only admins change a published track's genre), PD108 (the list in the spec, approved 2026-12-07 03:11), PD109 (GitHub go-ahead).
**The full design is the spec** `claude-shared\handoffs\desktop-spec-genres-2026-12-07.md` (revision 2): this prompt
says what to build in which order; the spec's §1 facts, §3 decisions GS1–GS9 (with GS7b) and §4 layer details are part
of this prompt. Facts read by Desktop from `main` `537ca9b`, 2026-12-07 03:25. · **Mode:** fully autonomous, no user
present. Never stop to ask. A STOP skips that phase and anything that depends on it: record why and continue.
**Run order:** after **D49** has merged (`feat/discover-followups-2026-12-07`); D50 touches the same Discover, Help and
manual files.
**GitHub (PD109, Phi, status page 2026-12-07 03:14):** push this branch, open **one** PR, and merge it (merge commit)
once the 7 required checks pass, **only if** every suite in P6's self-check is green and no phase hit a STOP. Otherwise
push nothing and record "waiting for Phi". Never push to `main` directly, never force-push, never write a closing
keyword followed by `#<number>`. The go-ahead covers this branch only.

---

## 0. Before anything

### 0.1 Live-state check (STOP the whole run and report if it differs)
```bash
git status --short                                   # empty (Desktop's two empty .git/stale-*-desktop-2026-12-07 files may exist: ignore)
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # equal
git log --oneline -1 origin/main                     # "Merge pull request #… from 471k/feat/discover-followups-2026-12-07"
gh pr list --state open                              # only Dependabot #56 and #63
```
If D49 hasn't merged, STOP the run: report and do nothing else. Record the commit you start from.

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/genres-2026-12-07`.

### 0.3 Baseline
Full suite, **one after another, never side by side**: build, unit, integration (Docker), `dotnet format
--verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`), `pnpm test:csp`, the
entry-chunk budget. Expected: D49's final numbers from its code report. One red test → PD65 (one full rerun, a `main`
worktree on another port is fine). Still red → STOP. Run report: `docs/claude/run-report-genres-2026-12-07.md`.

---

## 1. Facts
Spec §1 (G1–G8) plus these, all read on `537ca9b` (re-read on your branch; live code wins):

| # | Fact | Where |
|---|---|---|
| F1 | `GET /api/v1/genres` (home's list, ≥ 3 visible tracks) and `GET /api/v1/genres/{slug}` (genre page) are anonymous, `public-read`. The new options list therefore lives at **`GET /api/v1/catalog/genres`**. | `SynthCrate.API/Endpoints/SeoEndpoints.cs:28-29` |
| F2 | `GetPublicGenreHandler` finds any genre by slug and lists visible tracks `WHERE GenreId == genre.Id` (50, newest first). | `SynthCrate.Application/Seo/SeoQueries.cs:119-137` |
| F3 | `CatalogChangeEffects` computes the affected genre slugs from the tracks' **current** `GenreId` (`:60-62`). Check whether it runs before or after an edit; a genre change must invalidate the old and the new family. | `SynthCrate.Application/Catalog/CatalogChangeEffects.cs` |
| F4 | `CreatorTrackPage` (127 lines): a "Publish" card with the button `disabled={publishState.isLoading \|\| track.status !== "Processed"}` and a "Publishing unlocks when…" line; no title or genre form on the page. | `frontend/src/features/tracks/components/CreatorTrackPage.tsx:47-120` |
| F5 | AllowAnonymous Exceptions table. | `docs/claude/architecture.md:282` |
| F6 | `UpdateTrackCommand` is not `IAuditableCommand`. | `Application/Catalog/Commands/CreatorCatalogCommands.cs:133` |
| F7 | Help ids: `creator-upload-track` (`helpContent.ts:442`), `admin-ai-provenance` (`:479`, the pattern for a new `admin-genres`), `discover-browse`; creator tour step 2 talks about publishing (`tours/creatorTour.ts:15`); admin tour `tours/adminTour.ts`. | as listed |

## 2. Decisions
PD99, PD101, PD104–PD108 (Phi, status page, 2026-12-07) and GS1–GS9 with GS7b (Desktop spec, revision 2): see the
spec §3 and its header. In short: families and one level of sub-genres; track `GenreId` (family, required to publish)
+ `SubGenreId` (optional, of that family); `IsActive` instead of delete; slugs permanent, sub-genre slugs prefixed with
the family; alphabetical; Discover lists families with ≥ 1 visible track; genre page `?sub=`; no sub-genre pages
(404); publish rule in `Track.Publish`; update contract with no defaults; after first publish creators may only fill an
empty genre/sub-genre (422 "To change the genre of a published track, contact us."), admins change anything, audited;
My Tracks reminder; contact route for missing genres.
**Open (flag, never guess):** none. If a GS decision can't be built as written, build the nearest thing, record it as a
Code decision (D50-Cn) and list it for Desktop.

## 3. Do not touch
Chart computation and chart types (`GenreTop100` stays per family; no sub-genre charts); the home page's genre list and
its ≥ 3 rule (`GET /api/v1/genres`); the genre sitemap rule; Discover's filter count (no sub-genre filter on Discover);
row height, 44 px targets, the density guards; the account pages (PD103 spec pending); provenance and the AI-only rule;
nginx, CSP; `main` directly; `chore/extraction`, commit `c2508a9`; CD stays disabled; dormant modules (Billing and
Subscriptions, PromoCodes, Referrals, payment plumbing) stay off.

## 4. Constraints (restated)
No new npm or NuGet packages (flag, don't add). EF Core only; one migration, reviewed SQL. RTK Query for all data; no
`useEffect` for data fetching. TypeScript strict, no `any`. C#: explicit types, no `var` for non-obvious types; MediatR +
FluentValidation, no logic in endpoints, **a validator on every endpoint** (new ones included). **Every endpoint
`.RequireAuthorization("<Policy>")`**: admin genre endpoints `AdminOnly`; the creator track endpoints keep
`CreatorAndAbove`; `GET /api/v1/catalog/genres` is anonymous → **add its AllowAnonymous Exceptions row** (read-only, no
PII, `public-read` rate limit, no user input). **`OwnershipGuard` / `CatalogOwnershipGuard`** on track writes unchanged,
with the 404 integration test for another creator setting a genre. No `IgnoreQueryFilters()`. Never log PII (genre ids
and slugs only); no IPs in clear; no secrets; Serilog structured logs only; no `console.log`. Tests ship with every
change; build and test after each phase; never stack a phase on a red build.

## 5. Do not build blind
Spec §6: sub-genre filter on Discover, sub-genre pages and charts, two sub-genres per track, tags, merging genres, a
"suggest a genre" form, non-electronic families, DDEX genre mapping, audio-based genre detection.

---

## P1. Domain, database, seed (spec §4.1, GS1–GS4)
1. `Genre`: `IsActive` (default true), `Rename`, `SetActive`; families vs sub-genres via `ParentGenreId` (one level).
2. `GenreSeed` with fixed GUIDs; `GenreSlug.From(name)` (application layer) with unit tests; sub-genre slug = family slug
   + `-` + sub-genre slug.
3. `GenreConfiguration`: `IsActive`, index `ix_genres_is_active_name`, `HasData` with the **PD108 list** (spec §4.1,
   15 families, 37 sub-genres; families first).
4. `Track.SubGenreId` (FK Restrict, index `ix_tracks_sub_genre_id`); `Track.Edit(title, genreId, subGenreId, now)`;
   `Track.Publish` throws "Before publishing, choose a genre." when `GenreId` is null (GS6). List every caller of
   `Publish` and confirm restore/unhide paths don't call it.
5. Migration `AddGenreIsActiveSubGenreAndSeed`; review the SQL (no data loss, `tracks` only gains the column); apply on
   an empty and a populated local database.
6. Tests: unit (slug helper, `Publish` with/without genre, `Rename`/`SetActive`); integration (migration applies, 52 rows
   with correct parents).
**Help:** no Help change in this phase (no user surface yet). **Benchmark:** Beatport's genre list grows by adding
genres with their own pages and charts; slugs that never change keep those pages' links stable.
**Commit:** `feat(catalog): seed the electronic genre list with sub-genres`.

## P2. API (spec §4.2, GS5, GS7, GS7b, GS9)
1. `GET /api/v1/catalog/genres` (`GetGenreOptionsQuery`): families with `visibleTrackCount` and their sub-genres,
   alphabetical, active and inactive (the client filters); AllowAnonymous row.
2. Admin `GET/POST/PUT /api/v1/admin/genres` (`AdminOnly`, `IAuditableCommand` `genre.created` / `genre.updated`),
   validators per the spec; 409 duplicate name in the same family (`ConflictException`), 404 unknown id; no delete.
3. `CreateTrackRequest` / `UpdateTrackRequest`: `GenreId`, `SubGenreId` without defaults (GS7); validation of family,
   sub-genre-of-family, inactive only when kept; GS7b after first publish (fill empty only for non-admins; 422 message
   as specified); `UpdateTrackCommand` becomes `IAuditableCommand` (`track.updated`) (GS9).
4. `GET /api/v1/genres/{slug}`: 404 for a sub-genre slug; optional `?sub=` (validator: ≤ 120, must be a sub-genre of
   this family, else 422); response gains `subGenres` with visible counts.
5. `CatalogChangeEffects`: old and new family invalidated on a genre change (F3).
6. Tests (integration): every case in spec §4.4's integration list, including **another creator → 404**, admin policy
   403/401, the GS7b matrix, title-only updates no longer clearing the genre (the client must send it), the publish
   422, already-published tracks untouched, `?sub=` and the sub-genre 404, audit rows.
**Help:** no Help change in this phase (API only; P3–P5 carry the user surfaces). **Benchmark:** Beatport accepts genre
changes after release only through a request (MN2S), the model for GS7b.
**Commit:** `feat(catalog): genre options, admin genre endpoints and the genre rules on tracks`.

## P3. Creator surfaces (spec §4.3, GS7b, GS8)
1. RTK: `getGenreOptions`; `updateTrack` sends `{ id, title, genreId, subGenreId }`; `createTrack` unchanged in the UI
   (genre is set on the track page).
2. `CreatorTrackPage`: a "Track details" card above "Publish" with Genre (families) and Sub-genre (from the chosen
   family; hidden when none), helper texts per the spec (Required to publish; Contact link for missing genres);
   read-only filled fields after first publish with the contact sentence; Save button; loading, error-with-retry and
   empty states. Publish: disabled with "Choose a genre to publish." when `genreId` is null (keep the existing status
   condition).
3. My Tracks (`CreatorCatalogPage`): "Choose a genre" link on published tracks with no genre (accessible name "Choose
   a genre for {title}", 44 px), deep-linking to the field.
4. Tests: Vitest for both pages (states, payloads, read-only after publish, reminder); Playwright: creator picks House ›
   Deep House, publishes, the track shows "House" on Discover and on `/genre/house`; axe on the track page.
**Help (definition of done):** `helpContent.ts` `creator-upload-track` gains the genre step ("Choose a genre, and a
sub-genre if you like, on the track's page. You need a genre to publish. After publishing, contact us to change it.");
a creator FAQ entry "Why does My Tracks say Choose a genre?"; manual `#creator-upload-track` and the FAQ the same;
`tours/creatorTour.ts` step 2 adds "choose a genre" to the publish requirements.
**Benchmark:** Bandcamp and SoundCloud ask for the genre from a fixed list at upload; Beatport requires one primary genre
per track.
**Commit:** `feat(tracks): choose a genre and sub-genre before publishing`.

## P4. Admin genres page (spec §4.3)
1. `/platform/genres` (`GenresAdminPage`, modelled on `AiGeneratorsAdminPage`): families with their sub-genres; Add
   genre, Add sub-genre (per family), Rename, Deactivate/Reactivate (confirmation saying tracks keep it); Tracks and
   Visible tracks counts; empty, loading, error states. Nav item "Genres" in `AdminLayout` (`tourId: "admin-genres-nav"`).
2. Admins changing a published track's genre: reuse the creator track page as admin (the guard lets admins through);
   check the read-only rule doesn't apply to admins.
3. Tests: Vitest (states, dialogs, validation messages); Playwright: admin adds a sub-genre, deactivates it, the creator
   picker no longer offers it, a track that had it keeps it; axe on the page.
**Help (definition of done):** new `helpContent.ts` article `admin-genres` (families and sub-genres, add, rename,
deactivate, slugs never change, changing a published track's genre); manual `#admin-genres`; `tours/adminTour.ts` step
on `admin-genres-nav`.
**Benchmark:** B2B back-offices manage reference lists with deactivate instead of delete and an audit trail (as the
existing AI generators page does).
**Commit:** `feat(platform): manage genres and sub-genres`.

## P5. Listener surfaces (GS5)
1. Discover's Genre filter reads `getGenreOptions` and lists families with `visibleTrackCount ≥ 1` (the select's
   options; value and URL param unchanged). Re-run the density guards (unfiltered ≥ 10, filtered ≥ 9).
2. Genre page: "Sub-genre" select (`?sub=`) when the family has sub-genres with visible tracks; URL state; empty state
   for a sub-genre with no tracks; `noindex,follow` on `?sub=` views (as Discover's filtered views).
3. Track page: "House › Deep House" where the genre shows today (sub-genre only when set).
4. Tests: Vitest (Discover options filtering, genre page filter states); Playwright (genre page filter, track page
   line); axe on `/genre/house?sub=house-deep-house`.
**Help (definition of done):** `discover-browse`: "The Genre filter lists the genres that have tracks."; the genre
page's article (or `catalog-home` if there is none; record which): the sub-genre filter; manual the same; tours: none.
**Benchmark:** Beatport's genre pages filter by sub-genre (ui-reference §11).
**Commit:** `feat(public): genre filter from the managed list and sub-genre filtering on genre pages`.

## P6. Records and close
- Decisions Log rows: PD99, PD101, PD102–PD109 (Phi, status page, 2026-12-07), GS1–GS9 and GS7b (Desktop spec), plus
  Code decisions (D50-Cn). AllowAnonymous row for `GET /api/v1/catalog/genres`.
- `backend.md` / `database.md` / `frontend.md`: genres (model, endpoints, rules, pages).
- Run report: phases, the migration SQL summary, the `Publish` caller list, the API contract change (GS7), tests
  (counts), Help surfaces, open items, local verify commands. Copy this prompt to `docs/claude/overnight-prompt-genres-2026-12-07.md`.
- Commit: `docs(claude): record the genre decisions and the D50 run`.
- Final self-check (suites one after another): clean build, all green, format, `tsc -b`, lint 0 errors, entry chunk
  under budget, migration reviewed, no drift into §3, no PII in logs, Help updated in P3–P5.
- `claude-shared\handoffs\code-report-genres-2026-12-07.md` (README row verbatim in it), refreshed handoff, `log.md`
  lines.

## P7. GitHub (PD109)
Only if every suite in P6's self-check is green and no phase hit a
STOP: push, one PR (body: P1–P6, the migration, the API change, Help, PD/GS rows, your session's attribution lines; no
closing keywords), wait for the 7 required checks, green → `gh pr merge --merge`; red → one rerun of a flaky job at
most, else leave it open for Phi. After the merge: post-merge CI and CodeQL (full SHA for `gh run list --commit`),
`git pull --ff-only`, `git branch -d`; record PR, merge commit and checks in the code report and handoff.
