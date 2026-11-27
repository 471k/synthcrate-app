# Run report: risk-areas hardening (started 2026-11-27)

**Prompt:** `docs/claude/overnight-prompt-risk-areas-2026-11-24.md` · **Branch:** `feat/risk-areas-hardening`, created
from `chore/pre-run-cleanup` at `f03d284` (runbook `overnight-runbook-2026-11-27.md` stage 5.1: the cleanup is not on
`main`, so the branch was made first and section 0.1 took its resume path) · **Run by:** Claude Code, autonomous.
**Status:** IN PROGRESS. Resume from the first unchecked phase below.

## Progress

- [x] P0 Gates (no code)
- [x] P1 Foundations
- [ ] P2 AI provenance
- [ ] P3 Upload abuse
- [ ] P4 Play-count and chart fraud
- [ ] P5 Impersonation, rights claims, takedowns
- [ ] P6 Catalog-scale SEO
- [ ] P7 Audio cost
- [ ] P8 Accessibility, states, confirmations, end-to-end
- [ ] P9 Close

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
