# Run report: release cover art + interactive cropper (D18, 2026-12-01)

Prompt: `docs/claude/overnight-prompt-release-covers-cropper-2026-12-01.md` (Desktop's D18; PD33, PD35). Run by Claude
Code on 2026-12-01, autonomously, right after D17, as the first of D18 → D19 → D20. Branch `feat/release-covers-cropper`
from `main` `353edcb` (the D17 merge commit). **GitHub: none.** The paste that started this run ("Run D18, D19 and D20
in order") gives no GitHub go-ahead, and PD30 covered D16's branch only, so everything is committed locally, not
pushed, no PR: **waiting for Phi's go-ahead**.

**Update (D22, 2026-12-01):** pushed with Phi's go-ahead (PD36); PR #39 merged on 8/8 green, merge commit `2f88619`.
D19 then merged `main` and resolved the conflicts (`run-report-merge-d18-d20-2026-12-01.md`).

**Result:** a release owner (or an admin) can set and remove a square cover through D16's pipeline, now shared. Covers
show on the release, track and creator pages, on every track row (charts, home, `/discover`, genre pages, the creator's
lists), in the embed card, and as og:image and JSON-LD image. A hidden release never exposes its cover. Profile
photos, headers and covers all go through a new keyboard-accessible crop dialog (`react-easy-crop` 6.2.5, lazy-loaded).
Images got their own rate limits, so they no longer use up the audio upload allowance.

## Checklist

- [x] 0.1 Live state: tree clean; `main` = `origin/main` = `353edcb` (D17 merged PR 38); `ProfileImageCommands.cs` on
      `main`; no open PRs
- [x] 0.2 Branch `feat/release-covers-cropper` from up-to-date `main`
- [x] 0.3 Baseline green: build 0 warnings; unit 1924; integration 372; format clean; `tsc -b`; lint 0 errors / 7
      warnings; Vitest 1456; Playwright 176 (both projects, `PLAYWRIGHT_PORT=5098`). D19 and D20 start from the same
      commit, so this baseline is theirs too.
- [x] P1 Shared image pipeline and image rate limits (CV2, CV5): `8f12471`
- [x] P2 Release cover backend (CV1, CV3, CV4, CV7, CV8): `186b145`
- [x] P3 Covers in public payloads, SEO and embeds (CV6): `4b5d58e`
- [x] P4 Covers in the public UI: `b96a529`
- [x] P5 Owner cover editor and the crop dialog (PD35, CV4, CV9): `feat(images)` commit
- [x] P6 Records: Decisions Log, Module Map, approved usages, `backend.md`, `frontend.md`, prompt copy, this report
- [x] Close: self-check below; handoff, code report, `claude-shared\log.md` (outside the repo)

## What was built

**P1 (CV2, CV5).** `ImageSniffer` moved to `Application/Common/Images`. D16's completion steps are now
`PublicImageUpload.VerifyAndPromoteAsync`: HEAD → empty or too big → sniff → declared extension → EXIF → copy → delete
staging. Every refusal deletes the staging object and answers 422. The file also has `DeleteIfUnderPrefixAsync` (the
CP5 rule, for both URLs and bare keys) and `ImageUploadMessages`. The profile image handlers use it. Their routes,
shapes and messages are unchanged, except that the EXIF message now says "upload button" instead of "photo button".
New per-user policies, configurable under `RateLimits:`: `image-presign` (30/hour) and `image-complete` (60/hour). The
profile image routes moved to them; audio keeps `upload-presign`/`upload-complete`.

**P2.** `Release.SetCover(key, now)`. `Application/Catalog/Covers` (`ReleaseCoverCommands`, `ReleaseCoverKeys`,
`ReleaseCoverOptions` with `ReleaseCovers:MaxBytes` = 10 MiB) and the routes
`POST /api/v1/creator/releases/{id}/cover/upload` (`image-presign`), `/complete` (`image-complete`) and
`DELETE .../cover` (`image-complete`). All three are `CreatorAndAbove` with a validator; the upload id must match
`^[0-9a-f]{32}\.(jpg|png|webp)$`. Each handler loads through `CatalogOwnershipGuard.LoadOwnedReleaseAsync` (404 for
another user, admin passes), then `EnsureNotSuspended` (403). Complete runs the shared pipeline, stores the key,
deletes the replaced object only under `images/releases/{releaseId:N}/`, and drops the cached pages. Covers are
audited as `release.cover.set` / `release.cover.removed` with `{ hadCover }`. `CreatorReleaseResponse.CoverUrl`.
`StoredObjectReferenceReader` source 14 = `Release.CoverObjectKey` (soft-deleted rows count), in the same commit as
the first writer. Moderation's "which pages does this touch" became `Application/Catalog/CatalogCacheInvalidation`,
which moderation and covers both call.

**P3.** `CoverUrl` on `PublicReleaseResponse`, `PublicCreatorReleaseResponse`, `PublicTrackResponse` (the release's
cover) and `ChartTrackResponse`. The key is projected in the chart query and the creator's release list, and comes
through an `Include(Release)` for mapped rows, so there's no N+1. It's null unless
`CatalogVisibility.IsPubliclyVisible(release, artist)`. SEO: the release passes its cover to JSON-LD `image` and
og:image; the track passes its release's cover when the release is visible. The embed card shows a 96 px thumbnail
when og:image isn't the site default.

**P4.** `shared/components/CoverArt` (`sm` 40 / `md` 96 / `lg` up to 320 px, `Disc3` placeholder, explicit size, lazy
in rows, `alt=""` beside a title). It's on the release page (`lg`, above the title below 800 px and beside it from
800), the track page (`md`, linking to the release), the creator page (releases `md`, tracks `sm`), and chart, home,
`/discover` and genre rows (`sm`).

**P5.** `react-easy-crop` 6.2.5 (MIT; peer `react >=16.4.0`; one dependency, `normalize-wheel` 1.0.1, BSD-3-Clause),
pinned exactly. `shared/components/ImageCropDialog` (lazy, "Loading editor…"):

- `Cropper` with the given aspect, and a round mask for photos (the output stays square)
- zoom 1–3 on a labelled native range input
- in the "Crop area" group, the arrow keys move the image 10 px (50 with Shift), and + and - zoom
- four visible nudge buttons
- Reset, Cancel and "Use this crop"
- the instructions are tied to the group with `aria-describedby`
- a full-screen sheet below `sm`
- a too-small source shows the refusal and keeps "Use this crop" disabled

`shared/utils/prepareImage` (renamed from `prepareProfileImage`): `checkImageFile` runs before the dialog, then
`prepareImage(file, { area, output, minSourcePx })` crops, scales down and re-encodes to JPEG. `ProfileImageEditor`
opens the dialog after a file is picked: aspect 1 with a round mask for photos, aspect 4 for headers.
`ReleaseCoverEditor` on each release card of `CreatorCatalogPage`: the current cover or "No cover yet"; "Upload
cover" → dialog (aspect 1, 640 px floor) → prepare (≤ 3000×3000) → start → PUT with progress and Cancel → complete →
toast; Remove with "Remove this cover? The release will show a placeholder." `tracksApi` gains three mutations that
invalidate `MyCatalog`.

## Tests

| Suite | Baseline | Final | New |
|---|---|---|---|
| Unit | 1924 | 1950 | 26: cover keys and prefix rule (bare keys, other release, external URL, empty), cover URLs, validators (incl. path-traversal ids), `SetCover`, reference reader source 14 (live and soft-deleted), chart rows carry the release cover |
| Integration | 372 | 400 | 28: cover happy path (key, response URL, staging gone, audit `hadCover:false`, cache keys dropped), start presigns an ids-only key with the 10 MB cap, other types refused, nothing uploaded, each refusal (too big, wrong type, extension mismatch, EXIF) deletes staging and leaves the column, invalid ids, replace deletes the old owned object and audits `hadCover:true`, a foreign key is left alone, remove + no-op remove audited, **another creator 404** on all three, listener 403 / anonymous 401, suspended owner 403, admin on a suspended creator's release, the owner's catalog carries `CoverUrl`, route rate-limit policies (covers and profile images), reference reader under the real filters; public payloads: every surface with a cover, none without (site image in SEO, no `<img>` in the embed), a draft release's cover never on its track, creator page or `/discover`, and a cover set through the API replaces the cached SEO payloads on the next read (real distributed cache) |
| Vitest | 1456 | 1486 | CoverArt (4), public pages with covers (5), ImageCropDialog with react-easy-crop rendered for real (7: structure, centered default area, arrow keys and Shift and nudge buttons move the area, slider and + zoom and Reset, Cancel returns nothing, too-small refusal, data-URL preview), `prepareImage` maths with an explicit area (5), ReleaseCoverEditor (7), profile editor through the dialog (2 new, 2 updated) |
| Playwright (both projects) | 176 | 182 | release page at 320/799/800 (header direction, square cover, no sideways scroll) and covers in the ten-width overflow pass; a creator adds a cover through the real crop dialog (keyboard zoom and move, JPEG PUT, cover on the card); axe on the open dialog; the profile photo spec goes through the dialog |

Also: build 0 warnings / 0 errors; `dotnet format --verify-no-changes` clean; `tsc -b` clean; lint 0 errors, 7
warnings (the same 7 as the baseline).

## Self-check (§6)

- [x] All suites green (above).
- [x] Every new endpoint has a policy, a validator and a 404 integration test for another user.
- [x] `StoredObjectReferenceReader` reads `Release.CoverObjectKey` (with the soft-delete case, unit and integration) in
      `186b145`, the commit with the first cover writer.
- [x] No public payload exposes a cover of a release that isn't publicly visible (integration test with a draft release).
- [x] `git grep -n "images/releases" -- 'SynthCrate.*/*.cs'` shows the key root only in `ReleaseCoverKeys` (plus two
      comments, in `Release.cs` and the reader).
- [x] `react-easy-crop` is the only new dependency, pinned `6.2.5`; the Vite build puts it in `ImageCropDialog-*.js`
      (28.8 kB) and not in the entry chunk (`index-*.js` has no `reactEasyCrop`).
- [x] New log lines: cover set (release id, size, format) and refusal (release id, reason code). No PII, URL, key or
      presigned URL. No do-not-touch drift: D16's routes and shapes, `Track`, release statuses and publish rules,
      `/files/presign`, the audio limit values, buckets, CORS, `.env`, CD and the dormant modules are untouched; no
      server-side image package.
- [x] Help: `creator-release-cover` (new), `creator-profile`, `creator-your-public-pages`, `creator-page`,
      `listener-charts`, the user manual (new section and nav entry, and the matching edits), and the tour step "Your
      tracks".

## Deviations

1. **`VerifyAndPromoteAsync` takes a refusal callback** instead of the spec's `ILogger logger, string subject`. That
   way each caller logs with its own structured properties (artist id + kind, or release id), not a subject string.
2. **New contracts** `StartReleaseCoverUploadRequest/Response` and `CompleteReleaseCoverUploadRequest` instead of
   renaming D16's types (the spec allowed either).
3. **The track page's "linking to the release when visible"**: a public track's release is always public (the
   visibility rule), so the cover always links.
4. **Taken-down releases**: `UpdateRelease` has no taken-down refusal, so the owner may still change or remove the
   cover (recorded, as asked).
5. **The cover editor isn't hidden for a suspended creator**: the card's other write controls aren't either, so the
   server's 403 message shows (recorded in the Decisions Log).
6. **Keyboard**: a single tab stop on the labelled "Crop area" group. react-easy-crop's own frame is taken out of the
   tab order, because a label on its role-less div failed axe (`aria-prohibited-attr`). The arrows move the image, as
   the library's own handler does.
7. **The crop dialog previews the file as a data URL (FileReader)**, not an object URL. The app runs in StrictMode,
   where an effect that revokes an object URL runs twice and would leave the cropper pointing at a revoked address.
   The ESLint rule `react-hooks/set-state-in-effect` also refuses a synchronous `setState` in the effect.
8. **`architecture.md`'s `IgnoreQueryFilters()` count** said 34, but `main` had 39 before this run (later runs added
   rows without updating it). It now says 40, with the command to recount.
9. **Sitemap**: no regeneration on a cover change, because the sitemaps carry no image entries (checked; image
   sitemaps stay out of scope).

## Findings (flagged, not fixed)

1. **The two image editors are near-copies** (`ProfileImageEditor`, `ReleaseCoverEditor`: phases, start → PUT →
   complete, remove confirm). A shared hook (`useImageUpload`) would remove about 80 lines. It wasn't done here to keep
   D16's tested component stable.
2. **Suspended creators see write controls** across `CreatorCatalogPage` (Add track, Upload cover) and get a 403 when
   they use them. Hiding them, or showing a read-only banner as other pages do, would match back-office practice.
3. **Bandcamp/Juno list layouts were not re-checked on the web** this run. The sizes follow the spec's Beatport and
   distributor figures (rows 40 px here; Beatport uses larger thumbnails on chart pages).
4. **The entry bundle is 1.5 MB** (pre-existing; the Vite build warns). Not caused by this run, since the crop dialog
   is split out, but worth a route-level split later.

## Open items (for Phi)

1. **Done in D22 (PR #39, `2f88619`).** ~~**GitHub**: push `feat/release-covers-cropper`, open the PR and merge on
   green, only with Phi's go-ahead.~~ D19 and
   D20 branch from `main` without D18, so the second of these to merge will need conflict resolution (expected:
   `CreatorCatalogEndpoints`, `ModerationServices` / the shared invalidation helper, `architecture.md`, Help files).
2. Cover content rules (no URLs or third-party logos on art) remain a moderation and Legal policy; covers are
   reportable through the existing `Release` target.

## Help surfaces

- `frontend/src/features/help/helpContent.ts`: new `creator-release-cover`; `creator-profile` (crop step);
  `creator-your-public-pages` (link previews show the release cover); `creator-page` (summary, step 2);
  `listener-charts` (row contents).
- `frontend/public/user-manual/index.html`: new `#creator-release-cover` section and nav entry; the matching edits in
  `#creator-profile`, `#creator-your-public-pages`, `#creator-page` and `#listener-charts`.
- `frontend/src/features/help/tours/creatorTour.ts`: "Your tracks" step body.

## Verify locally

```bash
git log --oneline main..feat/release-covers-cropper
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
cd frontend && corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm exec vitest run
PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test
corepack pnpm exec vite build && grep -l reactEasyCrop dist/assets/*.js    # only ImageCropDialog-*.js
git grep -n "images/releases" -- 'SynthCrate.*/*.cs'
# By hand (app running, dev sign-in as the demo creator): My Tracks → Upload cover → frame → Use this crop; then the
# release, track and creator pages and /discover show it. Uploads go to synthcrate-dev-public (CF3 CORS allows PUT).
```
