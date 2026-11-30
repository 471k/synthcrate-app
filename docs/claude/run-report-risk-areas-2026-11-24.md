# Run report: risk-areas hardening (started 2026-11-27)

**Prompt:** `docs/claude/overnight-prompt-risk-areas-2026-11-24.md` · **Branch:** `feat/risk-areas-hardening`, created
from `chore/pre-run-cleanup` at `f03d284` (runbook `overnight-runbook-2026-11-27.md` stage 5.1: the cleanup is not on
`main`, so the branch was made first and section 0.1 took its resume path) · **Run by:** Claude Code, autonomous.
**Status:** DONE (2026-11-28). All phases complete; see P9 for the self-check, open decisions, known gaps and verify commands.

## Progress

- [x] P0 Gates (no code)
- [x] P1 Foundations
- [x] P2 AI provenance
- [x] P3 Upload abuse
- [x] P4 Play-count and chart fraud
- [x] P5 Impersonation, rights claims, takedowns
- [x] P6 Catalog-scale SEO
- [x] P7 Audio cost
- [x] P8 Accessibility, states, confirmations, end-to-end
- [x] P9 Close
- [x] Post-run review fixes (2026-11-28, before the PR)

## 0.1 Git

`git status --porcelain` was empty (no checkpoint). `git fetch origin` ran. `feat/risk-areas-hardening` already
existed (created by the runbook from the cleanup branch), so section 0.1 checked it out (resume path) and did not
branch from `main`. `main` is at `5193207` (the extraction squash merge); this branch carries the six pre-run cleanup
commits on top. Merging the cleanup into `main` is Phi's call. Not pushed (CLAUDE.md allows no push of feature
branches in this run; the runbook allows only the stage-2 push).

## P0. Gates

Read: `CLAUDE.md`, `docs/claude/{backend,frontend,database,conventions,architecture}.md`, the template-reuse audit,
the overnight prompts, the extraction and pre-run cleanup run reports.

- **Resume check:** no `run-report-risk-areas-*.md` existed. Fresh start.
- **G1: passes.** `grep -rIl "TenantEntity" --include=*.cs . | wc -l` → `0`. `grep -rIl "StudioId" --include=*.cs .`
  → 151 files. 147 of them are on the extraction run report's "Studio-keyed code kept dormant" list. The other four
  are migration files (`20261127170553_InitialBaseline.cs`, `20261127170553_InitialBaseline.Designer.cs`,
  `20261127170616_HangfireSchema.Designer.cs`, `AppDbContextModelSnapshot.cs`), which the list's own header excludes
  ("Every `.cs` file still containing `StudioId` (migrations excluded)"). No list entry is missing from the grep.
- **G2: passes.** Decisions Log: tenancy "global catalog + ownership guards" (2026-11-24, Phi); soft delete "keep a
  non-tenant `DeletedAt` global query filter" (2026-11-27, Phi). Neither was added by this run.
- **G3: passes.** Baseline at `f03d284`, the same code as the pre-run cleanup's final verification:
  - `dotnet build SynthCrate.slnx -c Release --no-incremental`: 0 errors, **0 warnings**;
  - unit **1,601**, integration **244**, all green;
  - frontend `tsc -b` clean, lint 0 errors / 7 warnings (React Compiler "incompatible library" on react-hook-form
    pages), vitest **1,391 in 128 files**.
- **Package-manifest baseline (P0.6).** `git diff --stat main -- '*.csproj' 'package.json' 'pnpm-lock.yaml'` is **not
  empty at the start**: it shows `SynthCrate.Infrastructure.csproj` with the pre-run cleanup's two flagged security
  pins (MySqlConnector 2.6.1, System.Data.SqlClient 4.4.0 → 4.8.6), because that branch is not on `main`. **Deviation:**
  the end-of-run check is "no manifest change beyond those two pins" (`git diff --stat f03d284 -- …` empty).

### Verified facts (section 5)

| Item | Live state |
|---|---|
| `OwnershipGuard` | `SynthCrate.Application/Common/Guards/OwnershipGuard.cs`. `public static T EnsureOwned<T>(T? row, Func<T, Guid?> ownerUserId, ICurrentUser user, string entityName, object id) where T : class` throws `NotFoundException` unless admin or owner; `LoadOwnedArtistAsync(IQueryable<Artist>, Guid, ICurrentUser, CancellationToken)`; `EnsureOwnsArtistAsync(IAppDbContext, Guid, ICurrentUser, CancellationToken)`; `AdminRole = "admin"`. |
| `PlanLimitBehavior`, `IPlanLimitService` | `Application/Common/Behaviors/PlanLimitBehavior.cs` checks `IQuotaCheckedCommand.QuotaType` via `IPlanLimitService.EnsureWithinLimitAsync(QuotaType, ct)`. `Infrastructure/Services/PlanLimitService.cs` is **still studio-keyed** (its doc says "current tenant", and it has studio overloads). P3 must rekey to the creator. |
| `ConductReports` | `Domain/Entities/ConductReport.cs`, `Application/ConductReports`, `ConductReportEndpoints` under `/api/v1/platform/conduct-reports`. No filing command (Module Map). P5 adapts it into `ContentReport`. |
| `AuditLogBehavior`, `IAuditableCommand`, `AuditLogEntry` | `Domain/Interfaces/IAuditableCommand.cs`: `string AuditAction { get; }`, `string AuditTargetType { get; }`, `Guid AuditTargetId { get; }`; logged after the handler succeeds (`Application/Common/Behaviors/AuditLogBehavior.cs`). |
| R2 and **the presign route** | `IR2Service` has `GeneratePresignedUploadUrlAsync(objectKey, contentType, ct)`, `HeadAsync`, `CopyAsync`, `DeleteAsync`, `ListByPrefixAsync`. `GetPresignedUploadUrlHandler` (`Application/Files/Queries/GetPresignedUploadUrlQuery.cs`) builds `"{userId}/{folderPrefix}/{guid}.{ext}"`, where **`folderPrefix` is taken from the client's `ObjectKey`**. Pena e Artë's note is confirmed: the caller chooses a folder under their own prefix. P3 rewrites it for audio. |
| `IJobScheduler` | `Domain/Interfaces/IJobScheduler.cs`: only the three dormant trial/grace methods plus `CancelJob`. New jobs add methods. One-line-per-run convention in architecture.md "Jobs: one line per run". |
| Rate limiting | `API/Extensions/RateLimitingExtensions.cs`, Redis-backed `RedisFixedWindowRateLimiter`; policies `auth`, `public-write`, `public-booking`, `public-read`, `billing`; partition by IP (after forwarded headers) or user id. |
| `TrafficEvent` | Exists (`Domain/Entities/TrafficEvent.cs`). Page analytics only; not reused for plays. |
| Notifications | `INotificationService`/`NotificationService`, `NotificationLog`, `IRealtimeNotifier`/`RealtimeNotifier`. |
| Crawler shell | `frontend/nginx.conf.template`, `frontend/src/shared/seo/{siteRoutes,renderRouteHtml}.ts`. Sitemap: `Application/Public/Queries/GetSitemapUrlsQuery.cs`. No `EmbedPage` exists. |
| `useEffect` exceptions | `docs/claude/frontend.md` lists **no** approved data-fetching `useEffect` exception, so none may be used. |
| a11y tooling | `@axe-core/playwright` 4.13.0 and `@playwright/test` are already in `frontend/package.json`; `frontend/e2e/accessibility.spec.ts` exists. P8 uses these (no package flag needed). |
| a11y audit docs | None in `docs/claude/`. |
| Help | `helpContent.ts` article ids include `sign-up-creator`, `creator-profile`, `creator-portfolio`, `admin-overview`, `admin-audit-log`…; **there is no publishing or upload article** (no tracks exist yet), so P2's "edit the publishing article" maps to the new `creator-ai-provenance` article (recorded). Tours: `{listener,creator,labelManager,admin}Tour.ts`. |
| Routes and policies | All API groups are `/api/v1/<feature>`; admin endpoints live under `/api/v1/platform/...`. Policies: `ListenerOnly`, `ListenerAndAbove`, `CreatorAndAbove`, `LabelManagerOnly`, `AdminOnly` (`ExternalApiAccess` went with the external API). The prompt's proposed `/api/...` routes are mapped onto `/api/v1/...` and `/api/admin/...` onto `/api/v1/platform/...`. |

### Catalog inventory (P0.5)

- `Track`, `Release`, `Genre`: **absent**. P1 creates the minimum.
- `CreatorProfile`: **absent under that name.** The creator profile is `Artist` (`Domain/Entities/Artist.cs`):
  `UserId?`, `FirstName`, `LastName`, `Email`, `Slug?` (unique since the pre-run cleanup), `Bio`, `IsActive`,
  `DeletedAt`. **Decision:** adapt `Artist` in place ("adapt if present") instead of creating a parallel
  `CreatorProfile`. Renaming the entity and its table would churn every module for no behaviour, so the prompt's
  `CreatorProfile` means `Artist` throughout this run.

## P1. Foundations: done

**Built (backend).**
- **1.1 Catalog skeleton.**
  - `Domain/Entities/Release.cs`: `ArtistId`, `Title`, unique `Slug`, `Status`, `PreviousStatus`, `PublishedAt`,
    `CoverObjectKey`, `HiddenReason`, `TakenDownByDecisionId`, audit columns, `DeletedAt`.
  - `Domain/Entities/Track.cs`: `ReleaseId`, `ArtistId`, `Title`, unique `Slug`, `Status`, `PreviousStatus`,
    `GenreId`, `DurationMs`, `Original{ObjectKey,ContentType,Bytes,Sha256}`, `PublishedAt`, `FailureReason`,
    `HiddenReason`, `TakenDownByDecisionId`.
  - `Domain/Entities/Genre.cs`: `Name`, unique `Slug`, `ParentGenreId`.
  - `Artist` (= the prompt's `CreatorProfile`, adapted in place) gained `SuspendedAt`, `SuspensionReason`,
    `UploadTrustTier` (`New|Standard|Trusted`, default `New`), `AccountDeletedAt`, and the methods `Suspend`,
    `Unsuspend`, `SetUploadTrustTier`, `DetachFromAccount`. Its display name is the existing first + last name (no
    `DisplayName` column).
- **1.2 State machines** (entity methods, private setters):
  - `Track`: `BeginProcessing`, `MarkProcessed`, `MarkFailed`, `Publish`, `Hide`, `TakeDown`, `Restore`.
  - `Release`: `Publish`, `Hide`, `TakeDown`, `Restore`.
  - Rules for both: `Hide`/`TakeDown` store the replaced status, and `Restore` returns exactly it. Hiding a hidden
    row or taking down a taken-down row changes nothing, so the remembered status survives. Hiding a taken-down row
    throws. Invalid transitions throw `BusinessRuleViolationException` (a domain exception, 422).
  - **Test seam:** `Domain/Interfaces/IAudioProcessingGateway` with `NotConfiguredAudioProcessingGateway` (the
    default: the track stays `Uploaded`, one warning per process) and `DevAudioProcessingGateway` (straight to
    `Processed`, no renditions). They live in `Infrastructure/Services/AudioProcessingGateways.cs` and are
    registered from `Program.cs` by `AddAudioProcessing(builder.Environment)`. The allow-list is
    `IsDevelopment() || IsEnvironment("Testing")`; there is no "not production" test. Nothing calls the gateway
    until P3's upload completion. No test environment name existed in the API before, so `"Testing"` is new; the
    integration tests build their own hosts and do not depend on it.
- **1.3 Visibility.** `Application/Catalog/CatalogVisibility.cs` has `WherePubliclyVisible()` for `Track` (track and
  release `Published`, creator not suspended, no soft delete on any of the three), for `Release` and for `Artist`,
  plus `IsPubliclyVisible(Track)`. It never reads the account. Soft delete: `Release` and `Track` got the same
  non-tenant `DeletedAt` filter as the other soft-deleted entities (eight filters now; `CLAUDE.md`, `database.md`
  and `architecture.md` updated), and the rule also restates `DeletedAt`. `Application/Charts/ChartEligibility`
  composes the visibility rule; P4 adds the play-level parts.
- **1.4 Guards.** `Application/Common/Guards/CatalogOwnershipGuard.cs`: `LoadOwnedTrackAsync`,
  `LoadOwnedReleaseAsync` (built on `OwnershipGuard.EnsureOwned`; owner = `Artist.UserId`; 404 otherwise; admin
  passes; a detached profile is admin-only), `LoadCallersWritableArtistAsync` and `EnsureNotSuspended`. **Deviation:**
  one class instead of the prompt's `TrackOwnershipGuard` + `ReleaseOwnershipGuard`; same behaviour. No playlists
  exist, so there is no playlist guard.
- **Track and release writes.** The prompt names no create/edit commands, but the suspended-creator test (and P3/P8)
  need them, so they are the minimum: `POST/PUT /api/v1/creator/releases[/{id}]` and
  `POST/PUT /api/v1/creator/tracks[/{id}]` (`CreatorAndAbove`, validators, guard, `TimeProvider`). Slugs come from
  `Application/Seo/SlugGenerator` (P6.1's rules: FormD, no diacritics, ASCII, hyphens, max 80; built now because
  rows need a slug from creation) through `CatalogSlugs` (collision → `-{shortId}`; soft-deleted slugs stay reserved;
  approved `IgnoreQueryFilters()` rows added).
- **Suspension (Decisions Log 2026-11-27).** A suspended creator's own create/edit of tracks and releases, and the
  presigned upload (`GetPresignedUploadUrlHandler`), answer **403** with `CatalogOwnershipGuard.SuspendedMessage`.
  An admin is not refused.
- **1.5 Vocabulary.** `Domain/Moderation/{ModerationAction, ReportReason, ReasonCodes (ModerationGroundCode),
  ModerationTargetType, ModerationFlagType (+ ModerationFlagStatus)}` and `Domain/Plays/PlayExclusionReason` (the 13
  codes from P4.4). `ModerationFlag` entity and configuration (fields exactly as P5.1).
- **1.6 Docs.** AllowAnonymous rows added as *planned* (catalog reads, plays start/complete, reports); Module Map rows
  for Catalog and Account deletion; approved-usage rows; five Decisions Log rows.
- **1.7 Account deletion.** `POST /api/v1/account/delete` (`ListenerAndAbove`, `auth` rate limit, validator,
  `IAuditableCommand` "account.deleted"); a new `AccountEndpoints` so Auth code stays untouched.
  - Re-confirms the password through the existing `IIdentityService.LoginAsync`, which has no side effect beyond
    minting a token that is discarded.
  - **Deleted:** the Identity user, saved images, onboarding state, Help searches, in-app notifications to the
    account.
  - **Unlinked:** traffic events.
  - **Kept with the name dropped:** reviews (author shown as `"Deleted account"`, a placeholder), conduct reports
    (reporter name cleared), support threads, the audit log.
  - **Creator profile:** `DetachFromAccount` sets `UserId` null and `AccountDeletedAt`, and also clears its private
    contact email. Status, suspension and soft delete are untouched.
  - The row changes are tracked first and Identity's save commits them with the user deletion, on the same scoped
    context.
  - **Gap:** OAuth-only accounts (no password) can't self-delete. The "fresh OAuth sign-in" alternative needs an
    auth-time claim, which is Auth code and out of scope (§3). Help says to contact support.
- **Migration** `20261127174901_AddCatalogFoundations`: additive only (nullable columns plus `UploadTrustTier` with
  database default `'New'` on `artists`; new tables `genres`, `moderation_flags`, `releases`, `tracks` with FK
  indexes, unique slugs, status indexes, a non-unique `OriginalSha256` index). SQL reviewed. BOM removed (format
  rule).

**Built (frontend).** `features/account` has `accountApi` (RTK Query) and `DeleteAccountPage` at `/account/delete`:
- RHF + zod mirroring the validator;
- what goes and what stays shown up front;
- a Radix alert-dialog confirmation (cancel / Escape send nothing);
- the server's message on error, `LiveAnnouncement` while working, a 44 px button,
  `motion-reduce:animate-none` on the spinner.

On success it signs out and goes home. Entry points: the user menu "Delete account", and the listener sidebar
Account group.

**Tests.**
- Unit (+41 → 1,642):
  - transitions: `TrackStateMachineTests`, `ReleaseStateMachineTests`, `ArtistCreatorStateTests`, covering every
    transition, invalid ones, and `Restore` after `Hide`, after `TakeDown`, after a second `Hide`, after
    Hide→Restore→Hide, and Hidden→TakenDown→Hidden;
  - `SlugGeneratorTests`;
  - `CreatorCatalogHandlerTests`: owner create, slug collision, no profile → 404, other creator → 404 on each write,
    suspended → 403 on each write with nothing changed, admin edits a suspended creator's track, validators;
  - `DeleteMyAccountHandlerTests`;
  - `AudioProcessingRegistrationTests` (allow-list);
  - presign: suspended creator refused, no URL minted.
- Integration (+10 → 254, real MySQL):
  - `CatalogVisibilityIntegrationTests`: one row per hiding level, each excluded (track hidden, release hidden,
    creator suspended, track/release/creator soft-deleted, taken down, draft release, unpublished track); a detached
    profile stays visible; release and creator rules; chart eligibility composes the rule;
  - `CreatorCatalogEndpointTests`: another creator gets 404 on every owned write and nothing changes; owner and admin
    succeed; **a suspended creator cannot create or edit tracks or releases or upload** (403 with the message,
    nothing changed); anonymous 401, listener 403;
  - `AccountDeletionIntegrationTests` (real Identity store): a creator who deletes their account can't sign in,
    their saved images are gone, the user row is gone, the profile is detached, and their published track and release
    are still returned by the public rule under the same profile; a listener's deletion leaves no row with their user
    id except the kept review (name dropped) and conduct report (reporter name cleared).
  - New shared test helpers: `ApiTestHost` (real pipeline, named endpoint groups) and `CatalogSeed`.
- Frontend (+6 tests, +1 file → 1,397 in 129): `DeleteAccountPage.test.tsx` covers what is shown, password required,
  cancel sends nothing, confirm deletes + signs out + goes home, server error shown, keyboard (Enter opens, Escape
  closes).

**Definition of done.** Build green (0 warnings), all suites green. Public-query duplicate grep: no public catalog
handler exists yet outside `CatalogVisibility` (`git grep "Status == TrackStatus\|Status == ReleaseStatus" --
SynthCrate.Application` finds only `CatalogVisibility`).

**Help.**
- `helpContent.ts`: new article `account-delete` ("Delete your account: what goes and what stays").
- `user-manual/index.html`: section and index entry `#account-delete`.
- Tours: no change. No tour step targets the user menu or the listener Account group (`listenerTour.ts` has two
  steps: Discover nav, Help button).
- The rest of P1 is "no Help change" (zero user surface: entities, rules, guards, creator write endpoints with no UI
  yet).

**Benchmark note.** Bandcamp, SoundCloud and Spotify each let people delete their own account from settings behind a
confirmation; keeping the published work of a deleted creator account is the instructions' decision (§7.4), not a
peer convention, and is stated plainly in Help. Not re-searched in this session (time); flagged.

## P2. AI provenance: done

**Built (backend).**
- **2.1 Entities** (migration `20261127200353_AddTrackProvenance`, additive: four new tables, two seeded):
  - `Domain/Provenance/AiGenerator` (`ai_generators`): `Name`, unique `Slug`, `IsActive`, `SortOrder`. Seeded: Suno,
    Udio, Eleven Music (ElevenLabs), Mureka, AIVA, Soundraw, Other. Names verified by a web search on 2026-11-27
    ("best AI music generators 2026"): [SuperPrompt](https://superprompt.com/blog/best-ai-music-generators),
    [SoundGuys](https://soundguys.com/best-ai-music-generators-134781),
    [Curious Refuge](https://curiousrefuge.com/blog/best-ai-music-generator-2026),
    [Magnific](https://www.magnific.com/blog/ai-song-generator/). Several of the ranking pages are vendor-run;
    they were used for names only, not rankings.
  - `TrackProvenance` (`track_provenances`, PK = `TrackId`, cascade with the track): the prompt's fields exactly;
    `HumanEditing` is a flags int; `AiClassification` nullable and never computed (F15, D11d).
  - `AttestationWording` (`attestation_wordings`, PK = `Version`): version 0 seeded as the placeholder text of
    P2.1 with `IsPlaceholder = true` (F3).
  - History: **`TrackProvenanceHistory`** (`track_provenance_history`), an append-only snapshot on every save, plus
    an audit entry (`IAuditableCommand`). Both, because the audit row records that a save happened and the
    history row records what was declared and which wording was accepted.
  - No style-of-artist field, filter or scan (F4).
- **2.2 Rules.**
  - `Track.Publish(now, knownAttestationVersions)` refuses with a plain message when provenance is missing,
    incomplete or unattested, or attested at a version not on record.
  - `TrackProvenance.Declare` refuses "Other" without the tool's name.
  - `TrackProvenance.Attest(version, userId, now)` records the accepted version.
  - Saving checks the attestation version equals the current wording (else 422 "wording has changed").
  - **Deviation:** an admin who isn't the owner can correct the details but never attests for the creator: the
    existing attestation is kept, and a never-attested track stays unpublishable until its creator attests.
- **Publishing.** The prompt names the publish gate but no publish command, so `PublishTrackCommand` was added
  (audited, `track.published`). **Deviation:** publishing a track also publishes its release while that is a
  draft (a single goes live in one step); there is no separate release-publish endpoint.
- **2.3 Endpoints** (routes mapped onto `/api/v1`):
  - `GET /api/v1/ai-generators` and `GET /api/v1/tracks/{slug}`: anonymous, `public-read`. The track read composes
    `WherePubliclyVisible()`. Rows added to the AllowAnonymous table.
  - `GET/PUT /api/v1/creator/tracks/{id}/provenance`, `POST /api/v1/creator/tracks/{id}/publish`,
    `GET /api/v1/creator/tracks/{id}`, `GET /api/v1/creator/releases` (paginated): `CreatorAndAbove` +
    `CatalogOwnershipGuard` (404 to others; suspended owner 403).
  - Admin (`AdminOnly`, audited): `GET/POST /api/v1/platform/ai-generators`, `PUT .../{id}` ("Other" can't be
    deactivated), `GET/POST /api/v1/platform/attestation-wordings` (a new version is never a placeholder; versions
    are never edited).
- **2.5 Structured data.** `ProvenanceText.Summary` writes the plain-language sentence used on the page and, in P6,
  as the JSON-LD `description`.

**Built (frontend).** `features/tracks`:
- `CreatorCatalogPage` (`/creator/tracks`): create releases, add tracks; loading, error, empty states.
- `CreatorTrackPage` (`/creator/tracks/:id`): status, `ProvenanceForm`, publish.
- `ProvenanceForm`: RHF + zod mirroring the validator; `FormErrorSummary`; native, labelled `<select>`s and
  checkboxes (keyboard-operable); the placeholder marker; `LiveAnnouncement` on save; empty-generator state.
- `ProvenanceBadge` + `ProvenancePanel` on the public `PublicTrackPage` (`/track/:slug`), which also shows "removed"
  for a 410.
- `AiGeneratorsAdminPage` (`/platform/ai-provenance`): generator list (remove from list behind a confirmation) and
  the wording editor (publish behind a confirmation).
- Menu entries: creator "My Tracks", admin "AI Provenance".
- `/creator/*` added to the nginx noindex map; `track` added to the route-coverage test's public list.

**Tests.**
- Unit (+22 → 1,664): publish blocked without provenance, without attestation, with an unknown version; "Other"
  needs a name; history appended on re-attest; stale wording refused; inactive generator refused; another creator
  404; suspended 403; admin corrects but doesn't attest; validators; publish also publishes the draft release;
  generator admin rules; wording versioning. The P1 state-machine tests now attach provenance before publishing.
- Integration (+7 → 261): another creator 404 on provenance read/write/publish and on the track read; owner saves
  then publishes and the public page shows the provenance; a hidden track's page is 404; admin edits another
  creator's provenance (attestation kept); the generator list is public and excludes inactive; admin lists are
  admin-only; publishing without provenance answers 422 with the plain message.
- Frontend (+14 tests, +2 files → 1,411 in 131): form loading, error, empty list, validation, "Other" name, keyboard
  attestation and save, server error; public page found, 404, 410; catalog empty and error; admin confirmation
  (cancel and confirm) and placeholder marker.
- **Changed existing test:** `artistNavSections.test.tsx` pinned the old two-item creator menu; it now expects
  "My Tracks" first (an intended change, not a weakened assertion).

**Help.**
- `helpContent.ts`: new `creator-ai-provenance` (the publishing article, per P0's mapping), `listener-ai-labels`
  (everyone), `admin-ai-provenance`.
- `user-manual/index.html`: matching sections and index entries.
- Tours: `creatorTour.ts` gains "Your tracks" on the new My Tracks menu entry (creation, provenance and publishing).
  `adminTour.ts` gains "AI provenance". **Deviation:** no listener tour step on the badge. Tours point at menu
  entries, and listeners have no menu route to a track page yet, so the step would always be skipped. The badge
  is described in `listener-ai-labels`.

**Benchmark note.** Spotify's DDEX-style per-role AI credits are the model for the vocals/editing fields (prompt
P2 benchmark, not re-searched this session). SynthCrate diverges by having the creator declare, mandatory and
public, with no detector (F10).

## P3. Upload abuse: done

**Built (backend).**
- **3.1 Upload flow** (design choice D11c, staging → sniff → copy):
  - `POST /api/v1/creator/tracks/{id}/original-upload` (`CreatorAndAbove`, guard, suspended 403, rate limit
    `upload-presign`) checks `uploads_per_day`, `pending_uploads` and storage, builds
    `audio/incoming/{trackId:N}/{uuid}` from ids only, records an `UploadStart` (`upload_starts`) and returns a
    presigned PUT signed for `application/octet-stream`.
  - `POST .../original-upload/complete` (rate limit `upload-complete`) acts only on the latest key the server
    issued for that track.
    - It HEADs the object: missing means 422; over `Upload:MaxBytes` or empty means the object is deleted and 422.
    - It checks storage against the quota (over means delete, then 403).
    - It reads the first 16 bytes with a ranged GET and sniffs them; an unknown type means delete, then 422.
    - It copies the file to `audio/original/{trackId:N}/{uuid}.{ext}` (the extension comes from the sniffed type),
      deletes the incoming object, runs the inspector (not configured, so `Track.InspectionPending = true`),
      attaches the original and enqueues `HashOriginalJob`.
  - New `IR2Service.ReadPrefixAsync` (ranged GET) and `OpenReadAsync` (stream).
  - **R2 presign behaviour could not be verified** (no R2 access in this run). The presign signs the content
    type only (AWSSDK's `GetPreSignedUrlRequest` has no content-length field). The completion size check is the
    enforcement, and it is covered by an integration test against the storage fake.
  - **Inherited presign route** (`POST /api/v1/files/presign`, images and PDFs): confirmed caller-chosen folders.
    **Deviation:** hardened, not replaced. Folder segments must be letters, digits, `-` or `_` (validator), so no
    name or free text reaches a key. Replacing it with a purpose enum would change the portfolio and feedback
    upload flows in the frontend; flagged for a follow-up. Audio never uses that route.
  - Sniffing (`Application/Uploads/AudioSniffer`, no package):
    - WAV `RIFF….WAVE`, FLAC `fLaC`, AIFF `FORM….AIFF/AIFC`;
    - MP3 by `ID3` or a layer-III MPEG frame header with a valid version, bitrate and sample rate (stricter than the
      bare sync).
  - **Inspection:** `IAudioInspector` + `NotConfiguredAudioInspector` (returns `Unavailable`). No decoder. Duration
    and bitrate caps are not enforced (F12, F17).
  - **Incoming cleanup.** **Deviation:** a separate `IncomingAudioCleanupJob` (hourly, one log line) deletes
    `audio/incoming/` objects older than 24 hours. The existing orphan sweep's 7-day minimum age and
    report-only/quarantine design don't fit a 24-hour hard delete. The sweep was extended where it matters:
    `StoredObjectReferenceReader` now counts `Track.OriginalObjectKey` (soft-deleted tracks included), so the
    sweep can never condemn an original.
  - **Risk flagged:** originals live in the same bucket as public images. Their keys are unguessable
    (`{trackId}/{uuid}`), but if the bucket's public domain serves every key, an original is reachable by anyone
    who learns its key. "Never serve originals publicly" needs the `audio/` prefix kept off the public domain (a
    bucket or CDN rule) or a separate private bucket. That is infrastructure, out of scope for this run (§3).
    **Update 2026-11-30:** resolved in code by the private audio bucket (PD4, `run-report-private-audio-bucket-2026-11-30.md`).
- **3.2 Identical-file detection.** `HashOriginalJob` streams the original through SHA-256 and stores
  `OriginalSha256` (the non-unique index from P1). Rules:
  - same creator, identical bytes: the track fails with "This file is identical to your track "X"" and the object
    is deleted;
  - different creator: `Upload:DuplicateAcrossCreatorsAction` = `Allow` | `FlagForReview` (default; a
    `DuplicateAudio` `ModerationFlag`) | `BlockPublish` (the flag plus `Track.PublishBlockedReason`, checked by
    `Publish`).
  - Then the track goes to `IAudioProcessingGateway`; processing starts only after the checks pass.
  - Idempotent (skips a track already hashed or without an original); one log line per run.
  - Near-duplicates (re-encodes, trims) are **not** detected (F9).
- **3.3 Quotas.** `IPlanLimitService` gains creator-keyed `GetCreatorQuotaAsync` / `EnsureCreatorWithinLimitAsync`;
  the studio-keyed members stay for dormant billing.
  - Limits are the free plan's keys in config section `Upload` (`Limits`, `TierMultipliers`, `MaxBytes`,
    `MaxDurationSeconds`), all placeholders (F5).
  - **Deviation:** the limits are config values, not `Plan` columns. `Plan`'s `Max*` columns are the dormant
    billing dimensions, and adding columns there would touch the dormant module.
  - Effective limit = floor(plan × tier multiplier), or the admin's `CreatorLimitOverride`
    (`creator_limit_overrides`, unique per creator and key).
  - Counts are read from the database, uncached:
    - `uploads_per_day`: upload starts in a rolling 24 h. When exceeded: **429** + `Retry-After` (when the oldest
      start leaves the window).
    - `tracks_total`: checked on track create.
    - `storage_bytes_total`: at start, and at completion with the incoming size.
    - `pending_uploads`: tracks with an original still `Uploaded`/`Processing`.
    - The other three answer **403**.
  - New `QuotaExceededException` mapped in `ExceptionMiddleware` (code `QUOTA_EXCEEDED`).
  - Admin (`AdminOnly`, audited): `GET /api/v1/platform/creators/{id}/upload-quota`, `PUT .../upload-tier`,
    `PUT .../upload-limit-override` (a null value removes the override).
  - Creator: `GET /api/v1/creator/upload-quota`.
- **3.4 Rate limits** (Redis, per signed-in user): `upload-presign` 10/h, `upload-complete` 20/h, `track-create`
  30/h, read from `RateLimits:<policy>:PermitLimit|WindowSeconds` (placeholders, F5). 429 + `Retry-After` from the
  existing limiter. **Deviation:** per user only, not also per IP/device. The endpoints all require a creator
  account, and ASP.NET Core allows one policy per endpoint; a chained user+IP limiter is a follow-up.
- Migration `AddUploadAbuseControls`: additive. `tracks` gains `InspectionPending`, `PublishBlockedReason`,
  `RenditionBytes` and `PreviewBytes` (the last two for P7.3); new tables `upload_starts` and
  `creator_limit_overrides`.

**Built (frontend).**
- `TrackAudioUpload` on the creator track page: a file input (`accept` = the four types), an XHR PUT with a
  progress bar, "Cancel upload", plain messages for every refusal, the failure reason and publish hold shown,
  `UnsavedChangesGuard` while uploading, `motion-reduce` on the spinner.
- `UploadQuotaSummary` ("3 of 5 uploads today") with loading, error and empty states.
- Admin `CreatorQuotaAdminPage` (`/platform/creators/:artistId/uploads`, linked from the creator profile page for
  admins): tier and override, each behind a confirmation.
- **Deviation:** `FileUploadField` is not used. It is bound to the generic image presign and its client-chosen
  `keyPrefix`; the audio flow needs the server-built key and the two-step completion.

**Tests.**
- Unit (+43 → 1,707):
  - every sniffer on valid and invalid headers, including a WAV named `.mp3` (stored `.wav`), PNG, AVI and bad MPEG
    headers;
  - keys from ids only; quota arithmetic, tier multipliers and override precedence;
  - the creator quota service: rolling window with `Retry-After`, trusted tier, override, storage with incoming
    bytes, pending count;
  - the upload handlers: hostile title, another creator 404 with nothing minted, suspended 403, quota refusal,
    no start, over-cap, unknown type and storage quota all deleted, valid FLAC copied and hash enqueued;
  - `HashOriginalJob`: hash, processing and one log line; idempotent; same-creator rejection naming the track;
    cross-creator flag by default; `BlockPublish`; `Allow`;
  - the cleanup job; the generic-presign folder rule.
- Integration (+9 → 270, real MySQL + an in-memory storage fake): another creator 404 on start and complete; a
  hostile title never reaches a key and a valid FLAC is accepted (incoming deleted, original kept);
  over-cap refused and deleted; unknown type refused and deleted; `uploads_per_day` → 429 + `Retry-After`;
  `tracks_total` → 403 with the message; quota read; same-creator identical re-upload rejected and cross-creator
  duplicate flagged (through `HashOriginalJob` on the real database); each upload route carries its rate-limit
  policy.
  - `ApiTestHost` now registers the real `PlanLimitService` (track creation needs it).
  - The limiter's 429 path itself is covered by the existing `RedisFixedWindowRateLimiter` unit tests; the
    integration host has no Redis.
- Frontend (+10 tests, +1 file → 1,421 in 132): quota display and error state; upload, complete and announce;
  daily-limit refusal; client-side over-cap; wrong-type refusal; cancel mid-upload (nothing completed); failed
  transfer; failure reason shown; admin override confirmation (cancel sends nothing, confirm sends it).

**Help.**
- `helpContent.ts`: new `creator-upload-limits` and `admin-creator-upload-limits`. The upload/publishing article
  (`creator-ai-provenance`) gains an upload step and links to the limits.
- `user-manual/index.html`: matching sections and anchors.
- `creatorTour.ts`: the "Your tracks" step mentions the upload and its limits.
- **No admin tour change.** The prompt says the existing admin tour's "users" step covers the quota editor, but
  no such step exists. The editor is reached from a creator's profile and is described in
  `admin-creator-upload-limits`. No listener change.

**Placeholders (F5):** `Upload:MaxBytes` 300 MiB, `Upload:MaxDurationSeconds` 900 (not enforced),
`Upload:Limits` 5/day, 50 tracks, 5 GiB, 3 pending; `Upload:TierMultipliers` 1/2/4;
`Upload:DuplicateAcrossCreatorsAction` FlagForReview; rate limits 10/20/30 per hour.

**Inherited defect noted (not fixed):** `RateLimitingExtensions` builds Redis keys as `rl:{policy}:{client IP}`,
so IP-partitioned policies keep the client IP in clear in Redis (TTL'd to the window). CLAUDE.md forbids IPs in
clear in logs or rows; a Redis key is neither, but it is the same exposure. Hashing the partition key is a small
follow-up.

## P4. Play-count and chart fraud: done

**Built (backend).**
- **4.1 Two-step ingestion** (design choice **D11a**: stateless signed tokens, single use enforced at completion):
  - `POST /api/v1/plays/start`, anonymous, rate limit `plays`. The track must be publicly visible (else 404, nothing
    recorded). **No database write.** Returns an HMAC-SHA256 token over `{trackId, issuedAt, deviceHash, tokenId,
    source}` (base64url payload + MAC) and its expiry (`Plays:TokenTtlSeconds`, 7200). `source` (Web, Embed, Api) is
    added to the prompt's claim list so an embed play cannot be relabelled at completion.
  - `POST /api/v1/plays/complete`, anonymous, rate limit `plays`, 202 with no body.
    - Signature checked in constant time; expiry enforced; tokens dated more than 5 minutes in the future rejected;
      a bad or expired token is 422 ("start the play again").
    - Single use through Redis `SET NX` on the token id with the TTL (`RedisPlayTokenReplayStore`). A replay whose
      `(ClientEventId, TrackId)` row exists writes nothing; otherwise one `TokenReplay` row.
    - The unique index `ix_play_events_client_event_id_track_id` absorbs a race as "already recorded", never 500
      (integration test).
    - Server-side timing: `now - issuedAt + tolerance < listenedMs` gives `ImplausibleTiming`; under
      `Plays:MinListenSeconds` gives `BelowThreshold`. The track must still be visible (else 404).
    - Exactly one `PlayEvent`; no counter touched (integration test checks the aggregates stay empty).
  - **`Plays:IngestionEnabled` defaults to false**: both routes answer 404 (the live convention for a switched-off
    feature); with the switch on but `Plays:TokenKey` or `Plays:HashPepper` unset, 503.
  - `load-tests/play-ingestion.js` (k6, constant arrival rate, thresholds on errors and p95, 429 counted as
    expected) is written and **not run**. Phi runs it on staging before turning the switch on anywhere.
- **4.2 Identifiers** (`Application/Plays/PlayCrypto.cs`, `Infrastructure/Services/PlayServices.cs`):
  - IPv4 truncated to /24 and IPv6 to /48 (IPv4-mapped IPv6 treated as IPv4) **before** HMAC-SHA256 with the
    pepper; `PepperVersion` stored per row.
  - Device id = HMAC of the IP-prefix hash and the user-agent class. The cookie id joins only when
    `Plays:UseDeviceCookie` is true; it is false (F19), so **no cookie is set or read for plays, and device dedupe
    is weaker as a result**: listeners behind one /24 with the same browser class share a device id. Signed-in
    plays dedupe by account.
  - Only the user-agent class is stored (`Browser`, `KnownBot`, `Headless`, `Unknown`). Nothing is logged.
- **4.3 `PlayEvent`** with exactly the prompt's fields and indexes (migration `AddPlaysAndCharts`; it also creates
  the aggregate, chart and staff-pick tables).
- **4.4–4.5 Sweep, aggregation and retention** (`Application/Plays/PlayProcessing.cs`, jobs in
  `Infrastructure/Jobs/PlayJobs.cs`, each `[DisableConcurrentExecution]`, one log line per run):
  - `PlayFraudSweepJob` every 2 minutes, up to 10 batches of `Plays:SweepBatchSize` (1000). Rules in order:
    1. an ingestion reason stands;
    2. `BotUserAgent`, then `HeadlessClient`;
    3. `TrackNotVisible`;
    4. `SelfPlay` (listener is the track's creator);
    5. `DuplicateWithinWindow` (an earlier counted play of the track by the same account, or device when
       anonymous, within the window);
    6. `VelocityAccount`, `VelocityDevice`, `VelocityIpRange` (past hour);
    7. the per-track, per-device daily cap;
    8. chart-only `EmbedNotCounted` / `AnonymousNotCounted` while F7 is off.
    Each row is saved as it is judged, so later rows see earlier verdicts; a processed row is never re-judged.
  - **Deviation:** the daily cap is recorded as `DuplicateWithinWindow`. The prompt's reason list has no code
    for it, and adding one would change the agreed list.
  - `PlayAggregationJob` hourly: recomputes yesterday and today. Qualified = no exclusion, or a chart-only one;
    chart-eligible = no exclusion; distinct listeners = accounts plus anonymous devices.
  - `PlayEventRetentionPurgeJob` daily: deletes processed rows older than `Retention:PlayEventDays` in batches
    of 5,000. Unset (the default, F1): logs "retention not configured: 0 deleted", and the `play-retention`
    health check reports Degraded (tagged `config`, not `ready`, so it never takes a pod out of service).
- **4.6 Charts** (`Application/Charts/ChartComputer.cs`, `ChartComputeJob` daily at 03:15):
  - Weekly periods, Monday to Sunday UTC. Score = distinct chart-eligible listeners; ties go to chart-eligible
    plays, then the track id (deterministic). **F8, flagged.**
  - `OverallTop100`; `GenreTop100` per genre with plays; `Hype` = creators on the `New` upload trust tier or
    under `Charts:Hype:MaxCreatorPlays` (1000) all-time chart-eligible plays (F8); `StaffPicks` curated.
  - Recompute writes version n+1 and supersedes the current snapshot per type and genre; old versions kept.
    `PreviousRank` from the latest snapshot of the week before.
  - **Deviation (schedule):** on Mondays the job recomputes the week just ended (so the chart closes with all
    seven days and isn't replaced by a few hours of the new week); Tuesday to Sunday it updates the week in
    progress.
  - Takedown propagation: `IJobScheduler.EnqueueChartRebuildForTrack` → `ChartSnapshotRebuildJob` recomputes every
    period whose current snapshot ranks the track. **No caller yet:** hide, takedown and suspension handlers
    don't exist before P5; P5's decision handlers enqueue it. Until then the read-side filter is the guarantee.
  - `GET /api/v1/charts/{type}?genre=&after=&limit=`, anonymous, `public-read`. Reads the stored snapshot, never
    computes. Re-applies `ChartEligibility` on read (integration test: a hidden track disappears before the
    rebuild). Pages by rank cursor; `Cache-Control: public, max-age=300`. **Deviation:** "invalidated on rebuild"
    becomes a 5-minute HTTP cache: there is no server cache to invalidate, and the read-side filter covers a
    takedown inside those 5 minutes.
  - Staff picks: `GET/POST/DELETE /api/v1/platform/staff-picks` (AdminOnly; POST and DELETE audited as
    `chart.staff_pick_added` and `chart.staff_pick_removed`). Only a publicly visible track can be added (409
    when already picked). The public chart skips a pick that stops being visible.
- **4.7 Views:**
  - `GET /api/v1/creator/tracks/{id}/stats` (`CreatorAndAbove` + `CatalogOwnershipGuard`): totals plus coarse
    categories (automated, repeats, own plays, too short, while not visible, chart-only).
    **Deviation:** a `WhileNotVisible` category so `TrackNotVisible` isn't hidden inside another group.
  - `GET /api/v1/platform/tracks/{id}/play-exclusions` (AdminOnly): exact reason codes. The prompt's
    `/api/admin/...` follows the codebase's `/api/v1/platform/...` admin convention.
- `architecture.md`: the planned AllowAnonymous rows for plays and charts are now final rows with their
  mitigations; new Feature Module Map row "Plays and charts".
- Rate limit `plays` (120 per minute, `RateLimits:plays`): partitioned per user, else by a **SHA-256 of the client
  address**, so this new policy keeps no address in clear in Redis (the inherited IP-keyed policies still do; see P3).
- **No Redis in tests:** the integration host uses an in-memory replay store, and the limiter's 429 + `Retry-After`
  path stays covered by the existing `RedisFixedWindowRateLimiter` unit tests (same as P3). The route metadata test
  proves the policy is attached.

**Built (frontend, `features/plays`).**
- Public `/charts/:type` (`/charts` redirects to Top 100): navigation between Top 100, Hype and Staff picks,
  rank movement (up, down, same, New, with screen-reader text), period and update time, loading, error (retry)
  and empty states, and the F7 note.
  - `charts` added to `PUBLIC_INDEXABLE` (SEO route coverage).
  - "Charts" added to the site header and the listener menu (`listener-charts-nav`).
  - A genre's chart opens with `?genre=`; **gap:** there is no public genre list to link from until P6's catalog
    reads.
- `TrackStatsPanel` on `/creator/tracks/:id` once a track has been published: the two totals, the chart-only
  note, the five "not counted" groups with plain explanations, and loading, error and empty states.
- Admin `/platform/charts` ("Charts" in the admin menu, `admin-charts-nav`): staff picks with add (paste a link
  or slug) and remove behind a confirmation; picks no longer public are marked; the play inspector takes a track
  id and shows exact reason counts.
- **No player integration.** There is no audio playback yet (renditions and previews come later), so nothing
  calls `/plays/start` from the UI. The API and the load test are ready for the player.

**Tests.**
- Unit (+54 → 1,761):
  - tokens: round trip, tampered payload, wrong key, garbage, expired, far future;
  - identifiers: same /24 hashes the same; neighbouring /24s in one /23 differ; IPv6 /48; mapped IPv4; no address
    in the hash; pepper dependence; cookie ignored while the switch is off; user-agent classes;
  - ingestion: hidden track 404 with no row; start writes nothing; one clean row; `ImplausibleTiming`;
    `BelowThreshold`; same-event replay writes nothing and a new-event replay writes one `TokenReplay`;
    invalid and expired tokens 422; switch off 404; no key or pepper 503; validators;
  - sweep: every reason with its own fixture (bot, headless, not visible, self, duplicate by account and by
    device, each velocity cap, daily cap, anonymous and embed chart-only), ingestion reasons stand, idempotent;
  - aggregation (hand-computed fixture, run twice); retention unset and set;
  - charts: Monday week start, ranking and tie-break, exclusions and hidden tracks, versioning, previous rank,
    genre and Hype filters (including a New-tier creator over the cap), rebuild, read-side filter and cursor
    paging, empty and unknown-genre reads, creator categories with another creator 404, admin exact codes, staff
    picks.
- Integration (+12 → 282, real MySQL): hidden-track start 404 with no row; one row with hashed identifiers only and
  no aggregate touched; token replay; unique-key race absorbed (202, one row); forged token 422; switch off 404;
  creator stats another creator 404, listener 403, the inspector admin-only; the sweep, aggregation and chart SQL
  on MySQL with the chart filtered on read and the rebuild dropping a hidden track; retention purge on MySQL;
  staff picks admin-only and on the public chart; unknown chart 404 and genre rules; rate-limit policy metadata.
- Frontend (+6 tests, +1 file → 1,427 in 133): chart list with movement and period; empty chart; stats panel shows
  only coarse groups; staff-pick removal only after confirmation; add from a pasted link; inspector.
  - `listenerTour.test.ts`: the expectation now includes the new Charts step between Discover and Help. This is
    an intended change: the test pins the tour to the listener's menu, and the menu gained Charts (same precedent
    as `artistNavSections.test.tsx` in P2).

**Help.**
- `helpContent.ts` and `user-manual/index.html`: `listener-charts` ("How the charts work"; it says anonymous and
  embed plays don't count toward charts yet, which stays true while F7 is false), `creator-play-counts-and-filtering`
  ("How plays are counted"), and `admin-charts` ("Staff picks and the play inspector").
- Tours: `listenerTour.ts` gains a Charts step; `adminTour.ts` gains a Charts step that covers the inspector;
  `creatorTour.ts` extends the "Your tracks" step to mention play counts. **Deviation:** no separate creator stats
  step, because the panel lives on a track page and tour steps target the persistent menu (a step whose target is
  missing is skipped).

**Placeholders (F7, F8, F1, F19):** `Plays:MinListenSeconds` 30, `DedupeWindowMinutes` 30, `Velocity` 60/60/300 per
hour, `MaxCountedPerTrackPerDevicePerDay` 5, `TokenTtlSeconds` 7200, `TimingToleranceSeconds` 5,
`Charts:CountAnonymousPlays` false, `Charts:CountEmbedPlays` false, `Charts:Size` 100, `Charts:Hype:MaxCreatorPlays`
1000, `Retention:PlayEventDays` unset, `Plays:UseDeviceCookie` false.

**Secrets.** `Plays:TokenKey` and `Plays:HashPepper` exist only as option names; tests generate keys at runtime.
No value is in source, config, tests or docs.

## P5. Impersonation, rights claims, takedowns: done

**Built (backend).**
- **5.1 Entities, adapted in place** (one migration, `AddModeration`):
  - `ConductReport` became `ContentReport` (`git mv`, same table renamed `conduct_reports` → `content_reports`). The
    migration is hand-edited to rename and reshape rather than drop:
    - `ArtistId` → `TargetId` with `TargetType = CreatorProfile`; `Reason` → `ExplanationText`;
      `ResolvedAt` → `ClosedAt`; status `Resolved` → `Actioned`;
    - `AttachmentUrls`, `Category` and `ResolutionNote` are dropped (F16: text and URLs only), and the reporter
      fields become nullable;
    - the new fields are the prompt's exact list, plus `ClosedAt`.
    The `Down` reverses the shape. Only `Up` was run, by the integration fixture on MySQL; `Down` is untested.
  - New entities: `ModerationDecision` (every field in the prompt, plus `CreatorArtistId`), `ModerationAppeal`
    (unique per decision), `ModerationNote`, and `ProtectedName` (unique normalised name).
    `ModerationFlag` is P1's, unchanged.
  - `CreatorArtistId` (deviation, an extra field): the creator who owned the target at decision time. It decides
    whose notices a decision appears in and whose strikes it counts toward, and it survives a track being deleted.
  - Vocabulary: `ModerationTargetType.Report` added, for reporter-abuse flags, and never a report target.
    `NotificationRecipientType.Reporter` added (RecipientId = the report id; the reporter may be anonymous).
  - Name normalisation (`NameNormalizer`): case-fold, strip diacritics, drop punctuation and spaces.
- **5.2 Behaviour:**
  - A decision calls the target's own state method: Track and Release `Hide`/`TakeDown`, creator `Suspend`;
    `Warn` and `Dismiss` change nothing. Action/target fit is enforced (422):
    - Track and Release: Dismiss, Warn, Hide, TakeDown.
    - CreatorProfile: Dismiss, Warn, Suspend.
  - **Upheld appeal restores exactly.** P1's single `PreviousStatus` slot could not unwind stacked decisions.
    **Deviation:** `Track`/`Release` gain `RestoreTo` and `ReplaceRememberedStatus`, and
    `ModerationTargets.RestoreAsync` uses the decisions still in force. Tested both ways:
    - Hidden then TakenDown, reversing the takedown leaves it Hidden, and reversing the hide then publishes it.
    - Reversing the hide first keeps the takedown, and reversing that then publishes.
    - Same-instant decisions are ordered by the takedown's own decision id.
  - A rejected appeal changes nothing. An appeal is decided once (409).
  - The statement of reasons is built once and frozen as JSON (`FreezeStatement` refuses a second write). Later
    edits to the target, or a changed appeal window, never alter it (unit and integration tests).
  - Signals, all unset by default (F14) and each raising at most one open flag:
    - `RepeatOffenderThreshold` from `CountsAsStrike` decisions in `Moderation:RepeatOffender:WindowDays`;
    - `ReporterAbuse` from dismissed reports per reporter account, or per device hash for anonymous reports.
    `Moderation:AutoSuspend` exists as a documented `false`; **no code path suspends anyone automatically**.
- **5.3 Endpoints** (routes follow the codebase's `/api/v1` and `/api/v1/platform` conventions):
  - `POST /api/v1/reports`: anonymous, rate limit `report-create` (10 per hour, per user, else per hashed client
    address). Honeypot `Website` (filled: 202, nothing stored); validators and length caps.
    - Rights claims and impersonation need name, email and good faith (422 otherwise).
    - The claimed-work URL must be http(s) and is never fetched.
    - The target must be publicly visible (404).
    - It writes one row (client address only as the play pepper's truncated hash) and nothing else.
    - No CAPTCHA (F13).
  - Admin (`AdminOnly`, every write `IAuditableCommand`, ids and vocabulary only):
    - reports: `GET .../moderation/reports` (offset-paged; filters status, reason, target type, assignee
      `me`/`unassigned`/id; open first, then High priority, then oldest), `GET .../reports/{id}` (reporter contact,
      target, notes, decisions), `POST .../assign`, `/notes`, `/decisions`;
    - `POST .../moderation/decisions` (admin-initiated);
    - `GET .../flags`, `POST .../flags/{id}/resolve`;
    - `GET .../appeals`, `POST .../appeals/{id}/decide`;
    - `GET/POST/DELETE .../protected-names`;
    - creators: `GET /platform/creators/{id}/moderation` (status, strikes, open flags; added for the admin page),
      `POST .../suspend` (a Suspend decision with its statement), `POST .../unsuspend`.
  - Creator (`CreatorAndAbove`): `GET /api/v1/creator/moderation`, `POST .../{decisionId}/appeal`.
    - One appeal per decision (409), within `Moderation:AppealWindowDays` (30, F2; 422 after it).
    - Another creator's decision is 404; a dismissal is not appealable (422).
    - A suspended creator can still read notices and appeal.
  - Notifications (`ModerationNotifier`): per recipient, an in-app `NotificationLog` row plus an email row when an
    address exists (creator: the profile email; reporter: the report's email). There is no `NotificationService`
    class: the notifier composes `INotificationService` and `NotificationLog`, matching the existing commands.
    - A failed email is recorded (`IsSuccess = false`) and logged by ids only; the integration test asserts no
      address or name appears in captured logs.
    - SignalR to `user:{id}` with ids only: `ModerationDecisionIssued`, `ModerationAppealDecided`,
      `ReportResolved` (new `IRealtimeNotifier.NotifyUserAsync`; recorded in `architecture.md`).
- **5.4 Takedown propagation** (`ModerationPropagation`, after every visibility-changing decision, unsuspension and
  upheld appeal):
  1. Removes catalog, SEO and embed cache keys for every affected track, release and creator page.
     `ICatalogCache` (Redis via `IDistributedCache`) and `CatalogCacheKeys` are new and shared with P6.
  2. Enqueues P4's chart rebuild for every affected track.
     - **Gap until P6:** sitemap shard regeneration does not exist yet.
  3. **D11b:** the public track read answers **410 Gone** (`GoneException`, standard error body, none of the
     content) when the track or its release is taken down. Any other hidden level (hidden, draft, suspended creator)
     stays 404.
  4. The audit entry comes from `IAuditableCommand`.
- **Protected names:** screened on a creator rename (`UpdateArtistCommand`) and when a creator publishes
  (`PublishTrackCommand`). Adding a name scans every existing creator.
  - **Deviation:** creator creation itself (`RegisterCreatorCommand`) is not hooked because it lives in the Auth
    area (§3). The publish hook covers the moment work becomes public.
  - Tracks have no separate artist-credit field, so there is nothing else to screen.
- **Removed with the old module** (replaced by the above; each a deliberate removal):
  - `Application/ConductReports` (guard, projections, status command, two queries), `ConductReportEndpoints` routes
    (`/artists/me/conduct-reports`, `/conduct-reports/{id}/status`, `/platform/conduct-reports`), their contracts,
    `ReportCategory`, `ReportStatus`, `ReportCategoryClassifier`, an unused category parser in `PublicEndpoints`.
  - The orphan reader's source 5 (conduct-report attachments: content reports hold no stored objects).
  - Their tests: 5 unit files (21 cases) and 1 integration file (2 cases). Reported creators no longer read
    reports about themselves; they see decisions (P5.3).
- **Existing tests changed** (intended):
  - `TableNamingIntegrationTests` samples `content_reports` instead of `conduct_reports`.
  - `AccountDeletionIntegrationTests` seeds a `ContentReport` and asserts name and email are cleared.
  - `StoredObjectReferenceReaderTests` drops source 5 and keeps the other sources' cases.
  - `clock-reads-baseline.txt` lowered through the ratchet's own update switch (the old entity's two clock reads
    are gone).

**Built (frontend).**
- `features/conduct-reports` is replaced by `features/moderation`.
- `ReportDialog` (Radix dialog, focus trap, keyboard-openable) on public track pages:
  - reason select, with conditional contact fields, claimed-work URL and impersonated name;
  - good-faith checkbox with placeholder wording;
  - honeypot `aria-hidden`, `tabIndex=-1` and off-screen;
  - success and error states.
  There is no public release page yet, so there is no release entry point.
- `ModerationQueuePage` (`/platform/moderation`; the old `/platform/conduct-reports` redirects):
  - reports `DataTable` with filters and paging, and a detail drawer with target, reporter, notes, assignment and
    the decision form;
  - **confirmation for TakeDown and Suspend** (cancel sends nothing);
  - flags, appeals ("Uphold and restore" behind a confirmation, Reject) and protected names (remove behind a
    confirmation);
  - loading, error and empty states throughout.
- `ModerationNoticesPage` (`/creator/moderation`; the old `/conduct-reports` redirects, which keeps the dormant
  label-manager layout's link working): the frozen statement, appeal form, appeal status, and the "No notices"
  empty state.
- `CreatorSuspensionPanel` on the admin per-creator page (`/platform/creators/:artistId/uploads`, now titled
  "Creator limits and suspension"): status, strikes and open flags; suspend (ground and facts) and lift, both
  confirmed.
- Menus:
  - admin "Conduct Reports" → "Moderation" (`admin-moderation-nav`, badge = open reports);
  - creator "Conduct Reports" → "Moderation notices" (`creator-moderation-nav`, badge = notices still appealable);
  - platform overview tile updated.
- Removed with the old feature: two test files (9 cases).
- Updated tests (intended, the menu changed): `AdminLayout`, `ArtistLayout`, `artistNavSections`, `creatorTour`,
  `listenerTour` (new report-button step), `PlatformOverview`. `OwnerLayout.test.tsx` changes only the removed
  module's import; `OwnerLayout.tsx` (the dormant label-manager stub) is untouched.
- `receipts.ts` drops `ConductReport.StatusUpdated` (the backend no longer writes it; the receipt test checks that).

**Tests.**
- Unit (net +5 → 1,766: 33 new moderation tests; the removed conduct-report files, counted with their theory cases, and the reader's source-5 case make up the difference):
  - domain: contact rules, priority, anonymisation; normalisation cases; the frozen statement; dismissal never a
    strike nor appealable; action/target fit;
  - handlers: every action's state change; misfit 422; both restore orders and a rejected appeal; appeal ownership,
    once, window, dismissal; report closing and 409; the statement unchanged after edits; propagation keys and
    chart jobs (and none for a warning); creator notified in app, by email and live, with a failed email logging no
    address; reporter notified; strike and reporter-abuse signals off while unset and once at the threshold;
    protected names flag, never block, 409 on duplicates; report filing (honeypot, hashes, hidden 404); the report
    validator; notices own-only.
- Integration (net +20 → 302):
  - the authorization matrix for all 16 admin routes (401, 403 listener, 403 creator, open to admin);
  - anonymous report writes one row and nothing else (no decision, no email, no cache change); the honeypot stores
    nothing; hidden-target 404; rights-claim contact 422;
  - the full flow: report, assign, note, TakeDown with confirmation semantics server-side, then:
    - 410 on the page and filtered from the chart;
    - cache keys removed; notification rows for creator and reporter; reporter email sent; no PII in captured logs;
    - the creator's notice with the frozen statement after a later edit;
    - appeal, second appeal 409, admin upholds: Published and 200 again;
  - every hiding level: hidden 404, release taken down 410, suspended creator 404, all off the chart, and
    unsuspend restores;
  - creators see only their own notices and get 404 appealing another's;
  - the `report-create` policy metadata.
  - "Excluded from every public surface that exists": catalog read and chart read exist today. The SEO payload,
    sitemap shard, embed data and public API arrive in P6, whose tests cover them. There is no search.
- Frontend (net −1 → 1,426 in 132):
  - report dialog keyboard open, honeypot hidden from people and assistive tech, simple send, contact validation
    then send;
  - queue take-down confirmation (cancel sends nothing, confirm sends), warning without confirmation, error state;
  - notices empty, appeal sent, appeal status instead of the form.

**Help.**
- `helpContent.ts` and `user-manual/index.html`:
  - new `listener-report-content`, `creator-moderation-notices-and-appeals` and `admin-moderation-queue`;
  - removed `creator-conduct-reports` and `admin-conduct-reports` (their features are gone);
  - FAQ "Someone reported my track" rewritten;
  - "open conduct report" wording generalised.
- **Deviation:** there is no admin "users" article. Suspension is added to `admin-creator-upload-limits` (now
  "Change a creator's upload limits, or suspend them"), the article for the page where it lives.
- Tours:
  - `listenerTour.ts`: report-button step, on track pages only, skipped elsewhere;
  - `creatorTour.ts`: "Moderation notices" step;
  - `adminTour.ts`: "Moderation" step.
- Placeholder policy wording is shown marked `[PLACEHOLDER: Legal wording pending]` (ground texts, redress
  information, the good-faith statement, reporter outcome wording).

**Placeholders and open decisions:** `Moderation:AppealWindowDays` 30 (F2); `Moderation:RepeatOffender:*` and
`Moderation:ReporterAbuse:*` unset (F14); `report-create` 10 per hour (F13); all statement wording (F2); D11b (410 vs
404) flagged for the Decisions Log in P9.

## P6. Catalog-scale SEO: done

**Built (backend).** Details are in the new `docs/claude/seo.md`.
- **6.1 Slugs:** P1's `Application/Seo/SlugGenerator` already met the rule (FormD, diacritics stripped, ASCII,
  hyphens, max 80, `-{shortId}` on collision); new tests pin it.
  - New `SlugRedirect` (`slug_redirects`, unique `(TargetType, OldSlug)`, migration `AddSlugRedirects`).
  - A creator's slug change writes one (`UpdateArtistCommand`). Old slugs answer **301** to the current path through
    the new `MovedPermanentlyException` (middleware: 301 + `Location`).
  - Track and release slugs never change (no rename-slug action exists; titles edit freely), so nothing writes
    their redirects yet; the resolver supports them.
- **6.2 SEO payload:** `GET /api/v1/public/seo/{type}/{slug}` (track, release, creator, genre, chart):
  - visibility rule throughout: 404 hidden, 410 taken down (D11b), 301 old slug;
  - templated, unique titles and descriptions (≤ 160 characters, recorded in seo.md); absolute canonicals without
    query strings;
  - **thin-page guard** for creator, genre and chart pages (`Seo:MinVisibleItemsToIndex` 3, placeholder): below it,
    `noindex,follow` and left out of the sitemap;
  - `og:type` music.song, music.album, profile or website; `og:image` = the site image (no cover art exists);
    **`og:audio` never set**, because no public preview exists and none is invented;
  - cached in Redis through the new `ICatalogCache` (10 minutes). P5's propagation removes the track, release,
    creator, genre and all chart payload keys on a takedown.
- **6.3 JSON-LD** (`Application/Seo/JsonLd.cs`): `MusicRecording` (with the provenance sentence in `description`),
  `MusicAlbum` (`numTracks`, `track` as an `ItemList`), `MusicGroup` for creators, `ItemList` for genres and charts,
  `BreadcrumbList`.
  - The default `System.Text.Json` encoder escapes `<`, `>` and `&`, so `</script>` cannot break out (tested).
  - Nulls are pruned at every depth; URLs are absolute; no rating or review markup.
  - The property table with the defining types is in seo.md.
  - **Not verified online:** the sandbox did not open schema.org pages, Google's Rich Results Test or an Open Graph
    preview tool. Properties were checked against the vocabulary as known. Re-check both before launch (also in
    seo.md). No current Google page documents a music rich result, so the markup is for understanding only.
  - No playlists exist, so there is no `MusicPlaylist`.
- **6.4 Crawler shell** (`GET /api/v1/public/seo-shell/{type}/{slug}`): HTML rendered from **the same payload** the
  SPA head uses, so title, canonical, robots, Open Graph and JSON-LD are identical by construction (unit and
  integration equivalence tests).
  - It answers HTML at every status: a minimal noindex page for 404 and 410 with nothing of the content, and a 301 to
    the current page path.
  - It sends `X-Frame-Options: DENY` and `frame-ancestors 'none'`.
  - nginx sends named crawlers and link-preview bots on `/artist|track|release|genre|charts/:slug` to it.
  - It replaces the inherited `/api/v1/public/seo/artists/{slug}` route and its writer, which still said "Tattoo
    Artist"; their 5 unit tests went with them.
  - **Flagged as the main scaling and compliance risk:** this is dynamic rendering (Google: a workaround; differing
    content is cloaking). Equivalence is enforced, per-request rendering plus Redis is the stopgap, and the
    long-term fix is server-side rendering (F11). The template's build-time prerender cannot cover a catalog; it
    stays for marketing pages.
  - Private prefixes: the existing nginx `X-Robots-Tag` map (kept in step with the router by
    `seoRouteCoverage.test.ts`) already covers every private prefix, including `creator` and `platform`. `release`
    and `genre` are added to the public list.
  - **Deviation:** public creator pages stay at `/artist/:slug`, as planned in P4, because `/creator/*` is the
    private app.
- **6.5 Sitemaps:** `SitemapRegenerationJob` (daily at 04:45, `[DisableConcurrentExecution]`, one log line) writes
  `seo/sitemaps/{type}-{n}.xml` for `pages`, `tracks`, `releases`, `creators`, `genres` and `charts`.
  - **Split at 45,000 URLs or 45 MiB, whichever comes first.** A test fills a shard with 45,000 of the longest
    realistic URLs and asserts it stays under 50 MB and the byte cap.
  - Stale shards are deleted; `lastmod` = `UpdatedAt`; only visible, indexable pages are listed.
  - P5's propagation enqueues regeneration of the affected types after any hide, takedown or suspension (integration
    test: a takedown drops the URL on regeneration).
  - The orphan sweep now excludes `seo/` (nothing in the database references sitemaps).
  - Routes: `GET /sitemap.xml` (index of stored shards); `GET /sitemaps/{type}-{n}.xml` (name validated before any
    storage read, 1-hour cache); `GET /robots.txt` (generated).
  - nginx proxies `/robots.txt` and `/sitemaps/`; the static `frontend/public/robots.txt` is deleted.
  - The inherited `GetSitemapUrlsQuery` handler (which still filtered on the template's `IsActive` and needed an
    approved `IgnoreQueryFilters`) and `SitemapXmlWriter` are replaced, along with their 13 unit tests.
    `SitemapPaths.Marketing` stays (the frontend test reads it). The approved-usage row is removed.
  - **Deviation (robots.txt):** the prompt asks to disallow private app prefixes. That would hide their
    `X-Robots-Tag: noindex` from crawlers (Google: robots.txt does not keep a page out of the index; noindex does,
    and only on fetchable pages), which is the reason the template's nginx comment already gives. robots.txt
    disallows `/api/`, `/hubs/` and `/hangfire`, and the private pages stay noindex. Flagged for Phi.
- **6.6 Embed:** `GET /api/v1/public/embed/{track|release}/{slug}`, proxied by nginx at `/embed/track|release/:slug`:
  - a standalone HTML card (no SPA, no Redux, no sign-in) with a canonical link back, the details and "Listen on
    SynthCrate"; `<audio>` appears only if a public preview exists (none does);
  - **the only framable route** (`frame-ancestors *`, no `X-Frame-Options`); every other nginx location now also
    sends `frame-ancestors 'none'`;
  - the template's studio embed SPA fallback is gone, so other `/embed/` paths are 404.
  - Embed plays would carry `Source=Embed` (P4); with no player, none are sent.
- New public reads: `GET /api/v1/releases/{slug}` (release page: its visible tracks; 410, 404 and 301 through the
  payload rules) and `GET /api/v1/genres/{slug}`.
- `architecture.md`: new SEO module row, AllowAnonymous rows (payload, shell, embed, releases, genres, sitemap index,
  shards, robots), the old shell route and the planned-reads row removed.

**Built (frontend).**
- `features/seo`: `seoApi`, `useSeoHead` (applies the payload to the head and cleans up on leave) and `SeoHead`.
- `SeoHead` is used on the public track, release, genre, chart and creator pages.
  - **Deviation (intended):** the creator page (`ArtistPortfolioPage`) drops the template's page-built "Tattoo
    Artist" meta and Person JSON-LD for the server payload, so it matches its crawler shell.
  - A genre's chart (`?genre=`) builds a noindex head canonical to the genre page.
- New `PublicReleasePage` (`/release/:slug`) and `GenrePage` (`/genre/:slug`), each with loading, error (404 and
  410 messages, retry otherwise) and empty states. There is no public genre index yet; a genre page is reached by
  link.
- Updated tests (intended, the pages now read the payload):
  - `ArtistPortfolioPage.test.tsx` mocks the payload, and its JSON-LD test expects the creator's `MusicGroup`
    instead of the template's `Person`;
  - `PlayPages` and `TrackPages` add the `seoApi` slice and a payload handler.

**Tests.**
- Unit (net +7 → 1,773; 25 new, 18 removed with the replaced writers and handler):
  - slugs: diacritics, emoji, non-Latin, path characters, the 80 cap, collision suffix;
  - JSON-LD: valid JSON, absolute URLs, no nulls, only allowed properties per type, the `</script>` breakout
    neutralised, ISO durations, album item list;
  - shards: URL limit, byte limit, a full default shard under 50 MB, the index;
  - payloads: track template and `og:audio` absent, 404, 410 and 301, the thin creator rule, unknown chart and
    genre 404, empty chart noindex, cache hit;
  - shell equivalence; robots content.
- Integration (+6 → 308):
  - payload, shell and embed answer 404 for hidden and suspended, and 410 for a taken-down track and for a track in
    a taken-down release (release read 410 too); the 410 shell carries no content;
  - shell equals payload; shell not framable while the embed is; embed has no `<audio>`;
  - old creator slug 301s on payload and shell; thin creator page noindex in the shell; robots.txt; release page;
  - the sitemap job on MySQL lists only visible pages, the index and shard routes work, the shard name is
    validated, and a takedown drops the URL and the thin creator from the regenerated shards.
- Frontend (+11 tests, +2 files → 1,437 in 134):
  - the head set from the payload and removed on leave;
  - release page list, empty, 410 and loading; genre page empty and 404;
  - the nginx template's framing headers, crawler routes and proxies.
- The crawler-vs-user equivalence is covered three ways: shell vs payload (unit and integration), and SPA head vs
  payload (frontend).
- **Not done here:** Rich Results Test and OG preview (no access from the sandbox). nginx itself was not run
  (`nginx -t` needs an image that isn't available offline); the template is checked structurally.

**Help.**
- `helpContent.ts` and `user-manual/index.html`: new `creator-your-public-pages` ("How your track and profile appear
  on the web and in search") and `admin-seo-and-sitemaps` (what is indexed, the thin-page rule, 410/301, the interim
  crawler HTML, why app pages aren't disallowed).
- `creatorTour.ts`: a "Your public page" step on the public page link (on a published track's page; skipped
  elsewhere).
- No listener or admin tour change: listeners have no SEO control, and the admin article is reference-only, with
  nothing in the admin menu to point at.

**Placeholders:** `Seo:MinVisibleItemsToIndex` 3, `Seo:SitemapShardMaxUrls` 45,000, `Seo:SitemapShardMaxBytes`
45 MiB, `Seo:PayloadCacheSeconds` 600; the production domain (`AppSettings:BaseUrl`, extraction E1) is still open.

## P7. Audio cost: done

**Built (backend).** The full model is in `docs/specs/audio-cost-model.md` (new).
- **7.1 Rates as configuration:** `AudioCost:Rates` holds every value the prompt lists (R2 Standard 0.015, IA 0.01,
  IA retrieval 0.01, Class A 4.50 and Class B 0.36 per million, egress 0.00, free 10 GB-month, 1M Class A, 10M
  Class B), plus `RatesVerifiedOn` 2026-11-24 and `RatesSource`.
  - **IA retrieval** is added as its own key (the prompt names the fee in its note).
  - Nothing is hard-coded: a unit test overrides the rates and gets different results.
- **7.2 `AudioCostEstimator`:** pure, decimal arithmetic, GB decimal.
  - Inputs: tracks, average original MB, rendition bitrates, track length, monthly plays, listen fraction, cache-hit
    ratio, segment length, IA share, new tracks per month, IA retrieval GB, transcode real-time factor.
  - Outputs, each line with its formula and with the free tier subtracted:
    - Standard storage, IA storage, IA retrieval;
    - Class A (uploads and rendition writes);
    - Class B (plays × segments × (1 − cache-hit));
    - egress (parametric, zero on R2).
  - Also: a total, transcoding minutes **marked "Measure in staging"**, every input echoed, and the rate card.
  - **Deviation:** "new tracks per month" is an extra input, because Class A writes need a monthly upload count.
- **7.3 Metering:** `Track.RenditionBytes` and `PreviewBytes` already exist (added in P3, null until the worker, F12).
  - `GET /api/v1/platform/audio-cost/metering`: total, originals, renditions and previews bytes, tracks with audio,
    the top 10 creators by storage, this month's qualified plays, and **estimated** bytes served (plays × configured
    average rendition bytes × listen fraction, labelled as an estimate).
  - Soft-deleted tracks are not counted (no filter bypass).
- **7.4 Estimator and guardrail:**
  - `GET /api/v1/platform/audio-cost/estimate` (`AdminOnly`, scenario in the query string; the codebase's
    `/platform` admin convention replaces the prompt's `/api/admin/...`) and `GET .../status`.
  - `AudioCostBudgetJob` (daily 05:00, one log line):
    - computes the month-to-date estimate from real rows (stored bytes prorated to the day, qualified plays, uploads
      started);
    - sets the gauge **`synthcrate_audio_cost_estimate_usd`** and stores the result in Redis;
    - with `AudioCost:MonthlyBudgetUsd` set (**unset by default, F6**) and `AlertThresholdPercent` (80) crossed, flags
      the admin banner. **It never pauses uploads or plays.**
  - The meter is registered additively in `Program.cs` (`AddOpenTelemetry().WithMetrics(m => m.AddMeter(...))`). The
    observability setup (`OpenTelemetryExtensions`) is untouched (§3).
  - The gauge reports what the replica that ran the job computed.

**Built (frontend).**
- `AudioCostPage` at `/platform/audio-cost`, under "Audio cost" in the admin menu (`admin-audio-cost-nav`):
  - Low, Medium and High presets, **labelled illustrative**;
  - labelled number inputs, keyboard-operable, with a hint on the assumption fields;
  - an "Estimate" submit, then a result table with captions, scoped headers and formulas, a total row, the
    transcoding note, and the rate card with its verified date and source;
  - the metering card;
  - empty, loading, error and result states.
- `AudioCostBanner` in the admin layout, shown only on an alert, with "(an estimate)" in its text.
  `AdminLayout.test.tsx` adds the `audioCostApi` slice and a status handler (intended: the layout reads the status).

**Tests.**
- Unit (+9 → 1,782):
  - the estimator against a hand-computed fixture (61.2 GB standard → $0.768; 300 Class A and 1M Class B inside the
    free tiers; 1,600 GB egress free; 66.67 transcoding minutes);
  - reads above the free tier ($3.60 for 10M billable); full cache-hit and zero plays; segmented delivery (10 reads
    per play); Infrequent Access shift;
  - rates read from configuration; the default rate card and its source; month-to-date proration; the validator.
- Integration (+6 → 314):
  - the three routes: 401 anonymous, 403 creator, 200 admin;
  - the estimate echoes inputs and rejects bad renditions (400);
  - metering matches seeded rows (14,000,000,001 bytes over two tracks for the seeded creator);
  - the budget job logs exactly one line, sets the gauge to the stored estimate, and with no budget raises no alert.
- Frontend (+6 tests, +1 file → 1,443 in 135): empty then a keyboard-submitted preset estimate with the "estimate"
  labels and the rate card; typing into inputs; error state; metering; banner shown on an alert and hidden without
  one.
- `RatingDisplayTests` (an architecture guard on rating averages) flagged a `Math.Round` line next to
  `AverageTrackSeconds` (a false match). The code was split so the rounding stands alone; the guard is unchanged.

**Help.**
- `helpContent.ts` and `user-manual/index.html`: new `admin-audio-cost-model`.
- `adminTour.ts`: an "Audio cost" step.
- **No creator or listener Help change:** the surface is admin-only.

**Placeholders and open decisions:** `AudioCost:MonthlyBudgetUsd` unset (F6), `AlertThresholdPercent` 80,
`AverageRenditionBytes` 3,360,000, `AverageListenFraction` 0.6, `AssumedCacheHitRatio` 0 (no CDN),
`RenditionsPerTrack` 2, and the transcode real-time factor (an input, unmeasured). Questions for Finance are in the
spec.

## P8. Accessibility, states, confirmations, end-to-end: done

**Audit of every view added in P2–P7.** Evidence is either a test name (Testing Library unit test, axe scan in
`e2e/risk-areas-a11y.spec.ts`, or a flow in `e2e/risk-areas-flows.spec.ts`) or a code read. "Fixed" marks a defect
found and fixed in this phase.

| View | States (loading / error / empty) | Destructive confirmations | Keyboard, focus, labels | Async announced | AA contrast (axe, light + dark) | 360 px | Touch ≥ 44 px | Reduced motion |
|---|---|---|---|---|---|---|---|---|
| ProvenanceForm, CreatorTrackPage, CreatorCatalogPage (P2) | pass (P2 tests) | n/a (no delete) | pass (labelled, native controls; creator flow e2e) | pass (`LiveAnnouncement`) | not scanned (P2 tests cover roles) | pass (flow at 360) | pass (`min-h-11`) | pass (`motion-reduce` on spinners) |
| PublicTrackPage + SeoHead (P2/P6) | pass (404, 410, loading tests) | n/a | pass | n/a | **pass** | pass | pass | n/a |
| AiGeneratorsAdminPage (P2) | pass | pass (remove from list confirmed) | pass | pass | not scanned | not run | pass | pass |
| TrackAudioUpload, UploadQuotaSummary, CreatorQuotaAdmin (P3) | pass | pass (override confirmed; cancel upload is reversible) | pass (file input labelled; e2e uploads) | pass | not scanned | pass (flow at 360) | pass | pass (spinner) |
| ChartPage (P4) | pass | n/a | pass (`aria-current`, sr-only movement text) | n/a | **pass** | pass | pass (chart nav 44 px) | n/a |
| TrackStatsPanel (P4) | pass (incl. "No plays yet") | n/a | pass | n/a | not scanned | pass | n/a | n/a |
| ChartsAdminPage (P4) | pass | pass (remove staff pick confirmed) | pass | pass | **pass** | not run | pass | n/a |
| ReportDialog (P5) | pass (success, error) | n/a | pass (focus trap, opened from the keyboard, honeypot out of the tab order and hidden from AT) | pass (`role=status` success) | **pass** (rights fields open) | pass (flow at 360) | pass | pass |
| ModerationQueuePage (P5) | pass (incl. error test) | pass: take down and suspend confirmed; **Fixed: dismiss now confirmed**; uphold confirmed; remove protected name confirmed | pass; **Fixed: tabs were 40 px** | **Fixed:** flag, appeal and protected-name results were not announced | **pass** | pass (flow at 360, drawer) | **Fixed** | pass |
| ModerationNoticesPage, CreatorSuspensionPanel (P5) | pass | pass (suspend and lift confirmed) | pass | pass | **pass** (notices) | pass (flow at 360) | pass | n/a |
| PublicReleasePage, GenrePage (P6) | pass (tests) | n/a | pass | n/a | **pass** | not run at 360 | pass | n/a |
| AudioCostPage, AudioCostBanner (P7) | pass (tests) | n/a (read-only) | pass (labelled number inputs, keyboard submit test) | pass (`aria-live` results) | **pass** | **Fixed:** the table widened the page; it now scrolls on its own | pass | pass |

- Focus return after dialogs: Radix dialogs restore focus to the opener, including those opened from state.
  Exercised by the queue and report flows.
- Skip link: unchanged. The public pages keep `main#main-content`; the full e2e suite (134 tests in two colour
  schemes) passes.

**Defects found and fixed in new code** (separate `fix(...)` commits):
1. `fix(seo)`: a response without the payload's shape crashed `useSeoHead` and took a public page down. Found by
   the existing `public-page-breakpoints` e2e test, whose catch-all mock answers `[]`. The head is now left
   untouched (test added).
2. `fix(public)`: the P4 "Charts" header link pushed the site header 34 px past a 320 px screen. Found by the same
   e2e test. It shows from the `sm` breakpoint; listeners keep Charts in their menu.
3. `fix(moderation)`: dismissals now ask for confirmation; flag, appeal and protected-name results are announced;
   tabs meet 44 px (test added).
4. `fix(audio-cost)`: the estimate table scrolls on its own at 360 px.

**End-to-end flows** (`e2e/risk-areas-flows.spec.ts`, each at desktop and 360 px, both colour schemes; 12 runs
pass):
- **Deviation:** the suite's convention is the Vite dev server with the API mocked by Playwright routes
  (`playwright.config.ts`); a live stack would also need Redis, which this sandbox doesn't run. The specs use a
  small stateful stand-in for the backend. The server half of each flow is proven by the integration tests on
  MySQL:
  - `PlayEndpointTests`: start, complete, sweep, aggregates, charts;
  - `ModerationEndpointTests`: report → takedown → 410 → notice → appeal → restored, plus every hiding level;
  - `SeoEndpointTests`: payload, shell, embed, sitemap shard after a takedown.
- **Creator:** sign in → create release and track → upload an invalid file (plain refusal) then a valid one →
  provenance → attest → publish → public page → the chart, with its F7 note.
  - There is no audio player yet, so the anonymous play and "play counted" steps are the server tests' (P4), not the
    browser's.
- **Moderation:** anonymous report (rights claim, contact fields) → admin queue → TakeDown behind the confirmation →
  public page "This track was removed" (410) → chart without it → creator notice → appeal → admin "Uphold and
  restore" behind the confirmation → public page back.
  - Removal from the SEO payload, sitemap shard, embed and public API is asserted server-side (P5 and P6 integration
    tests).
- **Quota:** past the daily limit the creator reads the plain-language 429 message.
- **Axe:** `e2e/risk-areas-a11y.spec.ts` scans (WCAG 2.1 AA, both colour schemes, 14 runs pass) the public track,
  chart, release and genre pages, the open report dialog, creator notices, and the admin moderation, charts and
  audio cost pages. It uses the already-present `@axe-core/playwright`; no package added.
- Whole e2e suite after the fixes: **134 passed** (light and dark), plus the 26 new runs.

**Environment notes:**
- Chromium for Playwright was installed locally (`playwright install chromium`, a browser binary, not a package).
- Port 5173 was already serving a different local app ("TattooOS"). Playwright's `reuseExistingServer` would have
  tested it, so this run used this app's own dev server on port 5199 (`PLAYWRIGHT_BASE_URL`). The other process was
  not touched. Worth knowing for anyone running the suite on this machine.

**Inherited defects recorded, not fixed (outside P2–P7):**
- `index.html` `<title>` still reads "booking & studio management for tattoo shops".
- `PublicPageHeader` shows a "Register studio" link.
- `ArtistPortfolioPage` image alt texts say "Tattoo by…".
- The cookie notice covers the bottom of the screen at 360 px until acknowledged.

**Help.** Two sentences changed under existing ids, in `helpContent.ts` and the manual:
- `admin-moderation-queue`: "Take-downs, suspensions and dismissals ask you to confirm."
- `listener-charts`: "in the site header on wider screens."
Otherwise no Help change: the articles already describe the intended behaviour.

**Counts:** frontend 1,445 tests in 135 files (+2 tests); backend unchanged (unit 1,782, integration 314); e2e 134
existing plus 26 new runs, all passing.

## P9. Close: done

**Specs (section 6)** under `docs/specs/`, each one page with the question, options, recommendation, what this run
stubbed, and the owner. No library, vendor or code was added:
- `ai-fingerprint-duplicate-detection.md` (F9)
- `ai-detection-vendor.md` (F10)
- `public-site-rendering.md` (F11)
- `audio-inspection-and-worker.md` (F12, F17)
- `captcha-for-anonymous-writes.md` (F13)
- `repeat-offender-and-auto-suspension.md` (F14)
- `ai-classification-rule.md` (F15)
- `report-evidence-attachments.md` (F16)

`audio-cost-model.md` came with P7. `docs/claude/seo.md` is new (P6).

**`architecture.md`:**
- Feature Module Map: rows for Catalog, Uploads, Plays and charts, Moderation (replacing Conduct reports), SEO, and
  Audio cost.
- AllowAnonymous table in final form: public reads, plays, reports, SEO payload and shell, embed, releases, genres,
  sitemaps, robots. The planned rows are gone.
- SignalR events: `ModerationDecisionIssued`, `ModerationAppealDecided`, `ReportResolved`.
- Approved `IgnoreQueryFilters`: none added after P1 (P1's slug checks are approved there); the sitemap row was removed
  with the old query.
- Decisions Log entries for **D11a–d**, the placeholder set, the ContentReport adaptation, decision-history restore,
  SEO paths and robots, the meter registration, and **no package flag**.

**Help sync check** (verified in the files on 2026-11-28; each article id is in `helpContent.ts`, as a manual
`<section id>` and in its nav):

| Phase | Articles added or edited | Tour steps |
|---|---|---|
| P2 | `listener-ai-labels`, `creator-ai-provenance`, `admin-ai-provenance` | creator "Your tracks", admin "AI provenance" |
| P3 | `creator-upload-limits`, `admin-creator-upload-limits`; `creator-ai-provenance` edited | creator "Your tracks" edited |
| P4 | `listener-charts`, `creator-play-counts-and-filtering`, `admin-charts` | listener "Charts", admin "Charts", creator "Your tracks" edited |
| P5 | `listener-report-content`, `creator-moderation-notices-and-appeals`, `admin-moderation-queue`; `admin-creator-upload-limits` edited (suspension); FAQ `faq-reported` rewritten; `creator-conduct-reports` and `admin-conduct-reports` removed | listener "Report a problem", creator "Moderation notices", admin "Moderation" |
| P6 | `creator-your-public-pages`, `admin-seo-and-sitemaps` | creator "Your public page" |
| P7 | `admin-audio-cost-model` | admin "Audio cost" |
| P8 | `admin-moderation-queue` and `listener-charts` edited (dismissal confirmation; header link on wider screens) | none |
| P9 | no Help change (documentation only) | none |

- Every tour target exists in the code. The three `*-help-button` ids are inherited and built dynamically.
- "No Help change" reasons recorded per phase: P6 has no listener or admin tour step (no control); P7 has no creator or
  listener change (admin-only surface); P9 is documentation only.

**Final self-check (2026-11-28):**

- [x] Backend and frontend build clean, zero warnings, all green:
  - `dotnet build -c Release --no-incremental`: 0 warnings;
  - unit 1,782, integration 314;
  - `tsc -b` clean; lint 0 errors / 7 warnings (baseline); vitest 1,445 in 135 files;
  - e2e 134 existing plus 26 new runs.
- [x] **Package drift:** `git diff --stat f03d284 -- '*.csproj' package.json pnpm-lock.yaml` is empty. Measured against
  `f03d284` rather than `main`, because the pre-run cleanup's two security pins are not on `main` (P0 deviation).
- [x] **Section 3 files:** `git diff --name-only f03d284` was reviewed against the list.
  - Not touched: Pena e Artë, `k8s/`, `docker/`, CI, manifests, `.env`/Vault, Auth/Identity/JWT/OAuth code,
    `OpenTelemetryExtensions`, merged migrations (only new migrations plus the model snapshot), and the dormant
    billing, payments, promo and referral modules.
  - Touched by design: `PlanLimitService` and its tests (the active Plans path, §3 exception); `OwnerLayout.test.tsx`
    import only (P5); `Program.cs` additive meter registration (P7).
- [x] **Every new endpoint** has `.RequireAuthorization` with the right policy and a validator, or an AllowAnonymous
  row. The P5 integration matrix covers all 16 admin moderation routes; other phases test 401 and 403 per route group.
- [x] **Ownership:** another creator gets 404, with an integration test for each case: creator stats, upload start and
  complete, provenance, publish, notices and appeals, and the catalogue writes from P1.
- [x] **Visibility:** every public surface composes `CatalogVisibility`.
  - Each hiding level (hidden, release taken down, creator suspended, draft) is tested on the track read, chart read,
    SEO payload, shell and embed.
  - The sitemap after a takedown is tested.
- [x] **No PII in logs:**
  - every new log template carries ids, counts and outcomes only (reviewed);
  - the moderation flow's integration test captures all logs and asserts no email or name;
  - the moderation email warning no longer logs the exception, whose message could carry an address (fixed in P9).
  - **Gap:** the whole integration suite was not run with a global log-capture assertion; the capture covers the
    moderation flow, which is where contact data lives.
  - Rows store IPs only as HMACs of the /24 or /48 prefix (`IpPrefixHash`, `SourceIpHash`, 64 hex characters) and
    device ids only as HMACs. Migration SQL reviewed.
- [x] **No secrets** in the diff (`grep -iE "pepper|secret|apikey|token.?key"` reviewed).
  - The key and pepper exist only as option names.
  - **Fixed in P9:** a literal JWT test key that P1 added to `AccountDeletionIntegrationTests` is now generated per run.
  - The inherited `ApiTestHost` signing key literal is recorded, not changed.
- [x] **Migrations** backward-compatible, SQL reviewed:
  - additive tables and indexes, except `AddModeration`, which renames and reshapes `conduct_reports` in place
    (rows kept, statuses mapped);
  - each has a `Down`. **Gap:** the `Down` methods were not executed.
- [x] **Every new view** has loading, error and empty states and works at 360 px (P8 audit table and flows).
  Release and genre pages were not run at 360 px.
- [x] **Help updated** per phase (table above).
- [x] **Nothing built beyond its stub** (sections 2.2 and 6): no fingerprinting, detection, CAPTCHA, auto-suspension,
  classification, evidence uploads or style metadata.
- [x] Run report written.

## Summary

**Built, per phase:**
- **P1** foundations: visibility rule, state machines, ownership guards, account deletion that keeps the work.
- **P2** provenance and a versioned attestation before publishing.
- **P3** upload abuse: server-built keys, sniffing, quotas, trust tiers, identical-file detection.
- **P4** plays: signed ingestion (off by default), a fraud sweep with 13 reason codes, aggregates, versioned weekly
  charts, staff picks, creator and admin views.
- **P5** moderation, adapted from conduct reports in place: reports, decisions with frozen statements of reasons,
  appeals with exact restore, flags, protected names, 410 propagation.
- **P6** SEO: one payload for the SPA and crawlers, JSON-LD, thin-page guard, slug redirects, sharded sitemaps,
  generated robots.txt, embed shell.
- **P7** audio cost: config-driven estimates, metering and a budget gauge.
- **P8** audit and fixes, end-to-end flows, axe scans.

**Deviations** (each detailed in its phase section):
- Routes follow `/api/v1` and `/api/v1/platform`.
- The creator profile is `Artist`, and public creator pages stay at `/artist/:slug`.
- The per-device daily cap maps to `DuplicateWithinWindow`.
- Decisions carry `CreatorArtistId`, and appeals restore through the decision history.
- Creation-time protected-name screening is not hooked (Auth area); publish is screened instead.
- robots.txt does not disallow private pages (noindex is kept visible).
- The chart cache is a 5-minute HTTP cache; Monday closes the previous week.
- e2e flows run on mocked routes, as the existing suite does; the server halves are integration-tested.
- Package drift is measured against `f03d284`.

**Open decisions (stub used):**
- F1 retention: `Retention:PlayEventDays` unset; the purge deletes nothing and the health check warns.
- F2 policy text: `[PLACEHOLDER: Legal wording pending]` on grounds, redress, good faith and reporter outcomes.
- F3 attestation wording: v0 placeholder.
- F4 "in the style of": nothing built; disclosure text is not scanned.
- F5 upload limits: configuration placeholders (P3 table).
- F6 budget: unset; the gauge reports only.
- F7 anonymous and embed plays: not counted toward charts.
- F8 chart formula: distinct listeners, then plays; Hype = New tier or under 1,000 creator plays.
- F9 near-duplicates: SHA-256 only.
- F10 AI detection: not built.
- F11 rendering: interim crawler shell.
- F12 worker and inspection: ports and no-op implementations.
- F13 bot challenge: honeypot and rate limits.
- F14 repeat offenders: signals unset; no auto-suspension.
- F15 AI classification: column null.
- F16 evidence: text and URLs only.
- F17 bitrate floor: not enforced.
- F18 trust tier: gates quotas only.
- F19 device cookie: off.
- F20 detached profiles: display name kept; no erasure path for the work.

**Tests against the G3 baseline:**

| Suite | G3 baseline | Now |
|---|---|---|
| Unit | 1,601 | **1,782** (+181) |
| Integration | 244 | **314** (+70) |
| Frontend | 1,391 in 128 files | **1,445 in 135** (+54) |
| e2e | 134 existing (passing) | 134 existing, plus 26 new runs (flows and axe, light and dark) |

**Known gaps:**
- Audio:
  - near-duplicate audio not detected (F9);
  - no AI detection (F10);
  - no real audio inspection (duration, bitrate, F12, F17);
  - no player, so no browser-side play flow;
  - originals share the public bucket (P3 risk; needs a bucket or CDN rule). **Resolved in code 2026-11-30 (PD4, D9):**
    audio goes through `IAudioStorage` on a private bucket; creating the bucket is pending Phi
    (`docs/infra/private-audio-bucket.md`).
- SEO:
  - the interim crawler shell is the main scaling and compliance risk (F11);
  - Rich Results Test and OG preview not reached from the sandbox;
  - schema.org pages not opened;
  - `nginx -t` not run;
  - no public genre index page.
- Operations:
  - play ingestion load test (`load-tests/play-ingestion.js`) not run;
  - R2 presign behaviour not verified against R2;
  - migration `Down` methods not executed;
  - no global log-capture assertion across the whole integration suite;
  - the strike count includes decisions later reversed (F14 spec recommends excluding them before setting thresholds).
- Inherited (recorded, not fixed):
  - IP-keyed rate-limit partitions still hold the raw address in Redis;
  - tattoo-era wording in `index.html`, the public header ("Register studio") and portfolio alt texts;
  - the cookie notice covers controls at 360 px until acknowledged;
  - the `ApiTestHost` signing key literal;
  - port 5173 on this machine serves another app.
- Placeholders: the full list is in the Decisions Log entry dated 2026-11-28 and in each phase's section.

**Benchmark checks:**
- Each phase cites its sources in the prompt's benchmark notes; this run re-checked or relied on:
  - R2 pricing, verified 2026-11-24 ([Cloudflare](https://developers.cloudflare.com/r2/pricing));
  - Google sitemap limits ([build a sitemap](https://developers.google.com/search/docs/crawling-indexing/sitemaps/build-sitemap),
    [large sitemaps](https://developers.google.com/search/docs/crawling-indexing/sitemaps/large-sitemaps));
  - dynamic rendering ([Google](https://developers.google.com/search/docs/guides/dynamic-rendering));
  - Open Graph music types ([ogp.me](https://ogp.me/)).
- Category gaps shipped below the peer standard, flagged:
  - no third-party fraud or AI-detection vendor (Beatport uses Beatdapp);
  - no server-side rendering (Beatport and Bandcamp are server-rendered);
  - no audio fingerprinting.

**Verify locally:**

```bash
git checkout feat/risk-areas-hardening
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # local MySQL running
dotnet format SynthCrate.slnx --verify-no-changes
git diff --stat f03d284 -- '*.csproj' 'package.json' 'pnpm-lock.yaml'    # expect empty
cd frontend && corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm exec vitest run
corepack pnpm exec playwright install chromium                          # once
# If port 5173 is taken by another app, serve this one elsewhere and point Playwright at it:
corepack pnpm exec vite --port 5199 --strictPort &
PLAYWRIGHT_BASE_URL=http://localhost:5199 corepack pnpm exec playwright test
```

Nothing was pushed. `feat/risk-areas-hardening` stays local, per the runbook. Merging the pre-run cleanup and this
branch into `main` is Phi's call.

## Post-run review fixes (2026-11-28, before the PR)

Phi asked for the branch to be reviewed and its PR opened when ready. Before that, the pre-run cleanup was merged into
`main` as PR #18, with a merge commit, so this branch's history stays a clean continuation. A `/code-review high` of
`main...feat/risk-areas-hardening` found nine defects and one minor one, all in this run's own code. All ten are fixed
in one commit, with tests:

| # | Area | Defect | Fix |
|---|---|---|---|
| 1 | Charts | A rebuild that recomputed an older week (a genre chart left over from last week) retired the live Top 100 and Hype charts of the current week. | `WriteAsync` only supersedes current snapshots that are not for a later week; an older week's new version is kept as history. A genre chart left with no eligible track gets an empty version. |
| 2 | Charts | `ChartComputeJob` and `ChartSnapshotRebuildJob` lock per method, so they could run together and write two current versions with the same number. | Both jobs take one Hangfire distributed lock, `ChartComputer.LockResource`. No unique index: `GenreId` is nullable and MySQL treats NULLs as distinct, so it would not cover the overall charts. |
| 3 | Moderation | A track takedown left its release and creator SEO payloads, which list the track, cached for up to 10 minutes. | Propagation also removes the release and creator keys of every affected track, whatever the target type. |
| 4 | Moderation | Upholding an appeal against one suspension lifted it even while another suspension still applied. | The creator stays suspended while a later suspension is in force, or an earlier one when this decision found them already suspended. Same-instant decisions are ordered by their frozen status. |
| 5 | Uploads | Replacing a track's audio counted the old and new file against storage, so a valid replacement near the limit was refused. | Completion checks only the growth (none when the new file is no larger). The start step's "any room left" check is skipped for a replacement. |
| 6 | Uploads (frontend) | Picking a file that was too large used up one of the day's uploads before the size check. | `GET /creator/upload-quota` now returns `maxFileBytes`, which only the creator's own read fills. The uploader refuses a file over that size before calling start. The post-start check stays as a fallback. |
| 7 | SEO | Leaving a slug that once redirected to another creator kept the redirect pointing at that earlier owner. | The existing row is retargeted to the latest holder (`SlugRedirect.Retarget`). |
| 8 | SEO | A mixed-case slug URL got its own cache key, so a takedown left that copy cached. | `CatalogCacheKeys` lowercases every slug. |
| 9 | Uploads | If handing a track to processing failed after its hash was saved, every retry skipped it as "already hashed". | A hashed track still `Uploaded` is handed to processing again. |
| 10 (minor) | Charts | A track restored on appeal stayed off the charts until the daily run, because the rebuild only recomputed weeks that still ranked it. | The rebuild also recomputes the live week (`ChartComputer.LiveWeekStart`, which the daily job now uses too). |

**Test changes:**
- 13 new unit tests and one new vitest case.
- `HashOriginalJobTests.IsIdempotent` changed because the behaviour changed (fix 9). Its fake gateway now moves the track to `Processing`, as a real hand-off does. Its assertions are unchanged.

**Help:** the upload-limits article and the user manual say that a file that is too large does not count toward the
daily limit. No tour change.

**Suites after the fixes:**
- build: 0 warnings;
- unit: 1,795;
- integration: 314;
- frontend: vitest 1,446 in 135 files, lint 0 errors / 7 warnings, `tsc` clean;
- format: clean;
- packages: no drift.

**Local dev database (runbook stage 4, done now):**
- Created a gitignored `.env` from `.env.example`. The required local secrets are random values generated at runtime and never printed. `MYSQL_HOST_PORT=3307`, because the native MySQL80 service holds 3306.
- Started only the compose `mysql` service (`synthcrate_mysql`, database `synthcrate_dev`).
- Applied every migration with `dotnet ef database update`.
- Checked with a read-only query: 68 tables, all matching `^[a-z][a-z0-9_]*$`, `hangfire_*` or `__EFMigrationsHistory`.
- Compose Redis still hardcodes host port 6379, which the Pena e Artë Redis container holds. Remap it before starting the API locally, and never point this app at that container.

**CI on PR #19:** the "Docker images build" job's nginx smoke test failed on three checks that predate P6:
- **Fixed in the template:** `/embed/x` must be `noindex, nofollow`. P6 had replaced the `$robots_tag` map value with a literal `noindex`; the map value is back.
- **Fixed in the template:** `/robots.txt` must answer with no backend. A static fallback with the same Disallow rules now serves when the API returns 5xx, which also stops crawlers from treating a 5xx as "disallow everything".
- **Changed in `ci.yml`:** the bot-UA check used `/s/:slug`, a studio route that SynthCrate removed. It now uses `/track/:slug`, a live crawler route, and asserts the same thing.

The whole smoke script passed locally against the built image (on port 18081, because 8081 is reserved on this machine). `nginxFraming.test.ts` has two new cases. No Help change.
