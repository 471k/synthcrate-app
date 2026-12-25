# Backend Instructions — ASP.NET Core 10

> Load this file when working on anything in `SynthCrate.API`,
> `SynthCrate.Application`, `SynthCrate.Domain`, or
> `SynthCrate.Infrastructure`.

---

## Project Layout

```
SynthCrate.API/
├── Endpoints/              one static class per feature (ArtistEndpoints.cs)
├── Middleware/             ExceptionMiddleware.cs, RequestIdMiddleware.cs, RequestLoggingEnrichment.cs
├── Extensions/             ServiceCollectionExtensions per concern; FeatureSwitchExtensions.cs (dormant modules)
└── Program.cs              minimal, just wires extensions

SynthCrate.Application/
├── Artists/                the creator's profile and portfolio
│   ├── Commands/           UpdateArtistCommand + Handler (+ validator in the same file or Validators/)
│   └── Queries/
├── Auth/  Social/  Reviews/  Saved/  Public/  Moderation/  Feedback/  Notifications/
├── Help/  Onboarding/  Platform/  Traffic/  Files/  Plans/
├── Common/Guards/          OwnershipGuard (see "Ownership" below)
└── Billing/  Payments/  PromoCodes/  Referrals/  Studios/   dormant (architecture.md, "Feature switches")

SynthCrate.Domain/
├── Entities/               pure C# classes, no EF attributes here
├── Enums/                  ReportStatus.cs, SocialPlatform.cs, ...
├── Interfaces/             ICurrentUser, IRealtimeNotifier, IDormantStudioContext (dormant), ...
└── Exceptions/             DomainException base + specifics

SynthCrate.Infrastructure/
├── Persistence/
│   ├── AppDbContext.cs
│   ├── Configurations/     IEntityTypeConfiguration per entity
│   └── Migrations/         InitialBaseline + HangfireSchema (regenerated 2026-11-27, snake_case tables)
├── Services/               Identity, R2 storage, notifications (Resend email, Twilio SMS), GeoIP, social OAuth,
│                           POK and Stripe plumbing (dormant)
├── Hubs/                   SignalR hubs
└── Jobs/                   Hangfire job classes

SynthCrate.Contracts/
├── Requests/               input DTOs
└── Responses/              output DTOs
```

---

## Endpoint Pattern

Always use Minimal API. Group by feature. One file per feature group. Every endpoint carries
`.RequireAuthorization("<policy>")` or, for the exceptions listed in `architecture.md`, `.AllowAnonymous()`.

```csharp
// Endpoints/ArtistEndpoints.cs
public static class ArtistEndpoints
{
    public static void MapArtistEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/artists");

        group.MapGet("me", GetMyArtist).RequireAuthorization("CreatorAndAbove");
        group.MapPut("{id:guid}", UpdateArtist).RequireAuthorization("CreatorAndAbove");
    }

    private static async Task<IResult> UpdateArtist(
        Guid id, UpdateArtistRequest request, ISender mediator, CancellationToken ct)
    {
        ArtistResponse result = await mediator.Send(new UpdateArtistCommand(id, request), ct);
        return Results.Ok(result);
    }
}
```

A dormant module's groups are mapped only through `MapDormantModules` (`architecture.md`, "Feature switches"); never
map one directly in `Program.cs`.

---

## MediatR Pattern (CQRS)

One command/query per use case. Handler in the same folder. The caller comes from `ICurrentUser`; never pass a
user id or role through the request when it is the caller's own.

```csharp
// Application/Artists/Commands/UpdateArtistCommand.cs
public record UpdateArtistCommand(Guid Id, UpdateArtistRequest Request) : IRequest<ArtistResponse>;

public class UpdateArtistHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<UpdateArtistCommand, ArtistResponse>
{
    public async Task<ArtistResponse> Handle(UpdateArtistCommand command, CancellationToken ct)
    {
        // The creator who owns the profile, or an admin; anyone else gets 404.
        Artist artist = await OwnershipGuard.LoadOwnedArtistAsync(db.Artists, command.Id, currentUser, ct);
        // business logic here
    }
}
```

---

## Ownership

SynthCrate has one global catalog: no tenant filter scopes a caller to anything (architecture.md, Decisions Log,
"Tenancy: global catalog + ownership guards"). So every handler that **writes an owned row, or reads a non-public
one**, checks ownership with `Application/Common/Guards/OwnershipGuard`:

- **404, never 403.** A missing row and someone else's row answer the same `NotFoundException`, so ids can't be probed.
- **Admin passes.**
- **No reliance on a query filter.** Ownership is compared explicitly against the row's owner user id
  (`Artist.UserId` for a creator's rows).
- **Every owned write and non-public read has an integration test** proving another user gets 404
  (`OwnershipEndpointTests`, `ArtistSocialEndpointAuthorizationTests`).

Uploads follow the same rule: presigned keys are `{userId}/…`, and a caller may only reference their own prefix.

**Profile images (D16, CP3).** The profile photo and header image use their own flow on the public bucket
(`IR2Service`), not the generic presign: `POST /api/v1/artists/{id}/images/{photo|header}/upload` presigns a PUT to
`images/creators/{artistId:N}/incoming/{uploadId}`; `/complete` checks size (`ProfileImages:MaxBytes`, 5 MB), magic
bytes (`ImageSniffer`: JPEG, PNG, WebP) and refuses EXIF, then copies to the final key and sets `ProfileImageUrl` or
`HeaderImageUrl`. Keys are built only in `ProfileImageKeys` from ids; the client sends back only the upload id. Every
route goes through `OwnershipGuard` and refuses a suspended creator. Logs carry artist id, kind, size and format,
never the URL or key.

**Release covers and the shared image pipeline (D18, CV1–CV8).** The completion steps live in
`Application/Common/Images/PublicImageUpload` (`VerifyAndPromoteAsync`: HEAD → size → sniff → extension match → EXIF →
copy → delete staging, every refusal deleting the staging object and answering 422; `DeleteIfUnderPrefixAsync` for the
replace/remove rule) with `ImageSniffer` and `ImageUploadMessages`. Profile images and covers both use it, under the
`image-presign` / `image-complete` rate limits. Covers: `POST /api/v1/creator/releases/{id}/cover/upload` and
`/complete`, `DELETE .../cover` (`Application/Catalog/Covers`), `CatalogOwnershipGuard` + suspension check, 10 MB
(`ReleaseCovers:MaxBytes`), keys only from `ReleaseCoverKeys` (`images/releases/{releaseId:N}/...`). The key is stored in
`Release.CoverObjectKey`; every response maps it to a URL with `ReleaseCoverUrls`, and public payloads only when the
release is publicly visible (`ReleaseCoverUrls.ForPublicTrack`, `CatalogVisibility.IsPubliclyVisible(release, artist)`).
A cover change drops the affected cached pages through `CatalogChangeEffects.InvalidateReleaseCoverAsync` (the side-effects
service shared with moderation and the delete flow; no chart rebuild, no sitemap regeneration).
`StoredObjectReferenceReader` source 14 protects cover keys, soft-deleted releases included. `DeletedCatalogPurgeJob` deletes the cover of a release
deleted past the 30-day restore window and clears the key (D22, DL3b), after which the reader no longer protects it.

**Audio is private by construction (PD4, 2026-11-30).** Track uploads and originals (`AudioKeys`: `audio/incoming/`,
`audio/original/`) go only through `IAudioStorage` (`Domain/Interfaces/IAudioStorage.cs`), implemented by
`R2AudioStorage` on the private bucket `CloudflareR2:AudioBucketName` with its own `r2-audio` S3 client. The interface
has **no public-URL member** (a unit test enforces it), so no code path can hand out a public link to audio. Never use
`IR2Service` for audio objects: it is the public bucket, and `PublicBucketAudioGuard` logs a Warning for any `audio/`
key that reaches it. Outside Development/Testing the API refuses to start without the audio bucket (PD20); in
Development/Testing it falls back to the public bucket with one Warning (PB1). Wiring: `AudioStorageRegistration`.
Buckets (PD22, CF1): production `synthcrate-prod-audio`, local dev `synthcrate-dev-audio` (put the dev one in
`.env` as `R2_AUDIO_BUCKET_NAME`; never point a local run at the production bucket). Operator steps:
`docs/infra/private-audio-bucket.md`.

Dormant modules (Billing, Payments, PromoCodes, Referrals) are still keyed on a studio. They resolve "the caller's
studio" through `IDormantStudioContext` (`Studio.OwnerEmail` equals the caller's email; `RequireStudioIdAsync`
throws 404 when there is none). It is a stand-in until monetization rekeys them; don't use it in new code.

---

## FluentValidation Pattern

One validator per command/request. Registered automatically via assembly scan.

```csharp
public class RegisterCreatorValidator : AbstractValidator<RegisterCreatorCommand>
{
    public RegisterCreatorValidator()
    {
        RuleFor(x => x.Request.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Request.FirstName).NotEmpty().MaximumLength(100);
    }
}
```

The pipeline behavior is registered once (`ValidationBehavior<,>`).

---

## RBAC Policies

Defined once in `Extensions/AuthorizationExtensions.cs`. Never redefine inline.

```csharp
.AddPolicy("ListenerOnly",     p => p.RequireRole("listener"))
.AddPolicy("ListenerAndAbove", p => p.RequireRole("listener", "creator", "label_manager", "admin"))
.AddPolicy("CreatorAndAbove",  p => p.RequireRole("creator", "label_manager", "admin"))
.AddPolicy("LabelManagerOnly", p => p.RequireRole("label_manager", "admin"))
.AddPolicy("AdminOnly",        p => p.RequireRole("admin"));
```

A policy says which roles may call an endpoint; it never says which rows. Rows are `OwnershipGuard`'s job.
`label_manager` is dormant until labels are designed.

**Local dev sign-in (2026-11-29).** `DevAuthEndpoints` (`POST /api/v1/dev/sign-in`) is mapped only when
`DevAuthEndpoints.IsAllowed`: the Development environment and `DevAuth:Enabled=true`. `DevSignInCommand` issues the
ordinary tokens of a seeded demo account (`Application/Auth/DevAccounts.cs`; `DataSeeder` behind `Seeding:Enabled`),
so every policy and ownership guard applies as for a password sign-in. Never set either switch outside a local machine.

---

## SignalR Hubs

Hubs put each connection in its user's group on connect; there are no studio groups.

```csharp
// Infrastructure/Hubs/NotificationHub.cs
[Authorize]
public class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        string? userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userId, out Guid uid))
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(uid));   // "user:{userId}"
        // admins also join "platform:admin-notifications"
        await base.OnConnectedAsync();
    }
}
```

Push through `IRealtimeNotifier`, from a handler or a job, never from an endpoint. The event names are in
`architecture.md`, "SignalR".

---

## Error Handling

Use `ExceptionMiddleware` globally. Never try/catch in handlers unless
you're doing domain-specific recovery.

```csharp
// Domain/Exceptions/DomainException.cs
public abstract class DomainException(string message) : Exception(message);
public class ConflictException(string message) : DomainException(message);
```

ExceptionMiddleware maps exception types to HTTP status codes centrally. An exception type nothing throws is
deleted with its mapping (the extraction removed five tattoo ones).

---

## Serilog Convention

```csharp
logger.LogInformation("Artist profile {ArtistId} updated", artist.Id);
```

Always use structured properties. Never string interpolation in logs, and never PII (ids only).
The request middleware enriches every log with `user_id` and `request_id` automatically — do not add them
manually per log line. (The template's `tenant_id` enrichment went with tenancy.)

## AI detection pipeline (2026-11-28)

`HashOriginalJob` requests an `Upload` scan (`IAiScanRequester`, one open scan per track) in the same save as the hash,
and only on its success path. `AiDetectionDispatchJob` (every minute, one at a time) drains pending scans under the
vendor quota kept in Redis (`IAiDetectionQuota`), presigns the original for `AiDetection:PresignedUrlTtlMinutes`, calls
`IAiMusicDetector` (SH Labs adapter; the fake on the Testing environment only), saves after each scan, and raises the
mismatch flags (`AiScanFlagRules`); `AiDetectionRescanSweepJob` queues the periodic rescan. Read models map the latest
**completed** scan through `AiDetectionText.ToPublic` only. Detection never gates, removes or ranks anything (AD6).
**Never log the presigned URL** (a bearer credential to unreleased audio), the API key or a request body: the SH Labs
client has every HTTP logger removed, and adapter tests assert no log line carries them. The key comes only from
`AiDetection__ShLabs__ApiKey` or Vault.

### Local setup (small-fixes P9, 2026-11-29)

AI detection runs locally only with a dev R2 bucket and an SH Labs key in `.env` (names below; never put values in
a tracked file). Without them the app still starts; uploads or scans just don't happen.

| `.env` variable | Mapped to | Without it |
|---|---|---|
| `R2_ACCOUNT_ID`, `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`, `R2_BUCKET_NAME`, `R2_PUBLIC_URL` | `CloudflareR2__*`: `start.sh` for the host run, the `api` service in `docker-compose.yml` for containers | `NullR2Service` and `NullAudioStorage` are registered (`InfrastructureServiceExtensions.cs`, `AudioStorageRegistration.cs`). The upload command's presign (`UploadCommands.cs`) throws "Cloudflare R2 is not configured.", so the upload fails before any scan is queued |
| `R2_AUDIO_BUCKET_NAME` (+ optional `R2_AUDIO_ACCESS_KEY_ID`, `R2_AUDIO_SECRET_ACCESS_KEY`) | `CloudflareR2__Audio*`, same places | Development: audio uses the public dev bucket, one Warning (PB1). See `docs/infra/private-audio-bucket.md` |
| `SHLABS_API_KEY` | `AiDetection__ShLabs__ApiKey`: `start.sh:66`, and the `api` service in `docker-compose.yml` | `NotConfiguredAiMusicDetector`; scans stay `Pending` |
| `NOTIFICATION_PREVIEW_LINK_KEY` (D32) | `NotificationPreview__LinkKey`: `start.sh` (generated for a new `.env`), and the `api` service in `docker-compose.yml` | `POST …/preview-link` answers 503 and the app shows the simplified email preview |

The dev buckets exist (D13, D14): `R2_BUCKET_NAME=synthcrate-dev-public` with its r2.dev address in `R2_PUBLIC_URL`,
and `R2_AUDIO_BUCKET_NAME=synthcrate-dev-audio`. One key with Object Read & Write on both goes in `R2_ACCESS_KEY_ID` /
`R2_SECRET_ACCESS_KEY`; the audio key pair stays empty, so audio uses that key (PD26, PB2).

- **Detector choice** (`AiDetectionRegistration`, `AiDetectionServices.cs:159-190`): the `Testing` environment gets
  `FakeAiMusicDetector`; any other environment with a key gets SH Labs; otherwise not configured. Development never
  gets the fake. That is deliberate (AD1/AD3); whether to add a Development-only fake is an open question for Phi (D4).
- **Readiness** (`AiDetectionReadiness`): scans run only when the detector has a key **and** the audio storage is
  configured (`IAudioStorage.IsConfigured`). A key with no R2 still counts as not configured.
- **What the log shows** (`AiDetectionJobs.cs:42`, `:48`), every minute: `AiDetectionDispatchJob: not configured,
  {Pending} pending` while unconfigured, `AiDetectionDispatchJob: disabled` when `AiDetection:Enabled` is false
  (it is true in `appsettings.json`).
- **Limits** are configuration (`AiDetection:Limits`, defaults 10/minute, 500/day, 10,000/month; open item O1 is
  the real plan's numbers). Each scan sends SH Labs a presigned link to the original; Legal must review that before
  launch (O2).

## Clocks

Two defect classes, each with its own fix. Name the class in the PR so the fix matches it.

1. **Time of day read from the wall clock.** Code or a test reads `DateTime.UtcNow` and its answer
   depends on *when* it runs: "now + 3 h" crosses midnight in the user's zone, a fixture date passes the
   year end, `AddMonths` clamps on the 29th-31st. Fix: inject `TimeProvider` (registered as
   `TimeProvider.System`) and read `GetUtcNow()`; tests use a fixed instant. The nightly
   `Clock sweep` workflow (`.github/workflows/clock-sweep.yml`) finds this class by running the
   suites with the clock faked to midnights, month/year end, DST changes and a leap day.
2. **A duration timed with the wall clock.** Code measures "how long has passed" or "wait until
   now + X" with `DateTime.UtcNow`. A wall-clock step (NTP, a VM resume) stretches or cuts the
   wait. `TimeProvider.GetUtcNow()` does **not** fix this; it is the same wall clock behind an
   abstraction. Fix: the monotonic clock, `TimeProvider.GetTimestamp()` + `GetElapsedTime()`
   (or `Stopwatch`), and `Task.Delay(interval, timeProvider, ct)`. First member:
   `RedisConnectionWait`. The sweep does not find this class (it keeps the monotonic clock real),
   so look for it in review.

**The ratchet (production code only).** `ClockReadRatchetTests` counts direct wall-clock reads
(`DateTime`/`DateTimeOffset` `.UtcNow`/`.Now`/`.Today`, and `TimeProvider.System.GetUtcNow()`) per
production file, as syntax, so comments and strings never count. The counts are in
`tests/SynthCrate.UnitTests/Architecture/clock-reads-baseline.txt` (92 reads in 64 files after the
extraction, 2026-11-26) and may only go down. New code injects `TimeProvider`. When you remove reads, lower the
file's line; the test fails until you do, so the freed room can't be reused. To lower it without
hand-editing, run `UPDATE_CLOCK_BASELINE=1 dotnet test --filter ClockReadRatchetTests` once. It
rewrites only lines that fell, never raises one, and does nothing when `CI` is set. Tests are deliberately
outside it: their clock reads are mostly harmless fixture style, and the nightly sweep finds the
harmful ones by behaviour.

---

## Genres (D50, 2026-12-07)

A genre is a **family** (`ParentGenreId` null) or a **sub-genre** of a family; one level only. The UI says "genre" and
"sub-genre". Code: `Application/Catalog/Genres/`.

| Endpoint | Policy | What it does |
|---|---|---|
| `GET /api/v1/catalog/genres` | anonymous, `public-read` | `GenreOptionsResponse`: every family with its sub-genres, alphabetical, with `isActive` and `visibleTrackCount`. The creator's picker and Discover's filter read it |
| `GET /api/v1/platform/genres` | `AdminOnly` | `List<AdminGenreResponse>`: families and sub-genres with `trackCount` and `visibleTrackCount` |
| `POST /api/v1/platform/genres` | `AdminOnly` | `CreateGenreRequest(Name, ParentGenreId?)`: a family, or a sub-genre of a family. 201 with the row. Audited `genre.created` |
| `PUT /api/v1/platform/genres/{id}` | `AdminOnly` | `UpdateGenreRequest(Name, IsActive)`, both required: rename and switch on or off. The slug never changes. Audited `genre.updated` |
| `GET /api/v1/genres/{slug}?sub=` | anonymous, `public-read` | The family's page: its sub-genres with counts, and its tracks, narrowed to one sub-genre by `sub` |
| `PUT /api/v1/creator/tracks/{id}` | `CreatorAndAbove` | `UpdateTrackRequest(Title, GenreId, SubGenreId)`: the two genre keys are required in the body (`null` clears) |

Rules, each with its message:

- **Names:** required, at most 100 characters, with at least one letter or digit (422). Unique among families, and
  among one family's sub-genres, case ignored (409). A sub-genre's parent must be a family (422).
- **Slugs** (`GenreSlug`): made once from the name; `&` becomes "and"; a sub-genre's slug is its family's plus its own;
  a clash gets `-2`, `-3`. Never changed by a rename.
- **A track's choice** (`TrackGenreRules.EnsureValidChoiceAsync`, 422): the genre is a family, the sub-genre one of
  that family's, a sub-genre needs a genre, and an inactive value is accepted only when it is the track's current one.
  An unchanged pair is not checked again (D50-C4).
- **After the first publish** (`TrackGenreRules.EnsureAllowedAfterPublish`, 422): a creator fills an empty genre or
  sub-genre but can't change a filled one; an admin can (GS7b). The rule follows `PublishedAt`.
- **Publishing** (`Track.Publish`, 422): "Before publishing, choose a genre." `PublishTrackHandler` is the only caller.
- **A missing `genreId` or `subGenreId` key** on a track update is a 400 (D50-C3).
- **A sub-genre slug** is 404 on `GET /api/v1/genres/{slug}` and in the SEO payload; a `sub` that isn't the family's is
  422 "That sub-genre isn't part of this genre."

Side effects: when a **published** track's genre or sub-genre changes, `UpdateTrackHandler` runs
`CatalogChangeEffects` for the pages before and after the change (the old and new genre pages, the track, the charts),
enqueues the chart rebuild and regenerates the sitemap. Creating, renaming or switching a genre changes no cached page
(the options list is not cached).

Counts: `GenreCounts.ByFamilyAsync` / `BySubGenreAsync` group the publicly visible tracks (`WherePubliclyVisible()`), so
`visibleTrackCount` never tells how many drafts or hidden tracks exist. `trackCount` (admin only) counts every track
that isn't deleted.

Tests: `GenreEndpointTests` (integration), `TrackGenreRulesTests`, `GenreTests` (unit), `GenreSeedMigrationTests`.

## Account actions and provider sign-in (D51, 2026-12-07)

Decisions: `architecture.md` Decisions Log, AS1 to AS10, AC1, AC3 and D51-C1 to D51-C11; PD117 and AD1 (D52) for
whose Google account a confirmation is from.

### Provider sign-in (Google, Apple)

- `IOAuthTokenValidator.ValidateAndExtract` returns `OAuthUserInfo(Email, ProviderUserId, FirstName, EmailVerified,
  IssuedAt, Nonce)`. Every caller checks `EmailVerified`; a token without `email_verified: true` signs nobody in.
- `OAuthLoginHandler`: the account is found by its provider login first (`IIdentityService.FindUserIdByLoginAsync`),
  then by the verified email. Matched by email, `GetLoginMatchAsync` says whether the account has no login for the
  provider (it is stored with `AddLoginAsync`), the same one, or a **different** one (refused, generic message, a
  warning with the user id only). `RegisterOAuthUserHandler` stores the login at creation and refuses a provider
  account that already has an account.
- The provider's `sub` lives in Identity's user-logins table (in `InitialBaseline`; no migration). It is never
  returned by an endpoint and never logged.

### Confirming an account action

`POST /api/v1/account/delete`, `POST /api/v1/auth/change-email` and `POST /api/v1/account/set-password` take exactly
one confirmation (validator): the password, a Google ID token, or the token of an emailed link.

| Account | Accepts | Checked by |
|---|---|---|
| Has a password | the password only (a Google or link token is 422 "Enter your password to confirm.") | `IIdentityService.LoginAsync`, as before D51 |
| Has no password | a Google ID token or a link token (a password is a failed confirmation) | `IAccountProofVerifier.VerifyPasswordlessAsync(userId, email, action, proof)` |

- Actions are the strings in `AccountActions`: `delete-account`, `change-email`, `set-password`.
- **Google:** `POST /api/v1/account/reauth/nonce { action }` issues a nonce (`ReauthProofService`: 32 bytes, 5
  minutes, one use, bound to user id and action). The verifier checks the token as sign-in does, then
  `email_verified`, whose Google account it is, `iat` (5 minutes) and, last, the nonce.
- **Whose Google account (PD117, AD1):** `GetLoginMatchAsync` comes before any email comparison. `Same` (the token's
  `sub` is the account's stored Google login): it holds whatever email the token carries, so an account that changed
  its SynthCrate email still confirms with Google. `Different`: refused, even with the account's email. `None` (no
  Google login stored yet): the token's email must be the account's, and the login is stored when the confirmation
  holds. Don't add an email comparison back in front of the login match.
- **Emailed link:** `POST /api/v1/account/action-links { action }` always answers 202. `AccountActionLinkTokens`
  signs `{purpose, userId, action, issuedAt, tokenId}` with HMAC-SHA256; the token id is spent in Redis on first use, and
  a token older than 30 minutes is refused.
  Mail: `IEmailRenderer.RenderAccountActionLink`, to the account's current address.
- **Refusals:** every failed confirmation is `BusinessRuleViolationException(AccountProofVerifier.FailureMessage)`
  (422). A link that belongs to another user is `NotFoundException` (404). Never say which check failed.
- **Limits** (`ReauthProofService`, Redis through `IReauthProofStore` / `RedisReauthProofStore`, keys under
  `account:reauth`): 3 links per user per hour; 5 failed confirmations in 15 minutes lock the three actions for 15
  minutes. Both throw `TooManyAttemptsException`, which `ExceptionMiddleware` maps to 429 with code
  `TOO_MANY_ATTEMPTS` and a `Retry-After` header. The endpoints also sit behind the `auth` rate limiter.
- **Audit:** the three commands are `IAuditableCommand`s; `AuditMetadataBuilder` records `{ "method": ... }`
  (`password`, `google`, `email-link`) and nothing else.
- **Logs:** user id and request id only. The email, the ID token, the nonce, the link token and `sub` never reach a
  log line; `AccountActionEndpointTests` captures the logs (the request log included) and asserts it.

### Configuration

| Key | Use |
|---|---|
| `AccountActionLink__Key` (`AccountActionLink:Key`) | Base64, at least 32 bytes: signs the emailed links. From the environment or Vault, never in source. Missing in Development or Testing: an ephemeral key and a warning. Missing in Production, or unusable anywhere: the app refuses to start (`Infrastructure/Extensions/AccountActionLinkRegistration.ResolveKey`). It is not the preview-link key (D32) |

`GET /api/v1/account/me` (`GetMyAccountQuery`) answers `MyAccountResponse(Email, HasPassword, SignInMethods)`.

### Tests

Unit: `OAuthLoginCommandTests`, `RegisterOAuthUserCommandTests`, `OAuthTokenValidatorTests`,
`ReauthProofServiceTests`, `AccountProofVerifierTests`, `AccountActionLinkTokensTests`, `AccountActionCommandsTests`,
`DeleteMyAccountHandlerTests`, `RequestChangeEmailHandlerTests`, `SetPasswordHandlerTests`,
`AccountActionLinkRegistrationTests`. Integration (MySQL and Redis containers): `OAuthSignInHardeningTests`,
`RedisReauthProofStoreTests`, `AccountProofEndpointTests`, `AccountActionEndpointTests`. `AccountProofHost` wires the
production registration with a movable clock; `LogCapture` collects log lines for the PII assertions.

## Sessions, sign-in limits and the confirmed email (D68, 2026-12-25)

Decisions: `architecture.md` Decisions Log, PD191, SE1 to SE13 and PD198 to PD210.

### A session per device

- `IUserSessionService` (`UserSessionService`) is the only way to start, renew, end or list sessions. One row per
  sign-in in `user_sessions` (`database.md`). The refresh token is `{session id}.{32 random bytes, base64url}`; only its
  SHA-256 is stored.
- **Renewal** replaces the token in one conditional update on the stored hash, so of two renewals at once one wins. The
  token before it still works for 60 seconds; used later, it ends that session. Any other wrong secret is refused and
  ends nothing. Refusals stay 422 "Invalid refresh token.": `baseQuery.ts` depends on it.
- **The access token** carries `sid` (`ICurrentUser.SessionId`). Ending a session writes a mark in Redis
  (`IEndedSessionMarks`) that lives as long as an access token; `JwtBearerEvents.OnTokenValidated` refuses a marked
  one. Redis down: the token passes and a Warning is logged. A token without `sid` passes until it expires.
- **Inside a transaction** use `EndAllInTransactionAsync`, and pass its ids to `StopAccessTokensAsync` after the commit.
- **What ends sessions** (`SessionEndReason`): sign-out, "Sign out" and "Sign out everywhere else" on Your devices, a
  password change (all others), a password reset, a takeover, blocking an account (`DisableLoginAsync`), the 21st
  sign-in (the oldest), and a replaced token used again. Deleting an account deletes its rows.
- **Your devices:** `GET /api/v1/account/sessions`, `DELETE …/sessions/{id}`, `POST …/sessions/end-others`. The row is
  loaded by id and the caller's user id: 404 for everybody else, admins included (PD198).
- Hubs are mapped with `CloseOnAuthenticationExpiration`.

### Provider sign-in on an account that exists

- Matched by email and **never confirmed**: `IIdentityService` takes the account over in one transaction (password and
  other logins removed, sessions ended, email confirmed, login stored, security stamp renewed), writes the audit row
  `account.taken_over_by_verified_email` and sends a notice. **Confirmed:** the login is added and a notice sent.
- No account: 422 with the code `NO_ACCOUNT`; the sign-in page then asks before it calls `oauth/register`. A blocked or
  erased account keeps the generic answer without a code. `oauth/register` on an address with an account answers
  `ALREADY_REGISTERED`.
- **`AccountNotices`** sends every notice. It never throws, and logs the user id and the exception's type only.

### Finding an account by its address

MySQL compares addresses without accents, width or invisible characters, so `UserManager.FindByEmailAsync` also finds an account for an
address that only looks like its own. In `IdentityService`, use `FindByExactEmailAsync` to find **whose** account an address is, and
`FindByEmailAsync` only to ask whether an address is **taken** (PD210, `LookalikeEmailTests`).

### Wrong passwords at sign-in

`ISignInAttempts` (`Application/Auth/SignIn`), asked by `LoginHandler` only; never inside `LoginAsync`, which account
deletion also calls under its own lockout. Counters live in Redis through `IReauthProofStore`; keys hold a SHA-256 of
the normalised email and of the client address (`IClientAddress`). Over the limit: 429 `TOO_MANY_ATTEMPTS` with
`Retry-After`, the same for an unknown address and for a right password. A reset clears every count. Redis down: people
are let in, with a Warning.

### Requests that need a confirmed email

Put `IRequiresConfirmedEmail` on the command. `ConfirmedEmailBehavior` runs after validation, reads the database, lets
admins pass and otherwise throws `EmailNotConfirmedException` (403, code `EMAIL_NOT_CONFIRMED`). Today:
`StartOriginalUploadCommand`, `CompleteOriginalUploadCommand`, `PublishTrackCommand`. A new way to make a track public
needs the marker too. The pipeline is registered in `AddApplicationPipeline`; its order is tested.

### Limits and validators

- Every rate-limit key is a user id or a hashed address. Per user and hour: `resend-verification` 5,
  `support-attachment` 10, `feedback-create` 10, `feedback-message` 60, `help-search-log` 120.
- `Architecture/RequestValidatorTests`: a MediatR request without a validator fails the build's tests. Its list of
  exceptions can only shrink.

| Key | Use |
|---|---|
| `Jwt:RefreshTokenExpiryDays` | A session's life after its last renewal |
| `Sessions:KeepEndedDays` | When `UserSessionCleanupJob` deletes an ended session's row |
| `SignInAttempts:PerAddress`, `AddressWindowMinutes`, `PerAccount`, `AccountWindowMinutes`, `NoticeHours` | The two limits and how often the owner is told |
| `RateLimits:<policy>:*` | Overrides for the per-user limits above |

---

## Catalog search (D53, PD85, 2026-12-09)

`GET /api/v1/search?q=&type=all|tracks|releases|creators&page=` (`SearchCatalogQuery`, `Application/Catalog/Search/`).
Anonymous with the `public-read` limiter (AllowAnonymous Exceptions row). Validator: `q` 2–100 characters after
trimming, `type` in the set (default all), `page` 1–10.

- **Text match.** `CatalogSearchTerms.Parse` strips `+ - < > ( ) ~ * " @`; each remaining word of 3+ characters that
  is not an InnoDB stopword becomes `+word*` (MySQL boolean mode). No such word: an escaped prefix `LIKE` on the whole
  text, at the start of the column or of a word in it. `MATCH … AGAINST` is MySQL's, so the Application layer asks
  `ICatalogTextMatch`, implemented in Infrastructure (`CatalogTextMatch`, EF Core's `EF.Functions.Match`) on the
  FULLTEXT indexes of migration `AddCatalogSearchIndexes`: `tracks(Title)`, `releases(Title)`,
  `artists(FirstName, LastName)`. A `MATCH` must name exactly an index's columns. Never the email.
- **Tracks** rank in three tiers: title matches (relevance, then newest), then tracks whose creator's name matches,
  then tracks whose genre, sub-genre or generator name starts with one of the words (matched in memory: small managed
  tables). Paging takes one window across the tiers.
- **Visibility.** Every group and count composes `WherePubliclyVisible()`; a creator also needs a slug and at least
  one publicly visible track.
- **Shape.** `all`: 5 per group, counts capped at 50 (`CountCapped`); one type: 20 a page and `HasMore`. Track items
  are `ChartTrackResponse` (the frontend's `PublicCatalogTrack`).
- **Privacy.** The text is never logged or stored; Serilog's request log records the path without the query string
  (tested); the validator's messages never repeat it. nginx logs the path only
  too, for every request, with no IP (`log_format path_only`, errors at `crit`: PD121, PD124, PD125, D54).

## Previews (D60, PD140 to PD143, 2026-12-17)

A **preview** is a 120-second, 128 kbps AAC clip (`.m4a`, `+faststart`) cut from the middle of a track, or the whole track
when it is 135 seconds or shorter (PD140). It is what the player plays; originals are never served (PD4).

- **Made by** `PreviewRenderJob` (`Infrastructure/Jobs/PreviewJobs.cs`), a Hangfire job queued by
  `PreviewAudioProcessingGateway` after an upload is accepted. It downloads the original through `IAudioStorage`,
  measures it with ffprobe, renders with ffmpeg (`FfmpegPreviewRenderer`: an argument list, never a shell; 5-minute cap;
  stderr never logged), uploads through the existing presigned PUT and attaches the key (`Track.AttachPreview`). Three
  attempts, then the track is Failed with a plain reason. With no ffmpeg or no storage it hands the track to the
  environment's previous gateway (Dev marks it Processed; elsewhere it stays Uploaded), with one warning.
- **Keys** are built by the server only: `audio/preview/{trackId:N}/{uuid:N}.m4a` (`AudioKeys.Preview`).
- **Lifecycle:** takedown, hide and delete remove the object (`PreviewSyncJob`, queued from `CatalogChangeEffects`);
  a restore renders it again; the deleted-catalog purge deletes it with the original; `PreviewOrphanCleanupJob`
  (daily 04:40) deletes unreferenced preview objects older than 24 hours; the public-bucket orphan sweep counts
  preview keys as references (source 15).
- **Tracks that have none (PD154, D62):** `PreviewBackfillJob` (`preview-backfill`, daily 03:50 UTC) picks up to
  `Preview:BackfillBatchSize` Processed or Published tracks with an original and no preview, newest published first, whose
  release is not hidden, taken down or deleted, and hands their ids to `PreviewSyncJob`, which reads each one again (a
  takedown in between wins) and queues the render. It does nothing, with one line saying why, when the batch size is 0,
  the worker is off, audio storage is not configured or ffmpeg does not answer. Each id is marked in Redis before it is
  queued (`IPreviewBackfillMarks`, `preview:backfill:{trackId:N}`, expiring after `Preview:BackfillRetryHours`), so a
  render that keeps failing never holds up the tracks behind it; losing Redis only means an earlier retry. `Failed`
  tracks are not picked: their creators were told to upload again. The soft-delete filters stay on.
- **Reads:** `GET /api/v1/tracks/{slug}/preview` (anonymous, `preview` rate limit, visibility rule) and
  `GET /api/v1/creator/tracks/{id}/preview` (`CreatorAndAbove`, `CatalogOwnershipGuard`: the owner hears an
  unpublished track) return `{ url, expiresAt, startMs, durationMs, trackDurationMs }`, a 5-minute presigned read with
  `Cache-Control: no-store` (`Application/Previews/PreviewQueries.cs`, `API/Endpoints/PreviewEndpoints.cs`). Only a key
  under `audio/preview/` is ever signed. The URL is never logged.
- **Configuration** (`Preview`, validated at start): `Enabled` (true; the kill switch, PD143: false turns the worker
  off and both reads into 404), `ClipSeconds` 120, `BitrateKbps` 128, `UrlTtlSeconds` 300, `ShortTrackFullSeconds` 135,
  `BackfillBatchSize` 25 (0 to 200; 0 turns the daily sweep off), `BackfillRetryHours` 168 (24 to 720), `FfmpegPath`,
  `FfprobePath`, `Worker:Mode` (`InProcess` default, `Off`), `Worker:MaxAttempts` 3,
  `Worker:TimeoutSeconds` 300. `RateLimits:preview` (`PermitLimit` 120, `WindowSeconds` 60).
- **ffmpeg** is a system binary installed in the API image (`SynthCrate.API/Dockerfile`). CI has none: the one real
  render test is `[FfmpegFact]` and is skipped there; the job's logic is tested with a fake renderer.
- **Browser:** the audio host must be in `media-src` (`CSP_MEDIA_ORIGINS`, `docs/infra/content-security-policy.md`).
- **Rows** (`ChartTrackResponse`, the release page's tracks, the public track and the creator's track) carry
  `HasPreview`; the switch turned off answers the preview reads with 404 code `PREVIEWS_OFF` (`PreviewsOffException`).
- **Plays (P4):** the link carries `MinListenMs`, the live `Plays:MinListenSeconds`; the player sends the unchanged
  `plays/start` (source Web) and `plays/complete` (measured time). No new counter, no change to `PlayOptions` or
  `PlayCommands`; while ingestion is off (404, 503) or rate limited (429) the player ignores the error.
  `load-tests/play-ingestion.js` asks for the preview link first when `TRACK_SLUG` is set.
