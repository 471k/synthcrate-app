# Overnight master prompt: creator profile editor (PD29, D16, 2026-12-01)

**Requester:** Phi · **Origin:** decision PD29 (form, 2026-12-01 02:23: "Spec a creator profile editor"), from the gap
Code flagged in `claude-shared\handoffs\code-report-d14-p3-2026-12-01.md` §3. Facts read by Desktop from the app repo at
`7bad457` (= `main` `2577792` plus one docs commit) on 2026-12-01 around 02:30. · **Mode:** fully autonomous, no user
present. Never stop to ask. A STOP skips that phase and anything depending on it; record why and continue.
**Assumed (decided, don't reopen):** global catalog + ownership guards (2026-11-24); non-tenant `DeletedAt` filter
(2026-11-27); a suspended creator can't write or upload (2026-11-27); D11c upload flow (staging → sniff → copy);
private audio bucket and public image bucket (PD4, D9).
**GitHub (README rule 10):** branch + PR, merged only on green required checks, and **only if Phi's form answer for
this run says so** (sheet `2026-12-01c`, item "Run D16"). Without that answer: commit locally, don't push, and record
"waiting for Phi's go-ahead". No direct push to `main`, no force-push, no `--admin`. Never write a closing keyword
followed by `#<number>` in a commit message or PR body.

**Purpose.** Creators can't set a profile photo or write a bio today: the columns exist and the public page already
shows them, but nothing writes them. This run gives creators (and admins acting on a profile) a complete editor:
**photo, header image and bio**, with the same upload safety as audio (ids-only keys, server-side sniffing, size caps,
no EXIF location data). Social links already exist (Social tab, verification) and are out of scope. While auditing,
Desktop found two authorization gaps on the same endpoints; P1 closes them first.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git status --short                                           # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main  # equal: the D15 merge commit named in the newest block of
                                                             # claude-shared\handoffs\handoff-2026-11-30.md (D15 merged
                                                             # docs/d14-p3-smoke-2026-12-01). If D15 hasn't run, both are
                                                             # 2577792: record that and continue.
gh pr list --state open --json number                        # []
```
A dirty tree gets `chore: checkpoint before creator-profile-editor` (never a stash).

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/creator-profile-editor` (resume the branch if it
exists, from the first unchecked phase in the run report).

### 0.3 Baseline
Build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects
(`PLAYWRIGHT_PORT=5098`). Red → record and STOP the run.

### 0.4 Run report
`docs/claude/run-report-creator-profile-editor-2026-12-01.md`: checklist P1–P6 + Close.

---

## 1. Facts (live source at `7bad457`; re-read each file before editing it)

| # | Fact | Where |
|---|---|---|
| F1 | `Artist` has `Bio` (`varchar(2000)`), `ProfileImageUrl` (`longtext`) and `AvatarUrl` (`varchar(512)`). Nothing writes `Bio`, `ProfileImageUrl` or `AvatarUrl` (only seeds and tests). No header-image column exists. | `SynthCrate.Domain/Entities/Artist.cs`; `Migrations/20261127170553_InitialBaseline.cs` |
| F2 | The public payloads read **`ProfileImageUrl`** and `Bio`: `PublicCreatorResponse(Id, Name, Slug, Bio, ProfileImageUrl, SocialLinks, Tracks, Releases)`; the SEO payload uses `Bio` for the description and passes `image: null` to `JsonLd.MusicGroup` and to `Payload(...)` (so the og:image is the default). | `Application/Seo/SeoQueries.cs:164-167`, `SeoPayloads.cs:195-212`, `Contracts/Responses/SeoResponses.cs:40` |
| F3 | `ArtistResponse(Id, UserId, FirstName, LastName, Email, IsActive, AvatarUrl, Slug, CreatedAt, UpdatedAt)`: it carries the **private email** and the unused `AvatarUrl`; no bio, no profile image. | `Contracts/Responses/ArtistResponse.cs`, `Application/Artists/ArtistMapping.cs` |
| F4 | **Gap A (PII):** `GET /api/v1/artists/{id}` is `ListenerAndAbove`, and `GetArtistHandler` loads any artist by id with no ownership check, so any signed-in user can read any creator's email. Creator ids are public (`PublicCreatorResponse.Id`). The only frontend caller is the owner/admin page `/artists/:id` (route guarded to Creator, LabelManager, Admin). | `API/Endpoints/ArtistEndpoints.cs:17`, `Application/Artists/Queries/GetArtistQuery.cs`, `frontend/src/app/router.tsx:200-208` |
| F5 | **Gap B (suspension):** `UpdateArtistHandler` uses `OwnershipGuard.LoadOwnedArtistAsync` (404 for others) but never calls `CatalogOwnershipGuard.EnsureNotSuspended`, so a suspended creator can still rename themselves and change their slug, against the 2026-11-27 rule. | `Application/Artists/Commands/UpdateArtistCommand.cs:26-27`, `Common/Guards/CatalogOwnershipGuard.cs` |
| F6 | `PUT /api/v1/artists/{id}` (`CreatorAndAbove`) takes `UpdateArtistRequest(FirstName, LastName, Email, Slug?)`; it screens renames with `ProtectedNameScreen` and keeps slug redirects. | `UpdateArtistCommand.cs`, `Contracts/Requests/UpdateArtistRequest.cs`, `UpdateArtistValidator.cs` |
| F7 | The generic image presign `POST /api/v1/files/presign` (`ListenerAndAbove`) returns a presigned PUT on the public bucket with **no size limit** and no server-side check after upload. It is not used by any profile flow and stays as it is. | `Application/Files/Queries/GetPresignedUploadUrlQuery.cs`, `Infrastructure/Services/R2Service.cs:22-38` |
| F8 | The audio flow to copy: `StartOriginalUploadCommand` (ownership, suspension, ids-only key, presign) and `CompleteOriginalUploadCommand` (`HeadAsync` size check, `ReadPrefixAsync` + `AudioSniffer.Sniff`, `CopyAsync` to the final key, delete incoming, `RefuseAsync` deletes and throws). `IR2Service` already has `HeadAsync`, `ReadPrefixAsync`, `CopyAsync`, `DeleteAsync`, `GetPublicUrl`, `TryGetObjectKey`. | `Application/Uploads/UploadCommands.cs`, `AudioSniffer.cs`, `Domain/Interfaces/IR2Service.cs` |
| F9 | Rate-limit policies `upload-presign` and `upload-complete` exist (used by the audio start and complete routes). | `API/Endpoints/CreatorCatalogEndpoints.cs:32-35`, `API/Extensions/RateLimitingExtensions.cs` |
| F10 | `StoredObjectReferenceReader` already reads `ProfileImageUrl` and `AvatarUrl` (sources 9-10) and says any new URL column **must** be added there with a test. `OrphanedObjectSweepJob` sweeps unreferenced objects older than 7 days into `_quarantine/`. | `Infrastructure/Services/StoredObjectReferenceReader.cs`, `Jobs/OrphanedObjectSweepJob.cs:69-74` |
| F11 | `IAuditableCommand` + `AuditLogBehavior` write an audit row after a successful handler; metadata goes through `AuditMetadataBuilder` (whitelisted, no PII or free text). | `Domain/Interfaces/IAuditableCommand.cs`, `Application/Common/Behaviors/AuditLogBehavior.cs` |
| F12 | `ModerationTargetType.CreatorProfile` exists: profiles are already reportable. Admins pass `OwnershipGuard`, so admins can use the same endpoints to remove a photo or edit a bio. | `Domain/Moderation/ModerationTargetType.cs` |
| F13 | Frontend: `ArtistDetailPage` (`/artists/:id`) has the Profile tab with an Edit form (first/last name, email, slug) and an initials-only `Avatar`; `PublicCreatorPage` (`/artist/:slug`) already renders `profileImageUrl` (round, `ImageWithFallback`) and `bio` (`ShowMoreText`). `TrackAudioUpload.tsx` has the XHR PUT-with-progress helper for presigned uploads. `FileUploadField` and `usePresignedUpload` are unused by profiles. | `frontend/src/features/artists/components/ArtistDetailPage.tsx`, `features/public/components/PublicCreatorPage.tsx:40-83`, `features/tracks/components/TrackAudioUpload.tsx:18-40`, `features/artists/artistsApi.ts` |
| F14 | Help: article `creator-profile` (route `/artists/me`) covers only name and slug; `creator-page` describes the public page; the creator tour's first step says "Your public profile and your linked social accounts live here." The user manual has `<section id="creator-profile">`. | `features/help/helpContent.ts:182-228`, `features/help/tours/creatorTour.ts:7-11`, `frontend/public/user-manual/index.html:597` |

---

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD29 | A creator profile editor: photo, header image and bio (social links already exist) | Phi (form, 2026-12-01 02:23) | all |
| CP1 | **`ProfileImageUrl` is the one profile-photo field.** It is what public payloads and SEO already read. `AvatarUrl` is never written; it stays in the schema (still read by `StoredObjectReferenceReader`) and is marked `[Obsolete]` in a doc comment. Dropping the column is a later cleanup, not this run. | Desktop spec (D16) | P3 |
| CP2 | **A new `HeaderImageUrl varchar(512)` column** on `Artist` (one migration, nullable, no data change). | Desktop spec (PD29 "full") | P3 |
| CP3 | **Images follow the audio pattern:** start (presign on the public bucket to an ids-only incoming key) → browser PUT → complete (HEAD size, sniff magic bytes, refuse EXIF, copy to the final key, delete incoming). Keys: incoming `images/creators/{artistId:N}/incoming/{guid:N}.{ext}`, final `images/creators/{artistId:N}/{photo\|header}/{guid:N}.{ext}`. No user text in any key. | Desktop spec | P3 |
| CP4 | **Caps:** 5 MB per image on the server (`ProfileImageOptions.MaxBytes`, configurable); JPEG, PNG or WebP only, by magic bytes. The browser center-crops and resizes before upload (photo 800×800, header 2400×600) and re-encodes to JPEG, which also strips EXIF. Profile images don't count toward `CreatorQuota.StorageBytesTotal` (at most two live objects of at most 5 MB per creator). | Desktop spec | P3, P4 |
| CP5 | **Replacing or removing an image deletes the old object at once**, but only when its key (via `TryGetObjectKey`) starts with `images/creators/{artistId:N}/`; any other value is left to the orphan sweep. Incoming objects that are never completed are left to the sweep (7 days). | Desktop spec | P3 |
| CP6 | **`GET /api/v1/artists/{id}` becomes owner-or-admin** through `OwnershipGuard` (404 for anyone else). The public view of a creator stays `/api/v1/public/...` / SEO (`PublicCreatorResponse`, no email). | Desktop spec (enforces the 2026-11-24 rule: non-public reads go through `OwnershipGuard`) | P1 |
| CP7 | **Every profile write refuses a suspended creator** with 403 (`CatalogOwnershipGuard.EnsureNotSuspended`); an admin acting on a suspended creator's profile is not refused. Applies to the existing `PUT` and to the new image endpoints. | Desktop spec (enforces the 2026-11-27 rule) | P1, P3 |
| CP8 | **Set and remove image are audited** (`IAuditableCommand`, actions `creator.profile_image.set` / `creator.profile_image.removed`, target `CreatorProfile`, metadata = the image kind only). Bio edits are not audited (same as the existing rename). | Desktop spec | P3 |

**Open (flag, never guess):**
- Server-side re-encoding of images (strips every kind of metadata, normalises dimensions) needs an image library;
  the usual one, SixLabors.ImageSharp, has a split licence. **Not added.** Record it in the run report as an open item
  for Phi (Finance/Legal for the licence). The EXIF refusal in P3 is the server-side guard until then.
- An interactive cropper (drag to choose the crop) needs a package or a sizeable component. **Not built**; center crop
  only. Record as a possible follow-up.

---

## 3. Do not touch

| What | Why |
|---|---|
| `POST /api/v1/files/presign` and `GetPresignedUploadUrlQuery` | Generic feedback-attachment path; out of scope (F7). |
| Social links, verification, `SocialEndpoints` | Already built; PD29 covers only what's missing. |
| `AvatarUrl` column (don't drop or rename) | CP1: removal is a later cleanup with its own migration. |
| `IAudioStorage`, audio keys, the D11c audio flow | Audio is not part of this run. |
| Bucket settings, CORS, tokens, `.env`, Cloudflare | No infrastructure change; dev CORS already allows `PUT` from `localhost:5099` on `synthcrate-dev-public` (CF3). |
| `main` directly, force-push, `chore/extraction`, commit `c2508a9` | README rule 10; the repo is public. |
| CD | Stays disabled. |
| Billing and Subscriptions, PromoCodes, Referrals, payment plumbing | Dormant modules stay off. `SubscriptionGatedButton` on the Edit button stays as it is. |
| Pushing, merging, opening PRs, deploying | Only with Phi's form answer (header). |

## 4. Constraints (restated)
- No new npm or NuGet packages (flag any you think you need; don't add them). Image resizing uses the browser's
  `createImageBitmap` + `<canvas>`, no library.
- RTK Query for all API data; no `useEffect` for data fetching. Approved exceptions: none needed here. The presigned
  PUT to storage is a user action through the existing XHR helper (F13), not data fetching.
- TypeScript strict, no `any`. Explicit C# types; no `var` for non-obvious types.
- MediatR + FluentValidation; no logic in endpoints; a validator on every new endpoint.
- Every endpoint `.RequireAuthorization("<Policy>")`. No new anonymous endpoint.
- `OwnershipGuard` on every owned write and non-public read, each with an integration test proving another user gets
  404.
- Never log PII (email, bio text), presigned URLs or keys with credentials; no IPs in clear; no secrets in source.
  Serilog structured logs only (log artist id, image kind, size, sniffed format).
- Tests ship with every change. Build and run the relevant tests after each phase; never stack a phase on a red build.

---

## P1. Close the two authorization gaps (CP6, CP7)

**Files:** `Application/Artists/Queries/GetArtistQuery.cs`, `Application/Artists/Commands/UpdateArtistCommand.cs`,
tests in `tests/SynthCrate.IntegrationTests/Endpoints/OwnershipEndpointTests.cs` (or a new
`ArtistProfileAuthorizationTests.cs` next to it).

1. `GetArtistHandler`: inject `ICurrentUser`; load with `OwnershipGuard.LoadOwnedArtistAsync(db.Artists, query.Id,
   currentUser, ct)`. The endpoint policy stays `ListenerAndAbove` (the guard does the work; a listener simply gets
   404). Neither the AllowAnonymous Exceptions table nor the IgnoreQueryFilters table changes.
2. `UpdateArtistHandler`: right after the ownership load, `CatalogOwnershipGuard.EnsureNotSuspended(artist,
   currentUser);`.
3. Tests (integration):
   - `GetArtist_AnotherCreator_Gets404`, `GetArtist_Listener_Gets404`, `GetArtist_Owner_GetsTheirProfile`,
     `GetArtist_Admin_GetsAnyProfile`.
   - `UpdateArtist_SuspendedOwner_Gets403_AndNothingChanges`, `UpdateArtist_AdminOnSuspendedCreator_Succeeds`.
4. Frontend: no change expected (`/artists/:id` is already owner/admin only). Confirm `ArtistDetailPage` shows its
   existing "Creator not found." state on a 404.

**Help:** no Help change (no user-visible change for legitimate users).
**Benchmark:** B2B back-office standard: a profile's private contact data is visible to its owner and to admins only;
peers (Beatport Greenroom, SoundCloud, Bandcamp) never expose an artist's account email on any page or API.

## P2. Bio

**Files:** `Contracts/Requests/UpdateArtistRequest.cs`, `UpdateArtistValidator.cs`, `UpdateArtistCommand.cs`,
`Contracts/Responses/ArtistResponse.cs`, `ArtistMapping.cs`, `frontend/src/features/artists/artistsApi.ts`,
`ArtistDetailPage.tsx`.

1. `UpdateArtistRequest` gains `string? Bio = null`. PUT keeps full-replacement semantics: the handler sets
   `artist.Bio = string.IsNullOrWhiteSpace(req.Bio) ? null : req.Bio.Trim()`. The frontend always sends the current
   bio.
2. Validator: `Bio` max 2000 characters (the column); no control characters other than `\n` (and `\r\n`, normalised
   to `\n` in the handler). Message: "Your bio can be up to 2,000 characters."
3. `ArtistResponse` gains `string? Bio`, `string? ProfileImageUrl`, `string? HeaderImageUrl` (the last one exists after
   P3; add it in P3 if you prefer, but before P4). Keep `AvatarUrl` in the record for now (CP1).
4. Frontend edit form: a `Textarea` "Bio" with a live counter `n / 2000` (`aria-describedby` on the counter), plain
   text only, rendered on the owner page with `whitespace-pre-line`. The zod schema mirrors the validator.
5. Tests: validator unit tests (2000 ok, 2001 refused, control character refused, blank becomes null); integration:
   owner sets a bio and it appears in the public creator payload and the SEO description; Vitest: the counter, the
   2000 limit message, and that the form sends `bio`.

**Help (definition of done):**
- `helpContent.ts`, article `creator-profile`: summary "Your profile holds your name, photo, header image, bio and the
  address of your public page."; step 3 becomes "Change your name, bio or public profile address (the last part of
  your page's link), then click \"Save Changes\"."; add keywords `bio`, `about`.
- `user-manual/index.html`, `<section id="creator-profile">`: the same summary and step.
- Tour: covered in P4 (one change for the whole editor).

**Benchmark:** Beatport (bio through Greenroom), SoundCloud (profile description, edited from the profile page) and
Bandcamp (artist bio) all let artists write a bio; Bandcamp caps it at 400 characters, SynthCrate keeps the existing
2000.

## P3. Profile photo and header image, backend (CP1–CP5, CP7, CP8)

**New files** (feature folder `Application/Artists/Images/`): `ProfileImageKind.cs` (enum `Photo`, `Header`),
`ProfileImageKeys.cs`, `ImageSniffer.cs`, `ProfileImageOptions.cs`, `ProfileImageCommands.cs` (three commands and
handlers), validators in `Application/Artists/Validators/`; contracts `StartProfileImageUploadRequest`,
`StartProfileImageUploadResponse`, `CompleteProfileImageUploadRequest`.

1. **Migration** `AddArtistHeaderImageUrl`: `Artist.HeaderImageUrl` `varchar(512)` nullable (CP2). Configure the max
   length in the entity configuration. No data change.
2. **`ImageSniffer`** (no package; model on `AudioSniffer`): JPEG `FF D8 FF`, PNG `89 50 4E 47 0D 0A 1A 0A`, WebP
   `RIFF....WEBP`. Returns `SniffedImage(Format, ContentType, Extension)` or null. `PrefixLength = 65536`.
   `ContainsLocationOrCameraMetadata(ReadOnlySpan<byte>)` returns true for a JPEG APP1 segment `FF E1 ?? ?? "Exif\0\0"`,
   a PNG `eXIf` chunk, or a WebP `EXIF` chunk within the prefix. Unit tests for each format, a GIF and an SVG (refused),
   and each EXIF form.
3. **`ProfileImageKeys`**: `Incoming(Guid artistId, string ext)` and `Final(Guid artistId, ProfileImageKind kind,
   string ext)` per CP3; `OwnedPrefix(Guid artistId)` = `images/creators/{artistId:N}/`. Unit test: keys contain only
   hex, `/`, `.` and the fixed words.
4. **`ProfileImageOptions`** bound from `ProfileImages` (`MaxBytes` = 5 MB default), registered like `UploadOptions`.
5. **Start** `POST /api/v1/artists/{id}/images/{kind}/upload`, `CreatorAndAbove`, `RequireRateLimiting("upload-presign")`.
   Body `{ contentType }` (`image/jpeg` | `image/png` | `image/webp`, validator). Handler: `OwnershipGuard.LoadOwnedArtistAsync`
   (404), `EnsureNotSuspended` (403), build the incoming key, `r2.GeneratePresignedUploadUrlAsync(key, contentType)`.
   Response `{ uploadUrl, uploadId, contentType, expiresAt, maxBytes }` where `uploadId` = `{guid:N}.{ext}`. Never
   log `uploadUrl`.
6. **Complete** `POST /api/v1/artists/{id}/images/{kind}/complete`, `CreatorAndAbove`,
   `RequireRateLimiting("upload-complete")`. Body `{ uploadId }`, validator `^[0-9a-f]{32}\.(jpg|png|webp)$`. Handler,
   in order:
   1. ownership (404), suspension (403);
   2. `HeadAsync(incoming)`: null → 400 "We didn't receive the image. Try again.";
   3. size 0 or over `MaxBytes` → delete incoming, 400 "That image is {x} MB; the most allowed is 5 MB.";
   4. `ReadPrefixAsync` + `Sniff`: null, or sniffed extension ≠ the `uploadId` extension → delete incoming, 400
      "Only JPEG, PNG or WebP images can be used.";
   5. `ContainsLocationOrCameraMetadata` → delete incoming, 400 "This image contains camera or location data. Upload it
      through SynthCrate's photo button, which removes that data.";
   6. `CopyAsync(incoming, final)`, `DeleteAsync(incoming)`;
   7. set `ProfileImageUrl` or `HeaderImageUrl` to `r2.GetPublicUrl(final)`, `UpdatedAt`, `SaveChangesAsync`;
   8. delete the replaced object per CP5;
   9. return `ArtistResponse`. The command implements `IAuditableCommand` (CP8).
7. **Remove** `DELETE /api/v1/artists/{id}/images/{kind}`, `CreatorAndAbove`, `RequireRateLimiting("upload-complete")`.
   Ownership (404), suspension (403); null the column, save, delete the object per CP5; `IAuditableCommand`. Removing
   an image that isn't set is a no-op 200.
8. Route constraint `{kind:regex(^(photo|header)$)}`; map to `ProfileImageKind` in the endpoint (no logic beyond the
   mapping). A validator on each command (artist id not empty, kind defined, body rules).
9. **SEO and public payloads:** creator SEO payload passes `a.ProfileImageUrl` as `image` to `JsonLd.MusicGroup` and as
   the og:image to `Payload(...)` (default image when null). `PublicCreatorResponse` gains `string? HeaderImageUrl`.
10. **`StoredObjectReferenceReader`:** add `HeaderImageUrl` to sources 9-10 (rename the comment to 9-11) and add the test
    in `StoredObjectReferenceReaderTests`.
11. Serilog: one Information line on a completed upload (`ArtistId`, `Kind`, `SizeBytes`, `Format`) and one Warning on
    each refusal reason (no URL, no key, no bio).

**Tests:**
- Unit: `ImageSniffer`, `ProfileImageKeys`, validators, the CP5 prefix rule.
- Integration (the `InMemoryR2Service` fake that `UploadEndpointTests` registers as `IR2Service`): start → complete happy path for photo and header (the
  column is set, the incoming object is gone, the final object exists, an audit row exists); each refusal (missing,
  too big, wrong type, extension mismatch, EXIF) deletes the incoming object and leaves the column unchanged; replace
  deletes the old owned object but not a foreign URL; remove; **another creator gets 404** on start, complete and
  remove; a listener gets 403 from the policy; a suspended owner gets 403; an admin succeeds on any profile; the public
  creator payload and SEO payload carry the photo and header.
- Re-run the orphan-sweep tests.

**Help:** no Help change in this phase (no UI yet); P4 carries it.
**Benchmark:** SoundCloud limits profile images to 2 MB and uploads them only from the website; Spotify for Artists
accepts up to 20 MB. SynthCrate's 5 MB server cap sits between them, and the browser resize keeps real uploads well
under 1 MB. Sniffing by magic bytes and ids-only keys match SynthCrate's own audio rules (risk-areas P3.1).

## P4. The editor UI (owner page)

**Files:** `frontend/src/features/artists/artistsApi.ts`, new `features/artists/components/ProfileImageEditor.tsx`,
new `features/artists/prepareProfileImage.ts`, `ArtistDetailPage.tsx`, tests in `features/artists/__tests__/`.

1. `artistsApi`: `ArtistResponse` gains `bio`, `profileImageUrl`, `headerImageUrl`; mutations
   `startProfileImageUpload`, `completeProfileImageUpload` (invalidates `Artist`), `removeProfileImage` (invalidates
   `Artist`).
2. `prepareProfileImage(file: File, kind: "photo" | "header"): Promise<Blob>`: refuse anything that isn't
   `image/jpeg|png|webp` or is over 20 MB before reading it; `createImageBitmap(file, { imageOrientation:
   "from-image" })`; center-crop to 1:1 (photo) or 4:1 (header); draw onto a canvas of at most 800×800 or 2400×600
   (never upscale); `canvas.toBlob(..., "image/jpeg", 0.88)`. Isolated in its own module so tests can mock it (jsdom
   has no canvas).
3. `ProfileImageEditor` (one component, `kind` prop), shown in the Profile tab when `isOwnProfile || isAdmin`:
   - current image (photo round, header 4:1) or the empty state ("No photo yet" / "No header image yet");
   - "Upload photo" / "Upload header" button (a real `<button>` opening a hidden file input; label in name for WCAG
     2.5.3), then prepare → start → PUT via the existing XHR helper with progress → complete;
   - states: preparing, uploading (progress bar with `aria-valuenow`), saving, error (the server's message, or "Upload
     failed. Try again."), success toast;
   - "Remove" with a confirm dialog (destructive action): "Remove your profile photo? Your public page will show your
     initials instead.";
   - an `aria-live="polite"` status line; works at 360 px wide.
4. The owner-page `Avatar` shows `profileImageUrl` (`AvatarImage`) with the initials fallback.
5. Tests (Vitest + MSW): loading, empty, error and success states for each kind; the confirm dialog on remove;
   `prepareProfileImage` mocked; a server refusal message is shown; the controls are absent for a non-owner non-admin
   view. Playwright (both projects; the suite mocks the API with `page.route`, as `risk-areas-flows.spec.ts` does for
   the audio upload): a creator picks a small PNG fixture as their photo, the mocked start/PUT/complete succeed, and the
   photo shows on the owner page; a mocked refusal shows its message.

**Help (definition of done):**
- `helpContent.ts`, article `creator-profile`: add steps "To add a photo or header image, click \"Upload photo\" or
  \"Upload header\" and pick a JPEG, PNG or WebP file. Photos are cropped to a square, headers to a wide strip." and
  "To take one down, click Remove."; add the warning "Location and camera data in your photo are removed before it's
  uploaded."; keywords `photo`, `picture`, `avatar`, `header`, `banner`, `image`.
- `user-manual/index.html`, `<section id="creator-profile">`: the same steps and warning.
- Tour `creatorTour.ts`, step 1 ("Your profile"): body "Your public profile lives here: your photo, header image, bio
  and linked social accounts." No new step (the existing target `creator-profile-nav` still fits).

**Benchmark:** Spotify for Artists (avatar plus header), SoundCloud (circular avatar plus header, edited on the profile)
and Bandcamp (profile picture plus a 975-px header) all pair a square photo with a wide header, the layout chosen here.
Deliberate divergence: no interactive cropper yet (open item in §2).

## P5. Public creator page

**Files:** `features/public/components/PublicCreatorPage.tsx`, its test, `publicApi.ts`.

1. `PublicCreatorResponse` type gains `headerImageUrl`. When set, render it above the existing header as a 4:1 banner
   (`aspect-[4/1] w-full rounded-lg object-cover`, `alt=""`, decorative, `loading="eager"`), using `ImageWithFallback`
   so a broken image collapses instead of showing a broken icon. No banner when null (no empty box).
2. Check the deployed Content-Security-Policy (wherever the frontend's CSP is set: nginx config, meta tag or API
   headers) allows images from the configured public image address. If it doesn't, record it in the run report as a
   finding; don't change CSP in this run.
3. Tests: banner shown with a header URL, absent without one, photo and bio still shown; the crawler shell / SEO tests
   still pass with the new og:image.

**Help (definition of done):**
- `helpContent.ts`, article `creator-page`: summary "Each creator has a public page with their photo, header image, bio,
  tracks, releases and any social accounts they've linked."
- `user-manual/index.html`: the matching section for the public creator page.
- Tour: no change (no new public control).

**Benchmark:** every peer's artist page leads with the artist's image (Beatport, SoundCloud, Bandcamp, Spotify).
Using the photo as og:image and JSON-LD `image` gives creator links a real preview, which matters for SEO, the main
traffic lever.

## P6. Records

- Decisions Log rows: PD29 ("Phi (decision form, 2026-12-01 02:23)") and CP1–CP8 ("Desktop spec, D16; built by
  Claude Code"), plus any decision Code takes on the way, with its reason.
- Feature Module Map: the Artists row gains the image endpoints and `Application/Artists/Images`.
- `docs/claude/backend.md` / `frontend.md`: a short note on the profile-image flow if those docs list upload flows.
- Copy this prompt to `docs/claude/overnight-prompt-creator-profile-editor-2026-12-01.md`.

---

## 5. Do not build blind (specified, not built)

- **Server-side re-encoding** (ImageSharp or similar): strips all metadata and normalises dimensions; needs a package
  and a licence decision (§2 open).
- **Interactive cropper**: needs a package or a large component; center crop until Phi asks.
- **Image moderation queue / automatic nudity or likeness checks**: the existing report flow (`CreatorProfile`
  target) and admin removal through the same endpoints cover it for now; an automatic check is a vendor decision.
- **"In the style of <named artist>" or likeness rules for photos**: Legal's decision (impersonation policy).
- **Dropping `AvatarUrl`**: a later cleanup migration (CP1).
- **Release cover art**: `Release.CoverObjectKey` exists and nothing writes it either. It's a separate gap; record it
  in the run report as a follow-up for Desktop. Don't build it here.

## 6. Close

1. Self-check:
   - [ ] Build, unit, integration, `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both
         projects: all green.
   - [ ] Every new endpoint has a policy, a validator and a 404 integration test for another user.
   - [ ] `GET /api/v1/artists/{id}` returns 404 to a listener and to another creator (P1).
   - [ ] No storage key contains user text; `git grep -n "images/creators" -- 'SynthCrate.*/*.cs'` shows keys built
         only in `ProfileImageKeys`.
   - [ ] No PII, presigned URL or key with credentials in any log line added by this run.
   - [ ] `StoredObjectReferenceReader` reads `HeaderImageUrl`, with its test.
   - [ ] No do-not-touch drift (`git diff main --stat` shows nothing under §3's paths except the listed files).
   - [ ] Help: `creator-profile`, `creator-page`, user manual and the creator tour step updated as listed.
2. Commits (Conventional Commits, scope = feature folder), for example:
   - `fix(artists): restrict artist reads to the owner and admins, refuse suspended profile edits`
   - `feat(artists): let creators write a bio`
   - `feat(artists): profile photo and header image uploads with sniffing and size caps`
   - `feat(artists): profile image editor on the creator page`
   - `feat(public): header image on the public creator page`
   - `docs(artists): record the creator profile editor`
3. Run report `docs/claude/run-report-creator-profile-editor-2026-12-01.md`: phases, test counts, findings (CSP,
   release covers), open items (re-encoding licence, cropper).
4. GitHub per the header: push `feat/creator-profile-editor`, open the PR (summary, no closing keywords), merge on green
   **only with Phi's go-ahead for this run**; otherwise leave it local and say so.
5. Refresh `claude-shared\handoffs\handoff-2026-11-30.md` (new block, real time): state of `main`, the PR, findings,
   "Phi still needs to". Append `claude-shared\log.md` lines. Write
   `claude-shared\handoffs\code-report-creator-profile-editor-2026-12-01.md` with a README row for Desktop, and give Phi
   a short report to paste to Desktop.
