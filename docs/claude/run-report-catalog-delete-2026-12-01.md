# Run report: track and release delete flow (D19, 2026-12-01)

Prompt: `docs/claude/overnight-prompt-catalog-delete-2026-12-01.md` (Desktop's D19, PD31). Run by Claude Code on
2026-12-01, autonomously, second of D18 → D19 → D20. Branch `feat/catalog-delete` from `main` `353edcb` (D17's merge).
**D18 is not on `main`** (it's committed locally, waiting for the GitHub go-ahead), so this branch was cut from `main`
as the prompt says, and the second of the two to merge will resolve conflicts (see Open items). **GitHub: none.** No
go-ahead for D18–D20 in the paste or on the form: committed locally, not pushed, no PR, **waiting for Phi's go-ahead**.

**Update (D22, 2026-12-01):** with Phi's go-ahead (PD36) this branch merged `main` (D18) and resolved the conflicts
(`CatalogChangeEffects` kept), gained the release-cover purge (DL3b) and a semantic-conflict fix, and PR #40 merged on
8/8 green, merge commit `12acbb0` (`run-report-merge-d18-d20-2026-12-01.md`).

**Result:** creators and admins can delete a draft or published track, or a whole release with its tracks, in one
confirmed action. Published work leaves every public page, chart and search result at once, its URL answers 410
"deleted by its creator", and its history (plays, charts, scans, provenance, moderation, audit) stays. Creators can't
delete while moderation is open. The audio is purged after a 30-day window, and admins get "Recently deleted" with a
restore. The D14 P3 test release is gone.

## Checklist

- [x] 0.1 Live state: tree clean; `main` = `origin/main` = `353edcb` (the newest merge in the handoff is D17's; D18 is
      local); no open PRs
- [x] 0.2 Branch `feat/catalog-delete` from up-to-date `main`
- [x] 0.3 Baseline: the same commit as D18's baseline, run at the start of D18 (build 0 warnings; unit 1924; integration
      372; format clean; tsc; lint 0 errors / 7 warnings; Vitest 1456; Playwright 176). Not rerun: identical tree.
- [x] P1 Delete commands (DL1, DL2, DL4–DL6, DL8): `c4e5a36`
- [x] P2 Storage purge after the window (DL3): `012c44f`
- [x] P3 Admin "Recently deleted" and restore (DL7, DL8): `c83f2c5`
- [x] P4 Creator UI: `e1bc469`
- [x] P5 D14 P3 test row removed through the UI (below)
- [x] P6 Records: Decisions Log, Module Map, approved usages, Hangfire table, prompt copy, this report
- [x] Close: self-check; handoff, code report, `claude-shared\log.md` (outside the repo)

## What was built

**P1.** `Track.Delete` / `Release.Delete`, both idempotent. `DELETE /api/v1/creator/tracks/{id}` and
`DELETE /api/v1/creator/releases/{id}`, both `CreatorAndAbove`, 204, with a validator. Each handler goes through
`CatalogOwnershipGuard` (404 for others, admin passes), then `EnsureNotSuspended` (403), then the DL2 check
(`CatalogDeleteRules`, 409, skipped for admins). It collects the affected pages, deletes (a release takes its tracks
with it, at one instant), saves, then applies the effects (cache keys, a chart rebuild per track, sitemap types). The
deletes are audited.

Moderation's `ModerationPropagation` became `Application/Catalog/CatalogChangeEffects` (`CollectAsync`, `ApplyAsync`,
`PropagateAsync`). `ModerationPropagation` is now a one-line subclass, so its handlers and tests didn't change.

Public 410 with "This track/release was deleted by its creator." in the SEO builder (track, release; the release page
and the embed go through it) and in `GetPublicTrackHandler`, each with an approved-usages row. `CreatorTrackResponse`
and `CreatorReleaseResponse` gain `DeleteBlockedReason`.

**P2.** `CatalogDeleteOptions` (`CatalogDelete:RestoreDays` = 30). `Track.PurgeStorage(now)` clears the original key,
type and sizes and sets `StoragePurgedAt` (migration `AddTrackStoragePurgedAt`: one nullable `datetime(6)` column on
`tracks`, additive). `DeletedCatalogPurgeJob` runs daily at 04:30 UTC, one track at a time, with a summary line and a
Warning per failure, and no keys in logs.

**P3.** `GET /api/v1/platform/catalog/deleted` and `POST /api/v1/platform/catalog/{tracks|releases}/{id}/restore`, all
in `CatalogEndpoints`' `AdminOnly` group. The frontend page `/platform/recently-deleted` has a sidebar entry and an
admin tour step.

**P4.** `CatalogDeleteControls`: `TrackDeleteSection` (the danger zone on the track page) and `ReleaseDeleteButton`
(the release card in My Tracks). The public track and release pages tell "deleted" from "taken down".

## P5. D14 P3 test row (F10)

The app ran locally on this branch (the API applied `AddTrackStoragePurgedAt` to the local `synthcrate_dev`), signed in
as the demo creator through dev auto sign-in. I deleted the release **"D14 P3 smoke test release 2026-12-01"**
(`9107e63d-d5de-414d-a2c9-c82feb25e69f`) through "Delete release" on My Tracks. The dialog read "This deletes the
release and its 1 track. This can't be undone." The catalog no longer lists it, and the toast said "Release deleted.".
The admin list (`/platform/catalog/deleted`) shows it as a Release with 1 track (the D14 P3 track
`0b9a42c3-772d-4be6-afdc-04c3e09ed09c`) and 30 days left. Its original was already deleted from storage in D15, so the
purge job will find nothing to delete in 30 days, which counts as deleted.

Also noticed, not touched: the demo creator still has a release "EF10 check release" with a track "EF10 check track"
(an earlier smoke test). It's out of this prompt's scope; it can now be deleted through the same UI if wanted.

## Tests

| Suite | Baseline | Final | New |
|---|---|---|---|
| Unit | 1924 | 1929 | 5: `Track.Delete` idempotent, restore keeps the status, `PurgeStorage` clears keys and sizes, release delete and restore, validators |
| Integration | 372 | 393 | 21: owner deletes a draft (audit `previousStatus`, a second delete is 404); owner deletes a published track (public track page and SEO payload 410, caches dropped, chart rebuild and sitemap regeneration enqueued, storage quota drops by the original's size, plays, aggregates, chart entries and AI scans still there, key still on the row); a release delete takes all its tracks at the same instant (page 410, audit `trackCount`); **another creator 404** on both routes; listener 403; suspended owner 403; DL2 (taken down, open report, unresolved flag, report on the release) → 409 for the creator with `DeleteBlockedReason` on the owner's read, admin deletes; admin on any creator's track; the slug stays reserved. Purge job: only past the window, a second run is a no-op, continues after one failure, a purged key is no longer referenced. Restore: the list contents and grouping, restore brings the page back and rebuilds charts, a release restore leaves an earlier-deleted track alone, 409 after the purge, 409 for a track whose release is deleted, 404 for a non-deleted item, 403 for creators and listeners |
| Vitest | 1456 | 1469 | Recently deleted page (5: loading, list, empty, error and retry, restore confirm and cancel, refusal), delete controls (7: draft/published wording, cancel, success navigation, server refusal, blocked reason, release track count and wording), deleted 410 page (1) |
| Playwright (both projects) | 176 | 182 | delete a draft track, delete a release, admin restores a release |

Also: build 0 warnings / 0 errors; `dotnet format --verify-no-changes` clean; `tsc -b` clean; lint 0 errors, 7 warnings
(the same 7 as the baseline).

## Self-check (§6)

- [x] All suites green (above).
- [x] Each new endpoint: policy and validator; the creator routes have a 404 test for another user, and the admin
      routes a 403 test for creators and listeners.
- [x] Every new `IgnoreQueryFilters()` has an approved-usages row (SEO ×2, public track read, purge job, restore list and
      commands); the count note is corrected (39 on `main` → 50).
- [x] No play, aggregate, snapshot, AI scan, provenance or moderation row is deleted by any code path (integration test
      on the published-track delete; the flow only sets `DeletedAt` and clears the original's key after the window).
- [x] The purge job never deletes an object of an item inside the window (test).
- [x] New log lines carry ids and counts only. No do-not-touch drift: moderation takedown, hide and restore behaviour
      and messages are unchanged (`ModerationPropagation` keeps its type and effects, its tests pass unchanged);
      account deletion, buckets, CORS, `.env`, CD and the dormant modules are untouched; no hard deletes.
- [x] Help: `creator-delete-track-or-release` (new), `admin-recently-deleted` (new), `creator-your-public-pages` (tip),
      the user manual (two sections, nav entries, tip), the admin tour step.

## Deviations

1. **Baseline not rerun**: it is the commit D18's baseline ran on, an hour earlier, with an identical tree.
2. **Covers are not purged** (DL3): `Release.CoverObjectKey` has no writer on `main`. When D18 and D19 are both
   merged, add `Release.PurgeCover` and a cover branch in the purge job (`IR2Service.DeleteAsync`), and protect the
   restore (409 after the cover purge).
3. **A track whose release is deleted can't be restored alone** (409, "Restore the release instead"). The spec didn't
   cover it; restoring it would bring back a track nobody can see.
4. **The list groups a track deleted with its release under the release** (same instant). Otherwise one release
   delete would list N + 1 rows that all restore the same thing.
5. **"Delete release" is a button in the card header**, not a menu item (the card has no menu).
6. **Suspended creators still see the delete buttons** and get the server's 403 (consistent with D18).
7. **The domain's restore and purge methods and the migration went into P1's commit** (they live with `Delete` on the
   entities); P2 and P3 use them.

## Findings (flagged, not fixed)

1. **The DL2 check on the release list runs one set of queries per release on the page** (at most 100 per page). That's
   fine at today's sizes; a single grouped query would be better before catalogs grow.
2. **D18 and D19 each extracted moderation's "affected pages" collector** on their own branches (`CatalogCacheInvalidation`
   in D18, `CatalogChangeEffects` in D19). The second merge should keep `CatalogChangeEffects`, have D18's cover
   handlers call `CollectAsync` + `cache.RemoveAsync` (no chart or sitemap work), and drop the duplicate.
3. **Creators can't see what they deleted** (no creator-side trash, as specified); support restores through admins.
4. Open from the spec: deleted items in future analytics/insights pages (none exist today).

## Open items (for Phi)

1. **Done in D22 (PR #40, `12acbb0`), covers purge included.** ~~**GitHub**: push `feat/catalog-delete`,
   PR, merge on green, only with Phi's go-ahead.~~ Expected conflicts with D18
   (`feat/release-covers-cropper`): `CreatorCatalogEndpoints`, `ModerationServices.cs` (both rewrote the propagation),
   `CreatorCatalogResponses.cs`, `CreatorCatalogQueries.cs`, `CatalogSlugs.cs` mapping, `tracksApi.ts`, `tracks.types.ts`,
   `CreatorCatalogPage.tsx`, `architecture.md` (count note, rows, Module Map), `helpContent.ts`, the user manual,
   `adminTour`/`creatorTour`. Mechanical except finding 2.
2. Migration `AddTrackStoragePurgedAt` runs on deploy (CD is off).

## Help surfaces

- `frontend/src/features/help/helpContent.ts`: new `creator-delete-track-or-release`, new `admin-recently-deleted`;
  `creator-your-public-pages` tip.
- `frontend/public/user-manual/index.html`: `#creator-delete-track-or-release` and `#admin-recently-deleted` with nav
  entries; the tip.
- `frontend/src/features/help/tours/adminTour.ts`: step for `admin-recently-deleted-nav`. No creator tour change.

## Verify locally

```bash
git log --oneline main..feat/catalog-delete
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
cd frontend && corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm exec vitest run
PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test
# By hand: start the app (dev auto sign-in as the demo creator) → My Tracks → Delete release / open a track → Delete
# track; switch to Admin → Recently deleted → Restore. /track/<slug> of a deleted track answers "This track was deleted".
```
