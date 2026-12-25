# Overnight prompt: accounts and sessions (D68, 2026-12-24)

**Requester:** Phi, status page, 2026-12-24 23:18 (N68 and N69: PD190, PD191).
**Origin:** Desktop's audit of the whole app on `7bf8fd8` (private). Facts below were read from that commit; nothing was run.
**Mode:** fully autonomous, no user present. Never stop to ask. A STOP ends the run with nothing pushed.
**This is auth work.** Every rule below has a test. What can't be built as written is a STOP, not an improvisation.
**Order:** after D64 merged. It runs before D65 and D66 (PD190), so keep today's look on every page it touches.
**GitHub:** one branch, one PR; Code merges it itself under PD145 when §10 is clean, all 7 required checks are green on the PR head,
there is no conflict and no STOP. Never push to `main`, never force-push, no closing keyword followed by `#<number>`.
**Deploying:** not part of this run. CD stays disabled.

```bash
git status --short          # first. Dirty: commit `chore: checkpoint before accounts-sessions`, never a stash
git checkout main && git pull --ff-only && git checkout -b feat/accounts-sessions-2026-12-24
git config core.hooksPath .githooks
```
Leave the untracked `.claude/settings.local.json` out of every commit.

## 0. Live-state check (report and STOP if it differs)

```bash
git fetch --prune origin
git log --oneline -1 origin/main      # aa73118, "Merge pull request #90" (D64), or a later docs-only merge of D64's records
git merge-base --is-ancestor aa73118 origin/main && echo ok
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'   # Dependabot only
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline** (`aa73118`): unit 2514, integration 713, Vitest 2121, Playwright 255, built site 45, `test:csp` 18, lint 0 / 7, entry 304.3 KB.
Run the browser suite one test at a time: with two or three at once, slow axe tests pass their 30 s limit. Run every suite once, one after another. D64 touched `PublicPageHeader.tsx`; §2 names it by
content, not by line. If another fact in §2 no longer holds, STOP.

## 1. Decisions

**Phi's, record in the Decisions Log:**
- **PD190** The functional runs come before theme runs 3 and 4: accounts, upload, artist names, admin, embeds and crawlers; then D65, D66.
- **PD191** An account with an unconfirmed e-mail can't upload audio or publish. Browsing, listening and setting up a profile stay open.
- **PD195** (2026-12-25, N78) Hosting is chosen only at launch. Nothing to build here: no staging, no deploy, play counting stays off.

**Desktop's for this run (SE1 to SE13), record them too. Phi can change any of them in a word.**

| ID | Decision |
|---|---|
| SE1 | One row per sign-in in a new table. The token is stored only as a SHA-256 hash. The token is `{session id}.{32 random bytes, base64url}` |
| SE2 | Every renewal replaces the token. The one before it still works for 60 seconds (a lost answer, two tabs). After that, using it ends **that session only** |
| SE3 | A session ends 30 days after its last renewal, as today (`Jwt:RefreshTokenExpiryDays`). At most 20 per account: a new one ends the oldest |
| SE4 | The access token carries the session id (`sid`). An ended session's access token is refused at once, through a Redis mark that lives as long as an access token. Redis down: let it through and log a Warning; the token has at most 15 minutes left |
| SE5 | Sign-out ends the session on the server. A password reset ends every session. A password change ends all the others. Blocking or deleting an account ends all |
| SE6 | "Your devices" shows browser and system, first sign-in and last use. No IP address and no place, stored or shown |
| SE7 | A first Google or Apple sign-in that matches, by verified e-mail, an account whose e-mail was **never confirmed** takes that account over cleanly: password and other provider logins removed, every session ended, e-mail confirmed, provider login stored. The profile stays. An audit row and an e-mail notice say so |
| SE8 | The same sign-in on a **confirmed** account links as today, and now sends a notice that Google (or Apple) was added |
| SE9 | A password reset also confirms the e-mail: the link proves the address |
| SE10 | Wrong passwords at sign-in are counted per account: 5 in 15 minutes from one address, or 20 in an hour from anywhere. Then password sign-in answers 429 until the window ends. Google, a reset link and open sessions keep working. No permanent lock |
| SE11 | The confirmation rule (PD191) is checked on the server from the database, never from the token. Admins pass |
| SE12 | Support attachments: images only and at most 10 upload links an hour. Private storage for them comes with the upload run |
| SE13 | Google and Apple sign-up works again, for listeners. On the sign-in page the app **asks** before it creates an account; on the listener sign-up page the button is the request. Creators follow with the artist-name run (PD194) |

**Flag, never guess:** a permanent stop after many wrong passwords (§6); how long ended sessions are kept (F1; the config default is
30 days); final wording of the new e-mails (Marketing's list, `copy-placeholders-2026-11-28.md`).

## 2. Facts

| # | Fact | Where |
|---|---|---|
| F1 | One refresh token per user, in the Identity user-token table, readable, replaced at every sign-in and renewal | `IdentityService.cs:107-127`, `:141-167` |
| F2 | `ResetPasswordAsync` and `ChangePasswordAsync` don't touch it. `DisableLoginAsync` removes it | `IdentityService.cs:92`, `:169`, `:52` |
| F3 | No sign-out endpoint. The client drops its tokens: `dispatch(logout())` in four layouts and `PublicPageHeader` | `authSlice.ts`; `frontend/src/layouts/*.tsx` |
| F4 | `OAuthLoginHandler` matches by stored login first, then by e-mail, and doesn't ask whether the account's e-mail is confirmed | `OAuthLoginCommand.cs:41-73` |
| F5 | `LoginHandler` has no failure count. `DeleteMyAccountHandler` also calls `identity.LoginAsync`, under its own lockout (D53) | `LoginCommand.cs`; `DeleteMyAccountCommand.cs` |
| F6 | `IReauthProofStore` already has counters with a window, a lockout and a reset, in Redis | `ReauthProofService.cs`; `RedisReauthProofStore` |
| F7 | `POST /auth/resend-verification` exists, without a limit. `useResendVerificationEmailMutation` has no caller | `AuthEndpoints.cs`; `authApi.ts:102` |
| F8 | Confirmation links last 1 hour. `VerifyEmailPage` says "Request a new one from your account settings", where nothing offers it | `InfrastructureServiceExtensions.cs:69`; `VerifyEmailPage.tsx` |
| F9 | `VerifyEmailPage` renews the session without passing `remember`, so a session meant for one browser window moves to permanent storage | `VerifyEmailPage.tsx`, `setCredentials(...)` |
| F10 | Demo accounts are created without a confirmed e-mail | `DataSeeder.cs`, `EnsureUserAsync` |
| F11 | Three limiters (`auth`, `public-read`, `public-write`) put the address in the Redis key as it is; the newer ones hash it. `public-booking` has no user | `RateLimitingExtensions.cs:156-163` |
| F12 | The feedback dialog offers MP4, WebM and MOV; the server refuses every video. The server also accepts PDF, which nothing sends | `FeedbackDialog.tsx`, `ACCEPTED_TYPES`; `GetPresignedUploadUrlValidator.cs` |
| F13 | Pipeline order: Validation, PlanLimit, AuditLog | `Program.cs:54-56` |
| F14 | `UserOnboardingState` keeps `UserId` as a `Guid` without a foreign key; account deletion removes its rows by hand | `UserOnboardingState.cs`; `DeleteMyAccountCommand.cs` |
| F15 | `useSignalR` opens a new connection whenever the token changes | `useSignalR.ts` |
| F16 | **Nobody can sign up with Google or Apple.** `OAuthButtons` is on the sign-in page only and calls `oauth/login`, which answers "No account found with this email. Please register first." `useOauthRegisterMutation` has no caller. Help says the button creates a listener account | `LoginPage.tsx:44-93`, `:219`; `OAuthLoginCommand.cs:47`; `authApi.ts:84`; `helpContent.ts`, `sign-up-listener` step 4 |

## 3. Phases

### A. A session per device (SE1 to SE4)

- Entity `UserSession` (`SynthCrate.Domain/Entities/`), table `user_sessions`: `Id`, `UserId` (as F14), `TokenHash` (64),
  `PreviousTokenHash` (64, null), `RotatedAt`, `CreatedAt`, `LastUsedAt`, `ExpiresAt`, `EndedAt` (null), `EndReason` (enum as string,
  30: `SignedOut`, `SignedOutElsewhere`, `PasswordChanged`, `PasswordReset`, `AccountTakenOver`, `AccountBlocked`, `TokenReused`,
  `TooManySessions`), `DeviceLabel` (100, null). Index `(UserId, EndedAt)`. No query filter.
- `IUserSessionService`: start, rotate, end one, end all (optionally except one), list. Rotation is one conditional update on the stored
  hash, so two requests at once can't both win. Compare hashes in constant time. **Only the exact previous token counts as reuse;** any
  other wrong secret is refused and ends nothing (session ids are not secret).
- `IIdentityService.CreateRefreshTokenAsync` and `RefreshTokenAsync` go. Login, Google and Apple sign-in, renewal and dev sign-in use the
  service. Refusals stay 422 "Invalid refresh token.": `baseQuery.ts` depends on it.
- `DeviceLabel` from `IUserAgentParser` ("Firefox on Windows"), cut to 100 characters; the raw user agent is never stored.
- `sid` in the access token; `ICurrentUser.SessionId` (`Guid?`). Check the name the JWT handler maps `sid` to when reading it back. The SE4 check sits in `JwtBearerEvents.OnTokenValidated`. A token
  without `sid` (issued before this change) is accepted until it expires.
- Migration `AddUserSessions`: the table, and `DELETE` of the old rows (`LoginProvider` `App`, `Name` `RefreshToken` and
  `RefreshTokenIssuedAt`). Everybody signs in once more; nothing is deployed. Say so in the run report.
- Daily job `user-session-cleanup` (05:15 UTC): deletes rows ended or expired more than `Sessions:KeepEndedDays` (30) ago.
- `MapHub(..., o => o.CloseOnAuthenticationExpiration = true)` on the mapped hubs (F15 reconnects with the new token). Check the other hub hooks.
- Update the "ONE refresh token per user" comment in `baseQuery.ts`.

**Tests.** Integration: two sign-ins both renew; the old token works at 59 s and not at 61 s; reuse ends that session and not the other;
a made-up secret ends nothing; two renewals at once leave one valid token; 21 sign-ins leave 20; an ended session's access token gets
401, and passes with a Warning when Redis is down; no stored column holds a usable token. Unit: the job, the label. Vitest: `baseQuery` as before.
**Benchmark.** RFC 9700 (https://www.rfc-editor.org/info/rfc9700) §4.14: rotation with replay detection for browser clients. **Missing** today.
**Help:** `sign-in` tip: you can be signed in on several devices. Manual `#sign-in`. Tours: none.
**Commit:** `feat(auth): a session per device, with rotating hashed tokens`.

### B. Sign out for real, and "Your devices" (SE5, SE6)

- `POST /api/v1/auth/logout` `{ refreshToken }`: anonymous like the rest of `/auth` (the access token may have expired), `auth` limit,
  always 204, validator. Add it to the auth row in "AllowAnonymous Exceptions".
- One hook `useSignOut()` replaces the five `dispatch(logout())` handlers: send the request without waiting for it, clear the client at
  once. Offline, the client still signs out. The renewal and session-expired paths keep plain `logout()`.
- `GET /api/v1/account/sessions`, `DELETE /api/v1/account/sessions/{id}`, `POST /api/v1/account/sessions/end-others`: `ListenerAndAbove`,
  validators, the caller's own rows only. `OwnershipGuard` lets an admin through, and these are always the caller's own devices, so load
  the row by its id **and** the caller's user id and throw the same `NotFoundException`: another user's id is 404 for everyone, admins
  included. Record that exception to rule 1 in the Decisions Log. Admin tools for sessions come with the admin run.
- Account page, card "Your devices": label, "This device", last used, "Sign out" per row, "Sign out everywhere else" with a confirmation.
  Loading, error and "only this device" states. RTK Query, tag `Sessions`.
- Reset: end all, confirm the e-mail (SE9), clear the sign-in count (phase D), send the notice. Change: end the others, send the notice. New
  `RenderPasswordChangedNotice()`: no link with a token. `DisableLoginAsync`: end all. `DeleteMyAccountHandler`: delete the rows.

**Tests.** Integration: after sign-out neither token works; after a reset no older session renews; after a change only the current one
does; another user's session is 404; deletion leaves no row. Vitest: the hook offline and online, the card's four states. Playwright: two
browser contexts, one signs the other out.
**Benchmark.** OWASP ASVS 3.3.1 and 3.3.3 (https://github.com/OWASP/ASVS/blob/v4.0.3/4.0/en/0x12-V3-Session-management.md); SoundCloud
offers "Sign Out of All Devices" (https://help.soundcloud.com/hc/en-us/articles/360010050653). **Missing** today.
**Help:** `account-overview` (Your devices), `account-change-password` ("You stay signed in on this device" gains "and are signed out
everywhere else"), `sign-in` (signing out; a reset signs you out everywhere); manual, same anchors. Tours: none, no step points at the card.
**Commit:** `feat(account): real sign-out and a list of your devices`.

### C. A first Google or Apple sign-in on an unconfirmed account (SE7, SE8)

- In `OAuthLoginHandler`, when the account was found by e-mail (not by stored login) and its own e-mail is unconfirmed: one
  `IIdentityService` method does all of SE7 in one transaction and renews the security stamp, so older reset and change links die. A
  locked-out account is refused before anything changes, as today.
- Audit action `account.taken_over_by_verified_email`, target the user id, method the provider's name only.
- `RenderAccountTakenOverNotice(provider)` and `RenderSignInMethodAddedNotice(provider)`. The first says the password was removed, everyone was
  signed out, and to check the profile. A mail failure never undoes the sign-in.
- `RegisterOAuthUserHandler`: when the address already has an account, answer `AlreadyRegisteredMessage` instead of Identity's text, which
  contains the address.

**Tests.** Integration: password sign-up without confirmation, then a Google sign-in with that address: the old password, the old session and
an earlier reset link are all refused; the e-mail is confirmed; one audit row; one notice. A confirmed account keeps its password and
sessions and gets the other notice. A second Google sign-in sends nothing. A failure in the middle changes nothing. Logs hold no address and no provider id.
**Benchmark.** Microsoft's research on accounts prepared before their owner signs up
(https://msrc.microsoft.com/blog/2022/05/pre-hijacking-attacks): confirm the address before linking. **Partial** today.
**Help:** `account-verify-email`: a tip that a first Google or Apple sign-in confirms the address and removes a password set before that. Manual the same. Tours: none.
**Commit:** `fix(auth): a verified provider sign-in takes over an unconfirmed account cleanly`.

### C2. Sign up with Google or Apple again (SE13)

- `NoAccountMessage` gets its own exception and the code `NO_ACCOUNT` (422, same sentence). The person holds that provider account, so nothing is
  revealed. A blocked or erased account keeps today's answer **without** the code, so the page never offers to create a second one.
- `LoginPage`: on `NO_ACCOUNT`, ask in place: "There is no SynthCrate account for {address} yet. Create a listener account?", with the Terms and
  Privacy sentence of the sign-up page. "Create account" calls `oauth/register`, then `oauth/login`, with the same token; "Cancel" changes nothing.
  The address comes from the token the page already holds; it is shown, never logged or sent elsewhere.
- `ClientRegisterPage`: the same buttons. Register, then sign in; when the account exists already, just sign in. Keep `?redirect=`.
- `CreatorRegisterPage` stays as it is.

**Tests.** Integration: `NO_ACCOUNT` for an unknown address; no code for a blocked account; register then sign in with one token. Vitest: ask, create,
cancel, expired token, already registered, on both pages. Playwright (provider stubbed as in `google-sign-in-loading.spec.ts`): a new person
signs up from each page and lands signed in. **The sign-in page test must fail on today's code.**
**Benchmark.** Search for how SoundCloud or Bandcamp handle a first Google sign-in, and cite it; Desktop didn't check.
**Help:** `sign-up-listener` (steps 1 and 4), `sign-in` (step 2), `faq-google-creator` stays; manual the same. Tours: none (signed-out pages).
**Commit:** `fix(auth): sign up with Google or Apple works again`.

### D. Limit password guessing (SE10)

- `ISignInAttempts`, checked in `LoginHandler`, **not** in `LoginAsync` (F5). Build on F6's store methods; its keys take a user id today, so
  add string keys rather than bending them. Keys: a SHA-256 of the normalised e-mail, and that plus the hashed client address.
- Blocked: 429 `TOO_MANY_ATTEMPTS` with `Retry-After`, **the same for an unknown address and for a right password**. A successful sign-in
  clears that address's count; a reset clears both. Numbers in `SignInAttempts:*`.
- The first time an existing account reaches the hourly limit in 24 hours, send `RenderSignInBlockedNotice()`: what happened, and that a reset
  link works.
- `LoginPage`: on this code, "Too many wrong tries. Wait {minutes} minutes, or reset your password." with the link.

**Tests.** Integration: the 6th try from one address; the 21st from many; unknown and known addresses answer the same; the right password
is refused while blocked and works after a reset; Google still works; deleting an account keeps its own lockout; keys hold no e-mail or address.
**Benchmark.** NIST SP 800-63B-4 asks for a limit on failed tries per account (https://pages.nist.gov/800-63-4/sp800-63b/authenticators, §3.2.2).
**Partial by choice** after this: no permanent stop (§6).
**Help:** `faq-too-many-attempts` and `account-overview` say "Signing in still works"; both now explain the two limits separately. `sign-in` gains a line. Manual the same. Tours: none.
**Commit:** `feat(auth): count wrong passwords per account at sign-in`.

### E. Confirm the e-mail before uploading and publishing (PD191, SE11)

- Marker interface `IRequiresConfirmedEmail` and `ConfirmedEmailBehavior`, registered after Validation (F13). On `StartOriginalUploadCommand`,
  `CompleteOriginalUploadCommand` and `PublishTrackCommand`. Reads `IsEmailConfirmedAsync`; admin passes; otherwise
  `EmailNotConfirmedException`: 403, code `EMAIL_NOT_CONFIRMED`, "Confirm your e-mail address first. We can send the link again." The
  ownership guard in each handler stays. If anything else can make a track public, mark it too and say so.
- `GET /account/me` gains `emailConfirmed`. Limit `resend-verification`: 5 an hour per user.
- One component `ConfirmEmailNotice`: "Confirm your e-mail to upload and publish." with "Send the link again" (sent, too many, failed). In the
  creator layout for a creator whose e-mail is unconfirmed, and in the Account page's card for everyone. On the track page, "Upload audio"
  and "Publish" stay focusable and say why they don't work.
- `VerifyEmailPage`: a failed link offers "Send the link again" when signed in, otherwise "Sign in to get a new link". Fix F9.
- The confirmation e-mail says the link works for one hour.
- `DataSeeder.EnsureUserAsync`: demo accounts are confirmed, existing ones too. Test hosts: give creators a confirmed e-mail where the
  behavior is registered. Say in the run report how a hand-made local account gets confirmed.

**Tests.** Unit: the behavior. A startup test proves it is registered and that the three commands carry the marker. Integration, on each of
the three: unconfirmed 403, confirmed passes, admin passes, another user's track stays 404 for a confirmed caller; the check reads the database, not
the token. Vitest: the notice's states. Playwright: a new creator sees it, confirms, uploads.
**Benchmark.** Search for how Bandcamp or SoundCloud treat unconfirmed uploaders and cite it; Desktop didn't check.
**Help:** `account-verify-email` (step 3 and the summary), `faq-no-verification-email`, `sign-up-creator`, `creator-upload-track` (a first
step); manual the same. Tours: `creatorTour.ts`, only if a step covers the notice; say which.
**Commit:** `feat(auth): confirm your e-mail before uploading or publishing`.

### F. Limits and validators

- F11: the default partition key becomes the hashed address (reuse `HashedClientPartitionKey`'s hashing, without its signed-in branch, so
  limits stay per address). Remove `public-booking` and the `external-api` comment line.
- Per signed-in user, per hour, in `RateLimits:*`: `support-attachment` 10 (`POST /files/presign`), `feedback-create` 10, `feedback-message`
  60, `help-search-log` 120. `GET /auth/confirm-change-email` gets `auth`.
- F12: the server accepts JPEG, PNG and WebP only; so does the dialog, with a matching message. Remove its video code. Old tickets still show.
- Validators: `ConfirmEmailCommand`, `ConfirmChangeEmailCommand`, `RecordTrafficEventCommand`, `GetFeedbackReportsQuery`,
  `GetFeedbackMessagesQuery`, `GetTrafficHistoryQuery`, `GetTrafficBreakdownQuery`. `Architecture/RequestValidatorTests.cs`: a MediatR
  request without a validator fails the test, except those on a list in the test; the list holds only today's leftovers and can only shrink.

**Tests.** No limiter key contains an address; each limit answers 429; PDF and video are refused; validator tests in the house style.
**Benchmark:** not applicable (house rules). **Help:** the feedback article says "screenshots" already: no Help change.
**Commit:** `fix(api): hashed limiter keys, missing limits and validators`.

## 4. Do not touch

- `chore/extraction`, commit `c2508a9`: never pushed (public repo). CD disabled. `k8s/`, `docs/infra/cd.yml.inherited`.
- D51 and D53's account-action lockout and proofs; what account deletion keeps (Legal); the Google token checks.
- Where tokens live in the browser; the 15-minute access token; password rules. Colours, fonts, layouts (D65, D66).
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off. Dependabot PRs.

## 5. Constraints

- No new npm or NuGet package. RTK Query for all data; no `useEffect` for fetching (approved exceptions: `conventions.md`; `VerifyEmailPage`
  keeps its existing one). TypeScript strict, no `any`. C#: explicit types, no `var` for non-obvious types.
- MediatR and FluentValidation, no logic in endpoints, a validator on every endpoint, `.RequireAuthorization("<Policy>")` or an AllowAnonymous row.
- `OwnershipGuard` and a 404 integration test on every owned write and non-public read.
- Never log an e-mail, address, token, hash, provider id or device label: user id and request id only. No IP in clear anywhere. No secrets in
  source. Structured Serilog logs only, no `console.log`.
- Sessions, counters and marks live in the database or Redis, never in memory. `TimeProvider` for every clock read (`ClockReadRatchetTests`).
- EF Core only, one migration, its `Down` recreates nothing it can't. Entry chunk: at most 1.5 KB over the baseline.

## 6. Do not build blind (specified, not built)

A permanent stop after 100 wrong passwords in a row (NIST's upper limit; it lets a stranger force a reset: Phi decides). Two-step sign-in
for admins and an admin's "end this user's sessions" (admin run). Private storage for support attachments (upload run). Tokens in cookies
instead of browser storage. Shorter sessions when "Remember me" is off. Sign-up answers that don't reveal an existing account.

## 7. After each phase

```bash
dotnet build SynthCrate.slnx -c Release && dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle
```
Never start a phase on a red build. PD65: one rerun for a known flake, then STOP.

## 8. Self-test by hand

With the run skill: sign in in two browsers; sign one out from the other; reset the password and see both signed out; sign up as a creator, try to
upload, confirm, upload. Screenshots of the Account page and the notice at 1280 and 390 px in the run report.

## 9. Docs in the same change

`architecture.md` (Decisions Log: PD190, PD191, PD195, SE1 to SE13, Code's own from **PD198**; AllowAnonymous row; the job), `backend.md` (sessions,
sign-in limits, config names without values), `database.md` (the table), `frontend.md` (`useSignOut`, the notice), `copy-placeholders-2026-11-28.md`.

## 10. Final self-check

1. Clean build; unit, integration, Vitest, Playwright (dev and built site), `test:csp` green; `dotnet format SynthCrate.slnx --verify-no-changes`; lint 0 errors.
2. Each phase's first test failed before its fix; the report shows it for A, C, C2 and D.
3. `git diff --stat main`: nothing from §4. A search of the diff for logged e-mails, addresses, tokens and hashes finds none.
4. The migration runs on an empty database and on a copy of the dev database.
5. Help: every article named above changed in `helpContent.ts` and the manual; `helpScope.test.ts` green.

## 11. Deliverables

- Commits as named, plus `docs(claude): D68 decisions, notes and run report`.
- `docs/claude/overnight-prompt-accounts-sessions-2026-12-24.md` (this file, moved by Code) and
  `docs/claude/run-report-accounts-sessions-2026-12-24.md`: built, deviations, open decisions, test counts, Help surfaces, known gaps, local verify commands.
- `claude-shared\handoffs\code-instructions-desktop-<date>.md`, a refresh at the top of the newest handoff, `log.md` lines.
