# Overnight prompt: account actions without a password, Google sign-in hardening (D51, 2026-12-07)

**Requester:** Phi · **Origin:** PD103 (Google re-sign-in with an email-link fallback, 2026-12-07 02:58), PD112 (store
the Google account id, 11:24), PD113 ("Set a password", 11:24) and PD110 (admins can't clear a published track's genre,
11:12) and PD114 (GitHub: PR without merge, 11:27), all from the status page. **The full design is the spec**
`claude-shared\handoffs\desktop-spec-passwordless-account-actions-2026-12-07.md`: its §1 facts (A1–A10), §2 security
finding and §4 decisions (AS1–AS10) are part of this prompt; AQ1 and AQ2 are answered (PD112, PD113). Facts read by
Desktop from `main` `9025a5c`, 2026-12-07 11:40. · **Mode:** fully autonomous, no user present. Never stop to ask. A
STOP skips that phase and anything that depends on it: record why and continue.
**This is auth work.** Money, auth and compliance changes get extra care: every rule below has a test, and anything
you can't build exactly as specified is a STOP for that phase, not an improvisation.
**GitHub (PD114, Phi, status page 2026-12-07 11:27):** push this branch and open **one** PR, **but don't merge it**:
Phi reviews auth changes before they land. Push and open the PR only if every suite in P6's self-check is green and no
phase hit a STOP; otherwise push nothing and record "waiting for Phi". Never push to `main` directly, never force-push,
never merge, never write a closing keyword followed by `#<number>`. The go-ahead covers this branch only.

---

## 0. Before anything

### 0.1 Live-state check (STOP the whole run and report if it differs)
```bash
git status --short                                   # empty (three empty .git/stale-*-desktop-2026-12-07 files may exist: ignore)
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # both 9025a5c
git log --oneline -1 origin/main                     # "Merge pull request #70 from 471k/feat/genres-2026-12-07"
gh pr list --state open                              # only Dependabot #56 and #63
```
If `main` moved past `9025a5c`, re-read §1 on the new `main` and go on unless a fact no longer holds (then STOP that
phase).

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/account-actions-2026-12-07`.

### 0.3 Baseline
Full suite, one after another: build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`, lint,
Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`), `pnpm test:csp`, the entry-chunk budget. Expected on
`9025a5c`: 2119 / 527 / 1790 / 304 / 14, lint 0 errors / 7 warnings, entry 297.5 KB of 325 KB. One red test → PD65.
Still red → STOP. Run report: `docs/claude/run-report-account-actions-2026-12-07.md`.

---

## 1. Facts
Spec §1 (A1–A10) plus, on `9025a5c`:

| # | Fact | Where |
|---|---|---|
| F1 | `AppDbContext : IdentityDbContext<IdentityUser>`; the Identity tables (including user logins) are in `InitialBaseline`. `UserManager.AddLoginAsync` / `FindByLoginAsync` need no migration. | `Infrastructure/Persistence/AppDbContext.cs:20-21`; `Migrations/20261127170553_InitialBaseline.cs` |
| F2 | The D32 pattern: `NotificationPreviewOptions` (`KeyBytes()`), `INotificationPreviewReplayStore` (Redis single use). Copy its shape for `AccountActionLinkOptions` and a replay store; don't share its key. | `Application/Notifications/NotificationPreviewLinks.cs:12-40` |
| F3 | Genre rules: `TrackGenreRules.EnsureAllowedAfterPublish(track, genreId, subGenreId, isAdmin)` returns at once for admins (`:55`). | `Application/Catalog/Genres/TrackGenreRules.cs:53-60` |
| F4 | Account Help ids: `account-change-password` (`helpContent.ts:104`), `account-change-email` (`:118`), `account-delete` (`:132`); FAQ `faq-change-email-not-working` (`:903`). `admin-genres` added in D50. | as listed |

## 2. Decisions
PD103, PD110, PD112, PD113 (Phi, status page, 2026-12-07) and AS1–AS10 (Desktop spec). With PD112: AS7's
`signInMethods` comes from the stored logins plus `hasPassword`. With PD113: `POST /api/v1/account/set-password` is in
scope (spec §5.2). Two more Desktop decisions for this run:

| ID | Decision |
|---|---|
| AC1 | **Link key outside Production:** if `AccountActionLink__Key` is missing in Development or Test, generate an ephemeral key at startup and log a warning (links then die with a restart); **Production refuses to start** without it (as D32's preview key). Don't edit `.env`. |
| AC2 | **PD110 rule:** in `EnsureAllowedAfterPublish`, an admin's write that sets `genreId` to null on a track with `PublishedAt` set → `BusinessRuleViolationException("A published track keeps a genre: choose another one.")` (422). Clearing the sub-genre stays allowed for admins. |
| AC3 | **Linking existing accounts (PD112):** on a successful Google sign-in matched by verified email, add the external login (`google`, `sub`) if the account has none for Google; if the account already has a **different** Google `sub`, refuse the sign-in (422 generic message) and log the user id only. Sign-up stores the login at creation. Apple: the same, provider `apple`. |

**Open (flag, never guess):** none.

## 3. Do not touch
What deletion removes or keeps (Legal; the handler's data steps after the proof stay as they are); password accounts'
existing flows (same fields, same messages); the CSP header (spec A8: no change); refresh-token and JWT issuance; the
genre work except AC2; the Discover/genre UI; nginx; `main` directly; `chore/extraction`, commit `c2508a9`; CD stays
disabled; dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off.

## 4. Constraints (restated)
No new npm or NuGet packages (flag, don't add; Identity, JWT handling and Redis are already in). EF Core only (no
migration expected: F1; if one turns out necessary, STOP that phase). RTK Query for all data; no `useEffect` for data
fetching (approved: DOM listeners; the GSI button render). TypeScript strict, no `any`. C#: explicit types, no `var` for
non-obvious types; MediatR + FluentValidation, no logic in endpoints, a validator on every endpoint. Every endpoint
`.RequireAuthorization("<Policy>")`: all new ones `ListenerAndAbove` (no new anonymous endpoint). Ownership: every new
action works on the **current user only** (no id in the route or body that could name another user); the email-link
token is bound to the user id (another signed-in user → 404). **Never log PII**: user id and request id only; never an
email, ID token, nonce, link token or Google `sub`. No secrets in source (the link key comes from configuration or
Vault). Serilog structured logs only; no `console.log`. Tests ship with every change; build and test after each phase.

## 5. Do not build blind
Spec §7: Legal's deletion scope, recovery for people who can't sign in, a sign-in-methods management UI beyond
`account/me` and the Account page, two-factor, Apple re-sign-in.

---

## P1. Google and Apple sign-in hardening (AS1, PD112, AC3)
1. `OAuthUserInfo` gains `EmailVerified`, `IssuedAt`, `Nonce`; `ValidateAndExtract` reads `email_verified` (bool or the
   string "true"), `iat`, `nonce`.
2. Sign-in and sign-up refuse a token without `email_verified: true` (422, the generic sign-in message).
3. PD112/AC3: sign-in looks up `FindByLoginAsync(provider, sub)` first, then the verified email (adding the login);
   sign-up adds the login. New `IIdentityService` methods as needed (e.g. `FindUserIdByLoginAsync`, `AddLoginAsync`,
   `GetLoginProvidersAsync`).
4. Tests: unit (claim parsing, string/bool `email_verified`); integration: unverified refused for sign-in and sign-up;
   first Google sign-in of an existing email account links it; a second sign-in by `sub` works after the account's email
   changed (set the email directly in the test); a different `sub` for an already-linked account is refused; logs carry
   no email or `sub` (log capture).
**Help:** no Help change (sign-in looks the same). **Benchmark:** Google's ID-token guidance: trust `email` only when
`email_verified`, key accounts on `sub`.
**Commit:** `fix(auth): require verified provider emails and key Google sign-in on the account id`.

## P2. Proof services and account info (AS3, AS4, AS7, AS10, AC1)
1. `IReauthProofService` (Redis): `IssueNonceAsync(userId, action)` (32 random bytes, base64url, 5 min, single use),
   `ConsumeNonceAsync`; `IssueActionLinkAsync(userId, action)` (HMAC with `AccountActionLinkOptions`, 30 min, Redis
   single use), `ConsumeActionLinkAsync(userId, action, token)`; failure counter and lockout (AS10).
2. Google re-sign-in check (AS3): valid token, `email_verified`, email equals the account's, `nonce` consumed for this
   user and action, `iat` within 5 minutes; also the stored Google login's `sub` must match when one exists (PD112).
3. `GET /api/v1/account/me` → `{ email, hasPassword, signInMethods }` (`IIdentityService.HasPasswordAsync`,
   `GetLoginProvidersAsync`). `POST /api/v1/account/reauth/nonce { action }`, `POST /api/v1/account/action-links
   { action }` (202 always; the mail goes to the account's current address through the existing transactional mail
   path; 3 per user per hour).
4. Tests: unit (nonce and link lifecycle: expiry, reuse, wrong action, tamper, wrong user); integration (`account/me`
   for password, Google-only and both; nonce endpoint; action-link 202 and rate limit; lockout after 5 failures; AC1
   startup behaviour per environment).
**Help:** no Help change yet (P4 carries the surfaces). **Benchmark:** "sudo mode" re-authentication (GitHub, Google
accounts): a fresh proof, minutes old, scoped to one action.
**Commit:** `feat(account): re-sign-in nonces, action links and account info`.

## P3. The account actions (AS5, AS6, PD113)
1. `DeleteMyAccountRequest { password?, googleIdToken?, confirmationToken? }`: exactly one (validator); password
   accounts → `password` only; passwordless → one of the two proofs (action `delete-account`). The data steps after
   the proof are unchanged. Audit records the method (AS9).
2. `RequestChangeEmailRequest { currentPassword?, googleIdToken?, confirmationToken?, newEmail }`: same rule (action
   `change-email`); the new-address confirmation stays; after confirmation, the stored Google login keeps sign-in
   working (PD112).
3. `POST /api/v1/account/set-password { newPassword, googleIdToken? | confirmationToken? }` (passwordless only, action
   `set-password`, the house password policy; `AddPasswordAsync`).
4. Tests (integration): every case in spec §5.4's integration list, plus set-password (passwordless works with each
   proof; an account with a password gets 422; weak password 422; afterwards email+password sign-in works) and
   change email passwordless with each proof followed by a Google sign-in by `sub`.
**Help:** no Help change yet (P4). **Benchmark:** deletion confirmed by a fresh sign-in or an emailed link where there's
no password.
**Commit:** `feat(account): delete, change email and set a password without a current password`.

## P4. Account pages (AS8)
1. `/account` overview for every role (email, how you sign in, links: Change email, Change password or Set a password,
   Delete account), behind the existing account route guard. `LISTENER_ACCOUNT_PATH` → `/account` (closes N7); other
   roles' account links point there too (record which you changed).
2. Delete, change-email and set-password pages branch on `hasPassword` (spec §5.3): "Confirm with Google" (GSI via
   `loadGoogleIdentity()`, the nonce from `reauth/nonce`) and "Email me a link instead"; the `?confirm=` landing step;
   the generic failure message; rate-limited and locked-out states; the final destructive dialog stays on delete.
3. Tests: Vitest (branches, GSI mocked, link states, errors); Playwright (a seeded passwordless account deletes via the
   email link end to end; the Google path with GSI stubbed; set a password then sign in with it); axe on `/account` and
   the action pages; `pnpm test:csp` covers `/account`, `/account/delete`, `/account/change-email`,
   `/account/set-password` with GSI loaded.
**Help (definition of done):** `helpContent.ts` `account-delete`, `account-change-email`, `account-change-password`
(and "Set a password" for Google accounts) gain the passwordless steps; a new article `account-overview` for the Account
page; FAQ "I signed up with Google: how do I delete my account?"; manual the same sections; tours: the listener tour's
account step, if any, points at Account (record).
**Benchmark:** check two consumer account pages on the live sites (for example Bandcamp's and SoundCloud's settings) for
how they show email, sign-in methods and account actions; record what you find (Desktop didn't verify it).
**Commit:** `feat(account): an Account page and confirmation without a password`.

## P5. Admins can't clear a published track's genre (PD110, AC2)
1. `TrackGenreRules.EnsureAllowedAfterPublish`: AC2.
2. Tests (integration): admin clearing a published track's genre → 422; admin changing it to another family works and is
   audited; admin clearing the sub-genre works; creator rules unchanged.
**Help (definition of done):** `admin-genres`: "A published track always keeps a genre: you can change it, not remove
it."; manual `#admin-genres` the same; tours: none.
**Benchmark:** charts and filters stay complete (PD101).
**Commit:** `fix(catalog): a published track keeps a genre when an admin edits it`.

## P6. Records and close
- Decisions Log rows: PD103, PD110–PD114 (Phi, status page, 2026-12-07), AS1–AS10, AC1–AC3 (Desktop), plus Code
  decisions (D51-Cn). Mark PD111 recorded (no change).
- `backend.md` (auth: provider logins, re-sign-in, action links; config key `AccountActionLink__Key` named, never its
  value), `frontend.md` (Account page, GSI on account pages).
- Run report: phases, tests (counts), Help surfaces, security checks done, open items, local verify commands. Copy this
  prompt to `docs/claude/overnight-prompt-account-actions-2026-12-07.md`.
- Commit: `docs(claude): record the account decisions and the D51 run`.
- Final self-check (suites one after another): clean build, all green, format, `tsc -b`, lint 0 errors, entry chunk
  under budget, `test:csp` green, no drift into §3, **a grep of the diff for logged emails, tokens, nonces or `sub`**,
  Help updated in P4 and P5.
- `claude-shared\handoffs\code-report-account-actions-2026-12-07.md` (README row verbatim), refreshed handoff, `log.md`
  lines.

## P7. GitHub (PD114)
Only if every suite in P6's self-check is green and no phase hit a STOP: `git push -u origin feat/account-actions-2026-12-07`;
one PR (body: P1–P6, the security changes in one list, Help surfaces, PD/AS/AC rows, how to try the passwordless flows
locally, your session's attribution lines; no closing keywords); wait for the 7 required checks and record their
results. **Don't merge**, don't close, don't rerun anything beyond one flaky job. Leave the local branch in place. Record
the PR number and the checks in the code report and handoff, with "waiting for Phi's review".
