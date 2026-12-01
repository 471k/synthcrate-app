# Overnight master prompt: track and release delete flow (PD31, D19, 2026-12-01)

**Requester:** Phi · **Origin:** decision PD31 (form, 2026-12-01 12:13: "Spec a delete flow for drafts and published
work"), from the gap Code hit in D15 (`claude-shared\handoffs\code-report-d15-2026-12-01.md` §1–2). Facts read by Desktop
from branch `feat/creator-profile-editor` at `6ac0f01` on 2026-12-01 around 12:30. · **Mode:** fully autonomous, no
user present. Never stop to ask. A STOP skips that phase and anything depending on it; record why and continue.
**Assumed (decided, don't reopen):** global catalog + ownership guards (2026-11-24); non-tenant `DeletedAt` filter
(2026-11-27) — this run is its first writer for tracks and releases; a suspended creator can't write (2026-11-27);
moderation takedown is a sanction, separate from deletion (risk-areas P5).
**Run order:** after D18 (both touch `CreatorCatalogEndpoints`, the catalog pages and the reference reader). If D18
hasn't merged, branch from current `main` anyway and resolve conflicts when D18 lands; record it.
**GitHub (README rule 10):** branch + PR, merged only on green required checks, and **only if Phi has given the
go-ahead for this run**. Without it: commit locally, don't push, and record "waiting for Phi's go-ahead". No direct
push to `main`, no force-push, no `--admin`. Never write a closing keyword followed by `#<number>`.

**Purpose.** Neither creators nor admins can delete a track or a release; the only removal is a moderation takedown.
This run lets the owner (or an admin) delete a draft or published track or a whole release with one confirmed action,
keeps the history that charts, fraud checks and moderation rely on, removes the audio and cover from storage after a
30-day restore window, and gives admins a "Recently deleted" list with restore. It also removes the D14 P3 test row.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git status --short                                           # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main  # equal: the newest merge named in
                                                             # claude-shared\handoffs\handoff-2026-11-30.md (D18's, or
                                                             # D17's if D18 is still local)
gh pr list --state open --json number                        # [] (or D18's PR only: record it)
```
A dirty tree gets `chore: checkpoint before catalog-delete` (never a stash).

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/catalog-delete` (resume if it exists).

### 0.3 Baseline
Build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects
(`PLAYWRIGHT_PORT=5098`). Red → record and STOP the run.

### 0.4 Run report
`docs/claude/run-report-catalog-delete-2026-12-01.md`: checklist P1–P6 + Close.

---

## 1. Facts (from `6ac0f01`; re-read on `main` before editing)

| # | Fact | Where |
|---|---|---|
| F1 | `Track` and `Release` inherit `AuditedEntity.DeletedAt` and have `HasQueryFilter(x => x.DeletedAt == null)`. **Nothing sets `DeletedAt`** on either today. `CatalogVisibility` already excludes deleted tracks, releases and creators. | `Domain/Entities/AuditedEntity.cs`, `Infrastructure/Persistence/AppDbContext.cs:114-115`, `Application/Catalog/CatalogVisibility.cs:21-45` |
| F2 | No delete route, command or UI exists for tracks or releases (`CreatorCatalogEndpoints` has no `MapDelete`). | `API/Endpoints/CreatorCatalogEndpoints.cs` |
| F3 | Slugs of soft-deleted tracks and releases stay reserved: `CatalogSlugs` checks with `IgnoreQueryFilters()` (approved usage) and unique indexes back it. | `Application/Catalog/CatalogSlugs.cs:12-27` |
| F4 | Rows keyed to a track: `PlayEvent`, `TrackPlayDailyAggregate`, `PlayExclusionDailyAggregate`, `ChartSnapshotEntry`, `StaffPick`, `TrackAiScan`, `TrackProvenance` (+ attestation), `UploadStart`; moderation rows target tracks/releases through `ModerationTargetType`. Current charts read `IsCurrent` snapshots joined with `WhereChartEligible()` tracks, so an ineligible track drops out; staff picks are filtered the same way. | `Domain/Plays/PlayEntities.cs`, `Domain/Charts/ChartEntities.cs`, `Domain/AiDetection/TrackAiScan.cs`, `Domain/Provenance/TrackProvenance.cs`, `Application/Charts/ChartQueries.cs:40-135` |
| F5 | Public reads of a taken-down track/release answer 410 (`GoneException`, `GetPublicTrackHandler.TakenDownMessage`); others 404. | `Application/Seo/SeoPayloads.cs:82, 130-170` |
| F6 | Moderation's side effects for a hidden/taken-down target: remove the catalog/SEO/embed cache keys for its tracks, releases, creator, genres and charts, `EnqueueChartRebuildForTrack` per track, `EnqueueSitemapRegeneration`. | `Application/Moderation/ModerationServices.cs:40-95` |
| F7 | Storage quota usage = sum of `OriginalBytes` over the creator's tracks **through the query filter**, so a soft-deleted track stops counting at once. | `Infrastructure/Services/PlanLimitService.cs:215-228` |
| F8 | `StoredObjectReferenceReader` counts soft-deleted rows (`IgnoreQueryFilters()`, no `DeletedAt` predicate) so their objects are never swept while the row could be restored; `Track.OriginalObjectKey` is source 12 (and, after D18, `Release.CoverObjectKey`). Audio lives behind `IAudioStorage` (private bucket, PD4). | `Infrastructure/Services/StoredObjectReferenceReader.cs`, `Domain/Interfaces/IAudioStorage.cs` |
| F9 | Admin catalog actions live under `/api/v1/platform/moderation` and `/api/v1/platform/creators` (`AdminOnly`) in `ModerationEndpoints`. `IAuditableCommand` + `AuditLogBehavior` write audit rows. | `API/Endpoints/ModerationEndpoints.cs:25-43` |
| F10 | The D14 P3 test track `0b9a42c3-772d-4be6-afdc-04c3e09ed09c` ("D14 P3 smoke test 2026-12-01", demo creator) and its release `9107e63d-d5de-414d-a2c9-c82feb25e69f` are still in the local DB; their original was already deleted from storage in D15. | `code-report-d15-2026-12-01.md` §1 |

---

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD31 | A delete flow for drafts and published work: owner or admin, ownership guard + 404 test, soft delete with confirmation, published work leaves public pages first, storage deleted, plays and chart history kept | Phi (form, 2026-12-01 12:13) | all |
| DL1 | **Delete = soft delete in one action.** `Track.Delete(now)` / `Release.Delete(now)` set `DeletedAt` (a release delete also deletes all its tracks in the same transaction). A published item disappears from every public surface at once because `CatalogVisibility` already excludes it; no separate unpublish step is shown to the creator. | Desktop spec (reading of PD31 "unpublished first") | P1 |
| DL2 | **Creators can't delete while moderation is open or after a takedown:** refuse with 409 when the track (or, for a release, the release or any of its tracks) is `TakenDown`, or has an open `ContentReport` or unresolved `ModerationFlag`. Message: "This track is under review or was removed by moderation, so it can't be deleted right now." Admins are not refused. (Keeps evidence and stops deleting to dodge a report; SoundCloud also keeps copyright-blocked tracks undeletable.) | Desktop spec | P1 |
| DL3 | **30-day restore window, then storage purge.** Objects stay while the row can be restored. A daily Hangfire job deletes, for items deleted more than `CatalogDelete:RestoreDays` (30) days ago, the track original through `IAudioStorage` (and any rendition/preview keys if present), and the release cover through `IR2Service` (after D18), then clears the keys on the row (`Track.PurgeStorage(now)`, `Release.PurgeCover(now)`). Rows are never hard-deleted. | Desktop spec (PD31 "storage objects deleted", with a safety window) | P2 |
| DL4 | **History is kept:** plays, daily aggregates, exclusions, chart snapshot entries, staff-pick rows, AI scans, provenance, moderation records and audit rows stay untouched. Current charts drop the item through the existing eligibility filter after the rebuild. | Desktop spec (PD31) | P1 |
| DL5 | **Public URL of a deleted item answers 410** with "This track was deleted by its creator." / "This release was deleted by its creator." (same mechanism as takedowns, F5), so search engines drop it. The slug stays reserved (F3). | Desktop spec | P1 |
| DL6 | **Side effects reuse moderation's**: cache keys, chart rebuild per track, sitemap regeneration (F6). Extract the shared part into one service (`CatalogChangeEffects` or similar) if it isn't already one, and call it from both. | Desktop spec | P1 |
| DL7 | **Admin restore** within the window: `POST /api/v1/platform/catalog/tracks/{id}/restore` and `.../releases/{id}/restore` (`AdminOnly`). Restoring a release restores the tracks deleted with it (same `DeletedAt` instant), not tracks deleted earlier on their own. After the purge: 409 "The audio for this track was already removed, so it can't be restored." A restored item returns to its pre-delete status. | Desktop spec | P3 |
| DL8 | **Audit:** `catalog.track.deleted`, `catalog.release.deleted` (metadata: previous status, track count), `catalog.track.restored`, `catalog.release.restored`. The purge job logs one structured line per item; no audit row (system action). | Desktop spec | P1–P3 |
| DL9 | **Storage quota** frees at once on delete (F7, existing behaviour, unchanged); record it in Help. | Desktop spec | P4 |

**Open (flag, never guess):** what happens to a deleted track's place in **future** analytics/insights pages (none exist
today) and whether creators should see their deleted items themselves (a creator-side "trash"): not built; note them.

---

## 3. Do not touch

| What | Why |
|---|---|
| Moderation takedown/hide/restore behaviour and messages | Sanctions stay separate (DL2 only reads their state). |
| Play, aggregate, exclusion, snapshot, staff-pick, AI scan, provenance and moderation rows | DL4: kept. |
| Account deletion (`DeleteMyAccountCommand`) | Its rules (profile and published work stay) are a separate decision. |
| Hard deletes of catalog rows | DL3: rows are never hard-deleted. |
| Bucket settings, CORS, tokens, `.env`, Cloudflare | No infrastructure change. |
| `main` directly, force-push, `chore/extraction`, commit `c2508a9` | README rule 10; public repo. |
| CD; Billing and Subscriptions, PromoCodes, Referrals, payment plumbing | Disabled / dormant. |

## 4. Constraints (restated)
No new npm or NuGet packages. RTK Query, no `useEffect` for data fetching (no approved exceptions needed). TypeScript
strict, no `any`. Explicit C# types. MediatR + FluentValidation, a validator on every endpoint, no logic in endpoints.
Every endpoint `.RequireAuthorization("<Policy>")`; no new anonymous endpoint. `CatalogOwnershipGuard` (404 for another
user, admin passes) with an integration test per endpoint; a suspended owner gets 403. Hangfire job conventions
(`architecture.md` "Hangfire Job Conventions", one log line per run). Never log PII, presigned URLs or credentials.
Tests ship with every change; build and test after each phase.

---

## P1. Delete commands (DL1, DL2, DL4–DL6, DL8)

1. Domain: `Track.Delete(DateTime now)` (sets `DeletedAt`, `UpdatedAt`; idempotent) and `Release.Delete(DateTime now)`
   (the handler deletes the release's tracks with the same `now`). Unit tests.
2. Routes in `CreatorCatalogEndpoints`, `CreatorAndAbove`:
   - `DELETE /api/v1/creator/tracks/{id:guid}` → `DeleteTrackCommand`;
   - `DELETE /api/v1/creator/releases/{id:guid}` → `DeleteReleaseCommand`.
3. Handlers: `CatalogOwnershipGuard.LoadOwnedTrackAsync` / `LoadOwnedReleaseAsync` (404), `EnsureNotSuspended` (403),
   DL2 check (skip for admin), delete, `SaveChangesAsync`, then DL6 effects (cache keys for the item, its release,
   creator, genres, charts; chart rebuild per affected track; sitemap regeneration for tracks, releases, creators,
   genres, charts). `IAuditableCommand` (DL8). Return 204. Deleting an already-deleted item: 404 (the filter hides it).
4. Public reads (DL5): where the 410-for-takedown check runs (SEO payloads, `GetPublicTrackHandler`, release/embed
   reads), add "soft-deleted with this slug" (`IgnoreQueryFilters()` + `DeletedAt != null`; add an approved-usages row in
   `architecture.md`) → `GoneException` with the deleted-by-creator message.
5. **Remove the D14 P3 test row** through the new command in the Testing-free local run is not possible from CI; instead
   add nothing to code. At the end of the run, start the app, sign in as the demo creator and delete release
   `9107e63d-…` through the new UI (P4), then record it in the report.

**Tests (integration):** owner deletes a draft track; owner deletes a published track (public page → 410, chart
rebuild enqueued, caches gone, sitemap regeneration enqueued, storage quota usage drops); release delete deletes all its
tracks; **another creator gets 404** on both routes; listener 403 (policy); suspended owner 403; admin succeeds on any;
DL2 refusals (taken down, open report, unresolved flag) and admin bypass; plays, aggregates, snapshot entries and AI
scans still exist after delete; slug of a deleted track can't be reused (create with the same title gets a different
slug); audit rows written.

**Help:** covered in P4.
**Benchmark:** SoundCloud lets artists delete a track from its menu; deletion can't be undone by the artist, and its
stats stay in Insights under "Deleted or disabled track". SynthCrate matches the creator side and keeps the history the
same way; the admin-only 30-day restore is a B2B back-office convention (a recoverable trash).

## P2. Storage purge after the restore window (DL3)

1. `CatalogDeleteOptions` (`RestoreDays` = 30), section `CatalogDelete`.
2. `Track.PurgeStorage(DateTime now)` clears `OriginalObjectKey`, `OriginalContentType`, `OriginalBytes`,
   `RenditionBytes`, `PreviewBytes`; `Release.PurgeCover(DateTime now)` clears `CoverObjectKey` (only if D18 merged;
   otherwise skip covers and record it).
3. `DeletedCatalogPurgeJob` (daily, recurring, registered like the other Hangfire jobs): reads deleted tracks/releases
   older than the window with a key still set (`IgnoreQueryFilters()`, approved-usages row), deletes each object
   (`IAudioStorage.DeleteAsync` for audio; `IR2Service.DeleteAsync` for covers), then clears the keys and saves, per
   item, so a failure leaves the rest consistent. A missing object counts as deleted. One summary log line per run
   (items, objects deleted, failures), one Warning per failure, no keys or URLs in logs.
4. `StoredObjectReferenceReader`: no change needed (cleared keys stop protecting; objects are already gone). Confirm in
   a test that a purged track's key is no longer referenced.

**Tests:** job deletes only items past the window; skips items inside it; idempotent on a second run; continues after
one object fails; restore after purge → 409 (P3).

**Help:** covered in P4 (the 30-day note is for admins).
**Benchmark:** audio cost risk area: deleted originals stop costing storage after 30 days instead of staying forever.

## P3. Admin "Recently deleted" and restore (DL7, DL8)

1. `GET /api/v1/platform/catalog/deleted?page=` (`AdminOnly`): tracks and releases deleted within the window, newest
   first: title, creator name, type, deleted at, days left, whether storage is purged. `IgnoreQueryFilters()` with an
   explicit admin policy (approved-usages row).
2. `POST /api/v1/platform/catalog/tracks/{id:guid}/restore`, `.../releases/{id:guid}/restore` (`AdminOnly`):
   `Track.RestoreDeleted(now)` / `Release.RestoreDeleted(now)` clear `DeletedAt`; a release restores its tracks deleted
   at the same instant; 409 after the purge; DL6 effects; audited.
3. Frontend: an admin page `/platform/recently-deleted` (sidebar entry next to the moderation pages) with a table,
   loading/empty ("Nothing was deleted in the last 30 days.")/error states, and a "Restore" button with a confirm
   dialog. RTK Query endpoints in the platform or moderation API slice.

**Tests:** 404 for a non-deleted id; listener/creator 403; restore brings the public page back (200) and re-enqueues
the chart rebuild; release restore doesn't restore a track deleted separately earlier; Vitest for the page states;
Playwright (admin, API mocked with `page.route`): restore flow.

**Help (definition of done):**
- New article `admin-recently-deleted` (roles admin, route `/platform/recently-deleted`): what's listed, the 30-day
  window, restore, and that audio and covers are removed after 30 days so later restores aren't possible.
- `user-manual/index.html`: matching `<section id="admin-recently-deleted">` and nav entry.
- Tour `adminTour.ts`: add a step targeting the new sidebar entry (`data-tour="admin-recently-deleted-nav"`): "Tracks and
  releases creators deleted in the last 30 days. Restore one here if it was deleted by mistake."

**Benchmark:** B2B back-office standard: a recoverable trash with a fixed retention window and an audit trail.

## P4. Creator UI

1. `CreatorTrackPage`: a "Delete track" button in a danger zone at the bottom (hidden when the server would refuse:
   suspended, taken down, or a `deleteBlockedReason` field the track response gains from DL2; show the reason instead).
   `AlertDialog`: title "Delete this track?"; body for a draft: "It will be removed from your catalog. This can't be
   undone."; for a published track: "It will disappear from its public page, your profile, charts and search results.
   Its plays stay in SynthCrate's records. This can't be undone." Buttons "Cancel" / "Delete track" (destructive). After
   success: toast "Track deleted." and navigate to `/creator/tracks`.
2. `CreatorCatalogPage` release card: "Delete release" in the card's menu with an `AlertDialog` stating the number of
   tracks ("This deletes the release and its 3 tracks…") and the same published wording when any track is published.
3. RTK Query mutations in `tracksApi` (`deleteTrack`, `deleteRelease`) invalidating `MyCatalog`, the track/release and
   `Quota`.
4. Tests: Vitest for both dialogs (draft vs published wording, cancel, success navigation, refusal message, hidden for
   suspended); Playwright (API mocked): delete a draft track; delete a release.

**Help (definition of done):**
- New article `creator-delete-track-or-release` (roles `CREATORS`, route `/creator/tracks`, title "Delete a track or a
  release", keywords `delete`, `remove`, `take down my track`, `trash`): steps for a track and a release; warnings: it
  can't be undone by you; published work disappears from public pages, charts and search; plays stay in our records;
  your storage allowance frees up at once; items under review or removed by moderation can't be deleted; related
  `creator-upload-limits`, `creator-moderation-notices-and-appeals`.
- `creator-your-public-pages`: tip "A deleted track's link tells visitors it was deleted."
- `user-manual/index.html`: `<section id="creator-delete-track-or-release">` with nav entry, and the tip.
- Tour: no new creator step (the action sits on pages the "Your tracks" step already covers).

**Benchmark:** as P1.

## P5. Remove the D14 P3 test row (F10)
With the app running locally, sign in as the demo creator and delete release "D14 P3 smoke test release 2026-12-01"
through the new UI. Confirm the creator's catalog no longer lists it. Record the result (titles and ids only). If the
local DB doesn't have it, record that.

## P6. Records
Decisions Log rows: PD31 ("Phi (decision form, 2026-12-01 12:13)"), DL1–DL9 ("Desktop spec, D19; built by Claude
Code"), any decision taken on the way. Approved-usages rows for each new `IgnoreQueryFilters()`. Feature Module Map
(Catalog row: delete routes; new admin catalog routes and page; the purge job under Hangfire jobs). Copy this prompt to
`docs/claude/overnight-prompt-catalog-delete-2026-12-01.md`.

---

## 5. Do not build blind (specified, not built)
- A creator-side trash or self-restore.
- Bulk delete.
- Hard deletion of rows or personal data (that's account deletion / retention policy, Legal).
- Insights pages showing deleted items.

## 6. Close
1. Self-check:
   - [ ] Build, unit, integration, `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both
         projects: all green.
   - [ ] Each new endpoint: policy, validator, 404 test for another user (creator routes) or 403 for non-admins.
   - [ ] Every new `IgnoreQueryFilters()` has an approved-usages row.
   - [ ] No play, aggregate, snapshot, AI scan, provenance or moderation row is deleted by any code path.
   - [ ] The purge job never deletes an object of an item inside the window (test).
   - [ ] No PII, keys or URLs in new log lines; no do-not-touch drift.
   - [ ] Help: `creator-delete-track-or-release` (new), `admin-recently-deleted` (new), `creator-your-public-pages`,
         user manual, admin tour step.
2. Commits (scope = feature folder), for example:
   - `feat(catalog): let creators and admins delete tracks and releases`
   - `feat(catalog): purge deleted audio and covers after 30 days`
   - `feat(moderation): recently deleted list and restore for admins`
   - `feat(tracks): delete buttons and confirmations for creators`
   - `docs(catalog): record the delete flow`
3. Run report `docs/claude/run-report-catalog-delete-2026-12-01.md`.
4. GitHub per the header.
5. Refresh `claude-shared\handoffs\handoff-2026-11-30.md` (new block, real time); append `claude-shared\log.md`; write
   `claude-shared\handoffs\code-report-catalog-delete-2026-12-01.md` with a README row for Desktop; give Phi a short
   report to paste to Desktop.
