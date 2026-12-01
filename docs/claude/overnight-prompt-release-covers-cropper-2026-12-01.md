# Overnight master prompt: release cover art + interactive cropper (PD33, PD35, D18, 2026-12-01)

**Requester:** Phi · **Origin:** decisions PD33 ("Spec it now, reusing the D16 pipeline") and PD35 ("Add
`react-easy-crop` (MIT)"), form 2026-12-01 12:13, recorded in `claude-shared\handoffs\desktop-decisions-2026-11-30.md`.
Gaps first flagged in `code-report-creator-profile-editor-2026-12-01.md` §4 and the D16 run report. Facts read by
Desktop from branch `feat/creator-profile-editor` at `6ac0f01` on 2026-12-01 around 12:15 (D17 merges it into `main`).
· **Mode:** fully autonomous, no user present. Never stop to ask. A STOP skips that phase and anything depending on it;
record why and continue.
**Assumed (decided, don't reopen):** global catalog + ownership guards (2026-11-24); non-tenant `DeletedAt` filter
(2026-11-27); a suspended creator can't write or upload (2026-11-27); D11c upload flow; D16's image pipeline (CP1–CP13);
PD34: no server-side re-encoding package.
**GitHub (README rule 10):** branch + PR, merged only on green required checks, and **only if Phi has given the
go-ahead for this run** (in the paste that starts it, or on the form). Without it: commit locally, don't push, and
record "waiting for Phi's go-ahead". No direct push to `main`, no force-push, no `--admin`. Never write a closing
keyword followed by `#<number>` in a commit message or PR body.

**Purpose.** Releases have no artwork: `Release.CoverObjectKey` exists and nothing writes it, so release pages, track
pages, charts and link previews show no cover. This run lets the owner (or an admin) set and remove a release cover
through D16's upload pipeline, shows covers wherever a release or track is listed, and uses them for link previews and
JSON-LD. It also replaces D16's fixed center crop with an interactive crop dialog (`react-easy-crop`) for the profile
photo, header image and cover.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git status --short                                           # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main  # equal: the D17 merge commit named in the newest block of
                                                             # claude-shared\handoffs\handoff-2026-11-30.md (D17 merged
                                                             # feat/creator-profile-editor). If D17 hasn't merged: STOP
                                                             # the run (this prompt builds on D16's code).
git log --oneline -1 -- SynthCrate.Application/Artists/Images/ProfileImageCommands.cs   # present on main
gh pr list --state open --json number                        # []
```
A dirty tree gets `chore: checkpoint before release-covers-cropper` (never a stash).

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/release-covers-cropper` (resume the branch if it
exists, from the first unchecked phase in the run report).

### 0.3 Baseline
Build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects
(`PLAYWRIGHT_PORT=5098`). Red → record and STOP the run.

### 0.4 Run report
`docs/claude/run-report-release-covers-cropper-2026-12-01.md`: checklist P1–P6 + Close.

---

## 1. Facts (from `6ac0f01`; re-read each file on `main` before editing it)

| # | Fact | Where |
|---|---|---|
| F1 | `Release.CoverObjectKey` (`string?`, private setter, `HasMaxLength(300)`) exists; **nothing reads or writes it** (no DTO, no command, no UI, no test). | `SynthCrate.Domain/Entities/Release.cs:29`, `Infrastructure/Persistence/Configurations/ReleaseConfiguration.cs:20` |
| F2 | **`StoredObjectReferenceReader` does not read `CoverObjectKey`.** Once covers exist, the orphan sweep would quarantine every cover older than 7 days unless the reader protects them. | `Infrastructure/Services/StoredObjectReferenceReader.cs` (sources list; bare-key source 12 = `Track.OriginalObjectKey` is the model) |
| F3 | D16's pipeline: `StartProfileImageUploadHandler` / `CompleteProfileImageUploadHandler` / `RemoveProfileImageHandler` in `Application/Artists/Images/ProfileImageCommands.cs`; `ImageSniffer` (JPEG/PNG/WebP magic bytes, `PrefixLength` 65536, `ContainsLocationOrCameraMetadata`), `ProfileImageKeys` (ids-only keys under `images/creators/{artistId:N}/`), `ProfileImageOptions.MaxBytes` 5 MB, `ProfileImageMessages`, `ProfileImageColumn.DeleteIfOwnedAsync` (CP5). Refusals answer 422 (CP9). | `Application/Artists/Images/*` |
| F4 | Release writes: `UpdateReleaseHandler` loads with `CatalogOwnershipGuard.LoadOwnedReleaseAsync` (404 for others, admin passes) then `EnsureNotSuspended(release.Artist, ...)`. Routes are under `/api/v1/creator/releases` in `CreatorCatalogEndpoints`. | `Application/Catalog/Commands/CreatorCatalogCommands.cs:48-70`, `API/Endpoints/CreatorCatalogEndpoints.cs:23-24` |
| F5 | DTOs with no cover today: `CreatorReleaseResponse(Id, Title, Slug, Status, PublishedAt, CreatedAt, UpdatedAt)`; `PublicReleaseResponse(Id, Title, Slug, CreatorName, CreatorSlug, PublishedAt, Tracks)`; `PublicCreatorReleaseResponse(Id, Title, Slug, PublishedAt, TrackCount)`; `PublicTrackResponse(..., ReleaseTitle, ReleaseSlug, ...)`; `ChartTrackResponse(Id, Title, Slug, CreatorName, CreatorSlug, GeneratorName)` (built in `Application/Charts/ChartQueries.cs`, used by charts, `/discover`, genre pages and the creator page track list). | `Contracts/Responses/CreatorCatalogResponses.cs`, `SeoResponses.cs`, `ProvenanceResponses.cs:36`, `PlayResponses.cs:29` |
| F6 | SEO: `ReleaseAsync` passes `image: null` to `JsonLd.MusicAlbum` and to `Payload(...)`; `TrackAsync` passes `image: null` to `JsonLd.MusicRecording` and `Payload(...)`; og:image falls back to `/og-image.png`. Payloads are cached under `CatalogCacheKeys.SeoRelease/SeoTrack` for `PayloadCacheSeconds`. Cache keys helpers: `CatalogCacheKeys.ForRelease`, `ForTrack`, `ForCreator`, `ForCharts`; moderation already removes them together in `Application/Moderation/ModerationServices.cs` (~lines 40-85). | `Application/Seo/SeoPayloads.cs:95-192`, `Seo/JsonLd.cs:30-58`, `Catalog/CatalogCache.cs:19-41` |
| F7 | Frontend: `PublicReleasePage` (`features/tracks/components/PublicCatalogPages.tsx:19-60`) shows the title and tracks, no image; `PublicTrackPage` header (`PublicTrackPage.tsx:35`) has no image; `PublicCreatorPage` lists releases without art; `CreatorCatalogPage.tsx` shows each release in a `Card` (`CardTitle` = title, line 92). | as listed |
| F8 | D16's browser side: `features/artists/prepareProfileImage.ts` (`centerCrop`, `OUTPUT_SIZE` photo 800×800 / header 2400×600, JPEG 0.88, `createImageBitmap(..., { imageOrientation: "from-image" })`, `MAX_SOURCE_BYTES` 20 MB); `ProfileImageEditor.tsx` (prepare → start → `putWithProgress` → complete; remove with confirm); `shared/utils/putWithProgress.ts`. There is no slider UI component (`shared/components/ui` has `dialog`, `alert-dialog`, `button`, no slider). | as listed |
| F9 | Rate limits: `upload-presign` 10/hour and `upload-complete` 20/hour per user, shared by audio and profile images (CP12). | `API/Extensions/RateLimitingExtensions.cs:66-67` |
| F10 | Help: no article covers releases; the creator tour step "Your tracks" says "Create releases and tracks here…"; article `creator-your-public-pages` says link previews show "the site image"; article `creator-profile` describes D16's center crop. | `features/help/helpContent.ts:212-230, 658-680`, `features/help/tours/creatorTour.ts:12-16` |
| F11 | Frontend stack: React 19.3, Vite 8, TypeScript strict. | `frontend/package.json` |

---

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD33 | Release cover art now, reusing the D16 pipeline | Phi (form, 2026-12-01 12:13) | P1–P4 |
| PD35 | Add `react-easy-crop` (MIT) for an interactive crop dialog; this answer is the package approval | Phi (form, 2026-12-01 12:13) | P5 |
| PD34 | No server-side re-encoding package; revisit before launch | Phi (form, 2026-12-01 12:13) | (constraint) |
| CV1 | **The cover is stored as a key in the existing `Release.CoverObjectKey`** (no migration); DTOs carry `CoverUrl = r2.GetPublicUrl(key)` computed when mapping. A key survives a change of public address. | Desktop spec (D18) | P2 |
| CV2 | **Shared pipeline, no copy-paste:** move `ImageSniffer` to `Application/Common/Images/` and extract the D16 complete steps (HEAD → size → sniff → type match → EXIF → copy → delete staging) into one `PublicImageUpload` helper used by both profile images and covers. Behaviour of D16's endpoints stays identical (its tests pass unchanged apart from namespaces). | Desktop spec | P1 |
| CV3 | **Cover keys:** staging `images/releases/{releaseId:N}/incoming/{guid:N}.{ext}`, final `images/releases/{releaseId:N}/cover/{guid:N}.{ext}`; replace/remove deletes the old object only under `images/releases/{releaseId:N}/` (same rule as CP5). | Desktop spec | P2 |
| CV4 | **Cover caps:** square only; server cap 10 MB (`ReleaseCoverOptions.MaxBytes`); browser output at most 3000×3000 JPEG; the browser refuses a source smaller than 640×640 (Spotify's floor) and suggests 1400×1400 or more. | Desktop spec (benchmark below) | P2, P5 |
| CV5 | **Images get their own rate-limit policies** `image-presign` (30/hour) and `image-complete` (60/hour) per user, used by profile images and covers; audio keeps `upload-presign`/`upload-complete`. Configurable like the others. | Desktop spec (closes CP12) | P1 |
| CV6 | **A track shows its release's cover** (tracks have no art of their own). Covers appear on: release page, track page, creator page release list, chart/discover/genre/creator track rows (`ChartTrackResponse.CoverUrl`), the track and release embed cards, og:image and JSON-LD `image`. A release that isn't publicly visible never exposes its cover through a public payload. | Desktop spec | P3, P4 |
| CV7 | **Cover set/remove invalidates** the release's, its tracks' and its creator's catalog/SEO/embed cache keys and the chart keys, and enqueues a sitemap regeneration only if the existing sitemap includes images (check; don't add image sitemaps in this run). Reuse or extract the helper moderation uses (F6). | Desktop spec | P2 |
| CV8 | **Audit:** `release.cover.set` / `release.cover.removed`, target `Release`, metadata `{ hadCover }` only. | Desktop spec | P2 |
| CV9 | **The crop dialog is lazy-loaded** (`React.lazy`) so public pages don't download `react-easy-crop`. The package is pinned to an exact version. | Desktop spec | P5 |

**Open (flag, never guess):**
- If `react-easy-crop`'s `peerDependencies` don't include React 19, STOP P5 (keep D16's center crop) and record it: a
  fork or another package needs Phi.
- Cover content rules (no URLs or third-party logos on art, as distributors require) are a moderation/Legal policy;
  don't enforce in code. Covers are reportable through the existing `Release` moderation target.

---

## 3. Do not touch

| What | Why |
|---|---|
| D16 endpoint routes, request/response shapes and messages | CV2 refactors internals only. |
| `Track` (no per-track art), `Release` statuses, publish rules | Out of scope. |
| `POST /api/v1/files/presign` | Generic feedback attachments. |
| Audio limits `upload-presign`/`upload-complete` values | CV5 adds image policies; audio is unchanged. |
| Bucket settings, CORS, tokens, `.env`, Cloudflare | Dev CORS already allows `PUT` on `synthcrate-dev-public`. |
| `main` directly, force-push, `chore/extraction`, commit `c2508a9` | README rule 10; public repo. |
| CD; Billing and Subscriptions, PromoCodes, Referrals, payment plumbing | Standing rules: disabled / dormant. |
| Server-side re-encoding packages (ImageSharp, SkiaSharp) | PD34. |

## 4. Constraints (restated)
- The only new package is `react-easy-crop` (PD35), exact version, MIT checked in the lockfile. No other npm or
  NuGet package.
- RTK Query for all API data; no `useEffect` for data fetching (approved exceptions: none needed; the PUT to storage is
  a user action through `putWithProgress`).
- TypeScript strict, no `any`. Explicit C# types; no `var` for non-obvious types.
- MediatR + FluentValidation; no logic in endpoints; a validator on every new endpoint.
- Every endpoint `.RequireAuthorization("<Policy>")`; no new anonymous endpoint.
- Ownership through `CatalogOwnershipGuard` (404 for another user, admin passes) with an integration test per
  endpoint; suspended owner gets 403.
- Never log PII, presigned URLs or keys with credentials; no secrets in source; Serilog structured logs only.
- Tests ship with every change; build and test after each phase; never stack a phase on a red build.

---

## P1. Shared image pipeline and image rate limits (CV2, CV5)

1. Move `ImageSniffer` (and `SniffedImage`) to `SynthCrate.Application/Common/Images/`; update usings.
2. Add `PublicImageUpload` in the same folder with:
   - `Task<VerifiedImage> VerifyAndPromoteAsync(IR2Service r2, string stagingKey, string expectedExtension, long
     maxBytes, Func<string, string> finalKeyFor, ILogger logger, string subject, CancellationToken ct)`, which runs
     D16's steps 2–6 in the same order with the same messages (now in `Common/Images/ImageUploadMessages`, with the
     photo-specific wording of the EXIF message generalised to "Upload it through SynthCrate's upload button, which
     removes that data."), deletes the staging object on every refusal, and returns the final key, format and size;
   - `Task DeleteIfUnderPrefixAsync(IR2Service r2, string prefix, string? keyOrUrl, CancellationToken ct)` (CP5/CV3).
3. Refactor the three profile-image handlers to use it. D16's tests must pass unchanged except namespaces and the
   generalised EXIF message (update that one assertion).
4. Rate limits: add `image-presign` (30/3600) and `image-complete` (60/3600) next to the upload policies; switch the
   three profile-image routes to them. Test: the policy names on the routes.

**Help:** no Help change (no user-visible change).
**Benchmark:** n/a (internal refactor). CV5 keeps a creator who uploads several images in one sitting from using up
their audio upload allowance.

## P2. Release cover backend (CV1, CV3, CV4, CV7, CV8)

**New files:** `Application/Catalog/Covers/ReleaseCoverCommands.cs` (start, complete, remove), `ReleaseCoverKeys.cs`,
`ReleaseCoverOptions.cs` (`MaxBytes` 10 MB, section `ReleaseCovers`), validators; contracts reuse D16's
`StartProfileImageUploadRequest/Response` shapes under new names `StartImageUploadRequest/Response` only if that's a
pure rename with no behaviour change; otherwise add `StartReleaseCoverUploadRequest/Response` with the same fields.

1. `Release` gains `SetCover(string? key, DateTime now)` (domain method; keeps the private setter).
2. Routes in `CreatorCatalogEndpoints`, all `CreatorAndAbove`:
   - `POST /api/v1/creator/releases/{id:guid}/cover/upload` (`image-presign`), body `{ contentType }`;
   - `POST /api/v1/creator/releases/{id:guid}/cover/complete` (`image-complete`), body `{ uploadId }`, validator
     `^[0-9a-f]{32}\.(jpg|png|webp)$`;
   - `DELETE /api/v1/creator/releases/{id:guid}/cover` (`image-complete`).
3. Handlers: `CatalogOwnershipGuard.LoadOwnedReleaseAsync` (404) + `EnsureNotSuspended(release.Artist, ...)` (403);
   complete uses `PublicImageUpload.VerifyAndPromoteAsync` with `ReleaseCoverOptions.MaxBytes`; `SetCover(finalKey)`;
   save; delete the replaced object under the release prefix; invalidate caches (CV7); audit (CV8). Remove of a missing
   cover is a no-op 200, audited with `hadCover: false`. Taken-down releases: an admin may still remove the cover; the
   owner gets the existing taken-down refusal if `UpdateRelease` has one, otherwise allow (record which).
4. `CreatorReleaseResponse` gains `string? CoverUrl`.
5. **`StoredObjectReferenceReader`:** add `Release.CoverObjectKey` as a bare-key source (soft-deleted rows count:
   `IgnoreQueryFilters()` without a `DeletedAt` predicate, same as source 12; add the approved-usages row in
   `architecture.md` if source 12 has one) with its test. **This must land in the same commit as the first writer.**
6. Serilog: one Information line per set (`ReleaseId`, `SizeBytes`, `Format`), one Warning per refusal reason.

**Tests:** unit (keys, validators, prefix rule); integration (`InMemoryR2Service`): happy path; each refusal deletes
staging and leaves the column; replace deletes the old owned object only; remove; **another creator gets 404** on all
three; a listener gets 403 from the policy; a suspended owner gets 403; an admin succeeds; caches are invalidated (the
public release payload shows the new cover on the next read); the reference reader protects a cover key, including on
a soft-deleted release.

**Help:** no Help change in this phase (UI in P5).
**Benchmark:** distributors expect a perfectly square cover of at least 1400×1400 px (3000×3000 recommended) and at
most about 10 MB; Spotify accepts 1:1 art from 640 to 10000 px. CV4's 10 MB server cap and 3000×3000 output match that
range.

## P3. Covers in public payloads and SEO (CV6)

1. `PublicReleaseResponse`, `PublicCreatorReleaseResponse`, `PublicTrackResponse` (the release's cover) and
   `ChartTrackResponse` gain `string? CoverUrl`; each is null unless the release is publicly visible
   (`CatalogVisibility`). Project the key in the query (no N+1) and map to a URL.
2. SEO: `ReleaseAsync` passes the cover URL to `JsonLd.MusicAlbum(image)` and as og:image; `TrackAsync` passes the
   release's cover (only when `releaseVisible`) to `JsonLd.MusicRecording(image)` and as og:image. Default image when
   null. The creator payload keeps the photo (D16).
3. Embeds: the track and release embed payloads carry the cover URL if their response types are built from these DTOs;
   otherwise add it there the same way.
4. Tests: each payload with and without a cover; a hidden release's cover never appears on its tracks' public payloads;
   SEO JSON-LD and og:image; the crawler-shell / SEO snapshot tests updated.

**Help:** covered in P4/P5.
**Benchmark:** Beatport's track pages show artwork thumbnails (250×250) next to every chart they list, and every
distributor and DSP requires cover art per release (Spotify: 1:1, 640–10000 px). SynthCrate's pages and rows have been
text-only. Checked by Desktop on 2026-12-01; re-check Bandcamp and Juno list layouts if you have web access and note it.

## P4. Covers in the public UI

1. A shared `CoverArt` component (`shared/components/CoverArt.tsx`): square, `ImageWithFallback`, rounded, sizes `sm`
   (40 px, rows), `md` (96 px, creator release list, track page) and `lg` (up to 320 px, release page); fallback = the
   existing `Disc3` icon on `bg-muted`; `alt` = "Cover of {release title}" (or `alt=""` when the title is in the same
   row and the image is decorative: rows use `alt=""`).
2. Use it on `PublicReleasePage` (`lg`, beside the title on desktop, above on mobile), `PublicTrackPage` header (`md`,
   linking to the release when visible), `PublicCreatorPage` releases (`md`), and in every track row that renders a
   `ChartTrackResponse` (charts, `/discover`, genre pages, creator track list: `sm`), plus the embed cards.
3. Lazy-load row images (`loading="lazy"`, explicit width/height to avoid layout shift). 360 px layouts checked.
4. Tests: Vitest per page (cover shown / fallback shown / no layout break with long titles); Playwright public-page
   breakpoints spec updated for the new image (both projects).

**Help (definition of done):**
- `helpContent.ts`, `creator-page`: summary mentions release covers; `catalog-home` / `discover-browse` /
  `listener-charts`: no text change needed unless they describe row contents (check; update if they do).
- `creator-your-public-pages`: step 2 "Link previews show the track's title, your name and the release cover (or the
  site image when there's none)."
- `user-manual/index.html`: the matching sections.
- Tour: no new step.

**Benchmark:** as P3.

## P5. Owner cover editor and the crop dialog (PD35, CV4, CV9)

1. **Package:** check `react-easy-crop`'s licence (MIT) and `peerDependencies` (React 19) on the version you pin; if
   React 19 isn't covered, STOP this phase (see §2 Open). `pnpm add -E react-easy-crop`. Record the version in the
   Decisions Log.
2. **`ImageCropDialog`** (`shared/components/ImageCropDialog.tsx`, default export, loaded with `React.lazy` +
   `Suspense` fallback "Loading editor…"): props `file`, `aspect` (1 or 4), `minSourcePx?`, `onConfirm(area:
   PixelArea)`, `onCancel`. Uses the existing `Dialog`; `Cropper` with `aspect`, `cropShape` round for photos (visual
   only; output stays square), zoom 1–3 via a labelled native `<input type="range">`, buttons "Reset", "Cancel",
   "Use this crop". **Keyboard:** arrow keys move the crop by 10 px (Shift: 50 px) while the crop area is focused,
   `+`/`-` zoom, and four visible nudge buttons for pointer-free use; focus trapped by `Dialog`; an instruction line
   tied with `aria-describedby`. Works at 360 px wide (full-screen sheet on small screens).
3. **`prepareImage`**: rename `prepareProfileImage` to `shared/utils/prepareImage.ts` with `prepareImage(file, {
   area?: PixelArea, output: { width, height }, minSourcePx? })`: same checks and JPEG 0.88 re-encode as D16; uses
   `area` when given, otherwise `centerCrop` (kept for tests and as the fallback). Covers: output 3000×3000, refuse a
   source under 640×640 ("This image is too small for a cover. Use at least 640×640 pixels; 1400×1400 or more looks
   best.").
4. **Profile images:** `ProfileImageEditor` opens the crop dialog after picking a file (photo aspect 1, header 4),
   then uploads the cropped result. Upload, progress, error, remove and confirm states stay as in D16.
5. **`ReleaseCoverEditor`** (`features/tracks/components/ReleaseCoverEditor.tsx`) in each release `Card` on
   `CreatorCatalogPage`: current cover (`CoverArt md`) or the empty state "No cover yet"; "Upload cover" → crop dialog
   (aspect 1) → start → `putWithProgress` → complete (RTK mutations in `tracksApi`, invalidating `MyCatalog` and the
   release); "Remove" with a confirm dialog ("Remove this cover? The release will show a placeholder."). States:
   preparing, uploading (progress with `aria-valuenow`), saving, error (server message or "Upload failed. Try again."),
   success toast. Hidden for a suspended creator's controls the same way other write controls are.
6. **Tests:** Vitest: crop dialog (keyboard nudge changes the area, zoom slider, cancel returns nothing, confirm returns
   the area; `react-easy-crop` rendered for real, `prepareImage` mocked); `prepareImage` maths with an explicit area;
   cover editor states and confirm-on-remove; profile editor now goes through the dialog. Playwright (both projects,
   API mocked with `page.route` as `risk-areas-flows.spec.ts` does): a creator adds a cover (crop dialog → confirm →
   mocked start/PUT/complete) and sees it on the catalog card; axe passes on the open dialog.

**Help (definition of done):**
- New article `creator-release-cover` (roles `CREATORS`, route `/creator/tracks`, title "Add cover art to a release",
  keywords `cover`, `artwork`, `album art`, `release image`, `crop`): steps open "My Tracks", click "Upload cover" on
  the release, pick a JPEG/PNG/WebP, drag and zoom to frame it, "Use this crop"; warnings: square, at least 640×640
  (1400×1400+ recommended), location and camera data removed, covers show on every page that lists the release and
  in link previews; related `creator-your-public-pages`, `creator-profile`.
- `creator-profile`: replace "Photos are cropped to a square, headers to a wide strip." with "After you pick an image,
  drag and zoom to frame it, then click \"Use this crop\". Photos are square, headers a wide strip."
- `user-manual/index.html`: a new `<section id="creator-release-cover">` (with its nav `<li>`) and the
  `creator-profile` change.
- Tour `creatorTour.ts`, step "Your tracks": add "Give each release a cover with \"Upload cover\"." to the body. No new
  step.

**Benchmark:** distributors' cover rules (square, ≥1400 px recommended, about 10 MB at most) are reflected in CV4's
checks; the crop dialog is how creators meet "square" without editing elsewhere. Divergence: SynthCrate refuses sources under 640 px
instead of 1400 px, so AI-generated art at common generator sizes isn't rejected; the article recommends 1400+.

## P6. Records
- Decisions Log rows: PD33, PD34, PD35 ("Phi (decision form, 2026-12-01 12:13)"), CV1–CV9 ("Desktop spec, D18; built
  by Claude Code"), plus any decision taken on the way, with its reason; the `react-easy-crop` version.
- Feature Module Map: Catalog row gains `Application/Catalog/Covers` and the cover routes; Artists row notes the shared
  `Common/Images` pipeline.
- `docs/claude/backend.md` / `frontend.md`: the shared image pipeline and the crop dialog.
- Copy this prompt to `docs/claude/overnight-prompt-release-covers-cropper-2026-12-01.md`.

---

## 5. Do not build blind (specified, not built)
- Per-track artwork (tracks inherit the release cover).
- Animated covers, video loops, or GIF covers.
- Automatic checks on cover content (text, logos, nudity): a vendor/policy decision.
- Image sitemaps (`<image:image>`): a separate SEO decision.
- Server-side re-encoding: PD34, pre-launch list.

## 6. Close
1. Self-check:
   - [ ] Build, unit, integration, `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both
         projects: all green.
   - [ ] Every new endpoint has a policy, a validator and a 404 integration test for another user.
   - [ ] `StoredObjectReferenceReader` reads `Release.CoverObjectKey` (with the soft-delete case) in the same commit as
         the first cover writer.
   - [ ] No public payload exposes a cover of a release that isn't publicly visible.
   - [ ] `git grep -n "images/releases" -- 'SynthCrate.*/*.cs'` shows keys built only in `ReleaseCoverKeys`.
   - [ ] `react-easy-crop` is the only new dependency, pinned exactly, not in the public pages' initial bundle (check
         the Vite build's chunk list).
   - [ ] No PII, presigned URL or key with credentials in any new log line; no do-not-touch drift.
   - [ ] Help: `creator-release-cover` (new), `creator-profile`, `creator-your-public-pages`, `creator-page`, user
         manual, tour step "Your tracks".
2. Commits (scope = feature folder), for example:
   - `refactor(images): share the image upload pipeline and give images their own rate limits`
   - `feat(catalog): release cover uploads`
   - `feat(catalog): covers in public payloads, SEO and embeds`
   - `feat(public): show release covers on pages and track rows`
   - `feat(images): interactive crop dialog for photos, headers and covers`
   - `docs(catalog): record release covers and the crop dialog`
3. Run report `docs/claude/run-report-release-covers-cropper-2026-12-01.md`.
4. GitHub per the header.
5. Refresh `claude-shared\handoffs\handoff-2026-11-30.md` (new block, real time); append `claude-shared\log.md`; write
   `claude-shared\handoffs\code-report-release-covers-cropper-2026-12-01.md` with a README row for Desktop; give Phi a
   short report to paste to Desktop.
