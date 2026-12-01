# Run report: creator profile editor (D16, 2026-12-01)

Prompt: `docs/claude/overnight-prompt-creator-profile-editor-2026-12-01.md` (Desktop's D16, PD29). Run by Claude Code on
2026-12-01, about 03:25–11:35 (Europe/Paris; the session paused for several hours after 04:35, during the final Playwright fix), autonomously, right after D15. Branch `feat/creator-profile-editor` from
`main` `72524bd` (the D15 merge commit). **GitHub: none.** Phi gave no go-ahead for D16, so everything is committed
locally, not pushed, no PR: **waiting for Phi's go-ahead**.

**Update (D17, recorded in D22):** pushed with Phi's go-ahead (PD30); PR #38 merged on 8/8 green, merge commit
`353edcb`.

**Result:** creators (and admins acting on a profile) can write a bio and set or remove a profile photo and a header
image. Uploads follow the audio pattern (ids-only keys, server-side sniffing, 5 MB cap, EXIF refused; the browser crops,
resizes and re-encodes to JPEG first). Two authorization gaps on the same endpoints are closed first: the private artist
read is owner-or-admin only, and a suspended creator can no longer edit their profile. The public creator page shows the
header banner, and the photo becomes the creator's og:image and JSON-LD image.

## Checklist

- [x] 0.1 Live state: tree clean; `main` = `origin/main` = `72524bd` (D15 merged PR 37); no open PRs
- [x] 0.2 Branch `feat/creator-profile-editor` from up-to-date `main`
- [x] 0.3 Baseline green: build 0 warnings; unit 1866; integration 345; format clean (see Deviations); `tsc -b`; lint
      0 errors / 7 warnings; Vitest 1432; Playwright 172 (both projects, `PLAYWRIGHT_PORT=5098`)
- [x] P1 Authorization gaps (CP6, CP7): commit `7e64d12`
- [x] P2 Bio: backend in `69d3164`, UI in `03f3edd`
- [x] P3 Photo and header backend (CP1–CP5, CP7, CP8): `69d3164`
- [x] P4 Editor UI: `03f3edd`
- [x] P5 Public creator page: `0c17712`
- [x] P6 Records: this report, Decisions Log, Module Map, `backend.md`, prompt copy (docs commit); e2e spec fixes `ffe3f4f`
- [x] Close: self-check below; handoff, code report, `claude-shared\log.md` (outside the repo)

## What was built

**P1 (CP6, CP7).** `GetArtistHandler` loads through `OwnershipGuard.LoadOwnedArtistAsync`: anyone but the owner or an
admin gets 404 (listeners too; the policy stays `ListenerAndAbove`). `UpdateArtistHandler` calls
`CatalogOwnershipGuard.EnsureNotSuspended` after the ownership load. The frontend already showed "Creator not found."
on a 404 (tested), so no UI change.

**P2.** `UpdateArtistRequest.Bio` (optional, full replacement: blank clears, CRLF stored as LF, trimmed); validator: at
most 2,000 characters ("Your bio can be up to 2,000 characters."), no control characters except line breaks.
`ArtistResponse` gains `Bio`, `ProfileImageUrl`, `HeaderImageUrl`. The edit form has a Bio textarea with a live
`n / 2000` counter (`aria-describedby`); the Profile tab shows the bio with `whitespace-pre-line`.

**P3.** `Application/Artists/Images`: `ImageSniffer` (JPEG/PNG/WebP magic bytes; EXIF detection by walking JPEG
segments, PNG chunks and WebP chunks within a 64 KiB prefix), `ProfileImageKeys`, `ProfileImageOptions`
(`ProfileImages:MaxBytes`, 5 MiB), `ProfileImageCommands` (start, complete, remove), validators. Endpoints on
`ArtistEndpoints`: `POST /api/v1/artists/{id}/images/{photo|header}/upload` (`upload-presign`), `/complete`
(`upload-complete`), `DELETE /api/v1/artists/{id}/images/{photo|header}` (`upload-complete`), all `CreatorAndAbove`, kind
constrained by route regex. Migration `AddArtistHeaderImageUrl` (`varchar(512)`, nullable). Complete: ownership (404),
suspension (403), HEAD (missing → "We didn't receive the image. Try again."), size (0 or over the cap → refused,
staging deleted), sniff + declared-extension match, EXIF refusal, copy to the final key, delete staging, set the column,
save, then delete the replaced object only if it is under the creator's own prefix (CP5). Set and remove are audited
(CP8). Creator SEO payload: photo as JSON-LD `image` and og:image; `PublicCreatorResponse.HeaderImageUrl`.
`StoredObjectReferenceReader` reads `HeaderImageUrl` (source 13). `AvatarUrl` is documented obsolete.

**P4.** `artistsApi`: new fields and three mutations. `prepareProfileImage` (type and 20 MB guards before reading,
`createImageBitmap` with `imageOrientation: "from-image"`, center crop to 1:1 or 4:1, scale down to 800×800 or
2400×600 without upscaling, `toBlob("image/jpeg", 0.88)`). `ProfileImageEditor` (one component per kind): current image
or empty state; a real "Upload photo"/"Upload header" button opening a hidden file input; preparing, uploading (progress
bar with `aria-valuenow`, Cancel), saving, error (server message or "Upload failed. Try again."), success toast; Remove
with a confirm dialog; polite live status; unsaved-upload guard. Shown when `isOwnProfile || isAdmin`. The page avatar
shows the photo with the initials fallback. `putWithProgress` moved to `shared/utils` (used by the audio upload too).

**P5.** `PublicCreatorPage` renders the header as a decorative 4:1 banner (`alt=""`, eager) through
`ImageWithFallback` with `fallbackClassName="hidden"`, so a broken image collapses; nothing is drawn without one.

## Tests

| Suite | Baseline | Final | New |
|---|---|---|---|
| Unit | 1866 | 1924 | 58: sniffer per format, GIF/SVG/WAV refused, each EXIF form and false positives, keys, CP5 rule, validators (incl. path-traversal upload ids), bio validator and handler, suspended update, GetArtist ownership, reference reader source 13 |
| Integration | 345 | 372 | 27: P1 (another creator and listener 404 on the read, owner and admin succeed, suspended owner 403 and nothing changes, admin on a suspended profile succeeds); P3 happy path per kind (column set, staging gone, final exists, audit row), start presigns an ids-only key, other types refused, missing upload, each refusal (too big, wrong type, extension mismatch, EXIF) deletes staging and leaves the column, invalid upload id, replace deletes the old owned object but not a foreign one, remove + no-op remove audited, another creator 404 on start/complete/remove, listener 403 / anonymous 401, unknown kind 404, suspended owner 403, admin on any profile, public and SEO payloads carry photo, header and the bio the owner saved through `PUT` |
| Vitest | 1432 | 1456 | 24: editor states (empty, image, upload per kind, progress, server refusal, PUT failure, preparation refusal, remove confirm/cancel), bio counter/limit/payload, bio display and avatar photo, editor visibility, `prepareProfileImage` guards and crop maths, public banner shown/absent |
| Playwright (both projects) | 172 | 176 | 4: real-browser photo upload whose PUT body is a JPEG (the re-encode ran) and a refusal message, each in light and dark |

Also: build 0 warnings / 0 errors; `dotnet format --verify-no-changes` clean; `tsc -b` clean; lint 0 errors, 7 warnings
(the same 7 as the baseline). The orphan-sweep tests (unit `OrphanedObjectSweepJobTests`, integration
`StoredObjectReferenceReaderIntegrationTests`) are in the suites above and pass.

## Self-check (§6)

- [x] All suites green (above).
- [x] Every new endpoint has a policy, a validator and a 404 integration test for another creator.
- [x] `GET /api/v1/artists/{id}` returns 404 to a listener and to another creator.
- [x] No storage key contains user text: `git grep -n "images/creators" -- 'SynthCrate.*/*.cs'` shows the key root only in
      `ProfileImageKeys` (plus one comment in `StoredObjectReferenceReader`).
- [x] The two new log lines carry artist id, kind, size, format or a reason code: no PII, URL or key.
- [x] `StoredObjectReferenceReader` reads `HeaderImageUrl`, with unit tests (live and soft-deleted row).
- [x] No do-not-touch drift: `git diff main --stat` over `Application/Files`, `FileEndpoints`, `SocialEndpoints`,
      `Application/Social`, `IAudioStorage`, `R2AudioStorage`, `Application/Uploads`, `.env`, `docs/infra`, `k8s`,
      `.github`, the dormant modules and `SubscriptionGatedButton` is empty.
- [x] Help: `creator-profile` and `creator-page` articles, the user manual's two sections and the creator tour's first
      step updated as listed.

## Deviations

1. **Refusals are 422, not 400** (CP9): `BusinessRuleViolationException`, as the audio upload. Messages as specified.
2. **Reference reader source 13, not "9-11"** (CP10): 11 is `Studio.CoverImageUrl`.
3. **A no-op remove is audited with `hadImage: false`** (CP11).
4. **Commits**: P2's backend went in with P3's (`69d3164`) and P2's UI with P4's (`03f3edd`), because they share files
   (`UpdateArtistCommand`, `ArtistDetailPage`). P1 and P5 are their own commits as suggested.
5. **Baseline format check**: I started editing `GetArtistQuery.cs` while the baseline's `dotnet format` was running, so
   that run reported end-of-line errors in that one file (my LF-ended edit). Build, unit and integration ran on binaries
   built before any edit, so the baseline stands; every later format check is clean.
6. **The bio integration test** writes the bio through `PUT` and reads it back from the public and SEO payloads in the
   same test as the photo and header (one host with both endpoint groups), rather than a separate test.
7. **Two existing e2e specs adjusted** (their own commit, `test(artists)`), after the first full Playwright run had 4 failures (2 tests ×
   2 colour schemes), both caused by the profile page growing taller:
   - `artist-profile-page.spec.ts` "Edit is never hidden" (1280×420) failed intermittently. Root cause, found by
     instrumenting `scrollTo`/`scrollIntoView`/`focus`: React Router's `ScrollRestoration` restored `scrollY` 228 on the
     fresh document `page.goto` loads after sign-in. Every fresh load's location key is `"default"`, so it reused the
     position the sign-in page had when the test clicked "Sign in" at 420 px. Before D16 the page was too short to scroll
     that far, so Edit stayed partly visible. Fix: the spec clears `react-router-scroll-positions` at the start of each
     document (`addInitScript`). Scrolling to 0 after load was tried first and didn't hold (the restore can land later).
     48/48 over three repeats afterwards.
   - `accessibility.spec.ts` "toasts paint the After Hours palette": the edit form (now with the bio) is taller than
     720 px, and the fixed cookie banner covered "Save Changes" at the bottom of the page. Fix: that test accepts cookies
     up front, as the other flows that click low on a page do (`openOwnProfile`, shared by other axe scans, is unchanged).

## Findings (flagged, not fixed)

1. **CSP**: the frontend's nginx config sets only `frame-ancestors` (`frontend/nginx.conf.template`); there is no
   `img-src` or `default-src`, so images from the r2.dev / public bucket address load. That is fine for this feature, but
   it also means there is no content-restricting CSP at all (scripts, styles, connections), which is below the usual
   standard for a public site. A CSP is its own change (it must allow the public image address, the API, Sentry if
   used, and the embed rules). Not changed in this run.
2. **Release cover art**: `Release.CoverObjectKey` exists and nothing writes it, the same gap as the profile photo was.
   Follow-up for Desktop.
3. **Shared rate limit** (CP12): image start shares `upload-presign` (10/hour) with the audio start.
4. **Scroll restoration leaks between pages on a fresh load** (pre-existing, `router.tsx` `<ScrollRestoration />` with the
   default key): every full document load has the location key `"default"`, so a hard navigation (typing a URL, an
   external link) in a tab where another page was scrolled can open the new page scrolled down. A fix is a `getKey` that
   uses the pathname when the key is `"default"`; not changed here (out of scope), only the test was isolated from it.
5. **The cookie banner covers the bottom of a page** until consent (pre-existing, already a run-skill gotcha): on a
   720 px screen it now hides the profile form's "Save Changes" until the visitor scrolls past or accepts. Related to WCAG
   2.4.11 (focus not obscured). A fix is bottom padding equal to the banner while it shows.

## Open items (for Phi)

1. **Server-side re-encoding** (strips every kind of metadata, normalises dimensions) needs an image library; the usual
   one, SixLabors.ImageSharp, has a split licence: a Finance/Legal decision. Not added. Until then the EXIF refusal is the
   server-side guard; XMP metadata isn't inspected.
2. **Interactive cropper**: not built; center crop only. Possible follow-up.
3. Image moderation (automatic checks) and likeness rules stay with the existing report flow (`CreatorProfile` target)
   and Legal, as the spec says. `AvatarUrl` drop is a later migration.
4. ~~**GitHub**: push `feat/creator-profile-editor`, open the PR, merge on green, only with Phi's go-ahead.~~ Done in
   D17: PR #38, `353edcb`.

## Help surfaces

- `frontend/src/features/help/helpContent.ts`: `creator-profile` (summary, step 3, two new steps, location-data warning,
  keywords `bio`, `about`, `photo`, `picture`, `avatar`, `header`, `banner`, `image`); `creator-page` (summary).
- `frontend/public/user-manual/index.html`: `#creator-profile` (lede, steps, note) and `#creator-page` (lede).
- `frontend/src/features/help/tours/creatorTour.ts`: step 1 body.

## Verify locally

```bash
git log --oneline main..feat/creator-profile-editor
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
cd frontend && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm exec vitest run
PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test
# By hand (app running, dev sign-in as the demo creator): My profile → Upload photo / Upload header / Edit → Bio;
# then the public page /artist/<slug> shows the banner. Uploads go to synthcrate-dev-public (CF3 CORS allows PUT).
git grep -n "images/creators" -- 'SynthCrate.*/*.cs'
```
