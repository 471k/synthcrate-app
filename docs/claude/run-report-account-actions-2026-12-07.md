# Run report: account actions without a password, provider sign-in hardening (D51, 2026-12-07)

Prompt: `docs/claude/overnight-prompt-account-actions-2026-12-07.md` (Desktop's D51, copied in this commit). Spec:
`claude-shared\handoffs\desktop-spec-passwordless-account-actions-2026-12-07.md`. Run by Claude Code, autonomously, on
2026-12-07 from 11:29 (Europe/Paris). Decisions: PD103, PD110, PD112, PD113 (Phi), AS1–AS10 (Desktop spec), AC1–AC3
(Desktop prompt). GitHub: PD114 (push and open one pull request, **no merge**; Phi reviews auth changes first).

This report is in the branch's records commit, so it is written before the pull request exists. The PR number and the
7 checks are in `claude-shared\handoffs\code-report-account-actions-2026-12-07.md`.

**No phase hit a STOP.** Every AS and AC decision is built and tested. Sixteen Code decisions (D51-C1 to D51-C16) are
recorded; **D51-C5 deviates from the spec for a narrow set of accounts and needs Phi's or Desktop's confirmation**
(§9). No migration, no new package, no CSP header change, no new anonymous endpoint.

## 0. Live state and baseline

Live state matched §0.1: `main` = `origin/main` = `9025a5c` ("Merge pull request #70 …"), a clean tree, open PRs #56
and #63 (Dependabot) only. Branch `feat/account-actions-2026-12-07` from `9025a5c`.

Baseline on `9025a5c`, suites one after another, green on the first run, equal to the prompt's numbers (no PD65 rerun):

| Suite | Measured |
|---|---|
| Build (Release) | 0 errors, 0 warnings |
| `dotnet format --verify-no-changes` | clean |
| Unit | 2119 passed |
| Integration (Docker) | 527 passed |
| `tsc -b` | clean |
| Lint | 0 errors, 7 warnings |
| Vitest | 1790 passed (166 files) |
| Playwright (light and dark, `PLAYWRIGHT_PORT=5098`) | 304 passed |
| `test:csp` | 14 passed |
| Entry chunk | 297.5 KB of 325 KB |

## 1. P1. Provider sign-in hardening (AS1, AC3). Commit `d75ffd6`

`fix(auth): require verified provider emails and key Google sign-in on the account id`

- `OAuthTokenValidator.ValidateAndExtract` now returns `OAuthUserInfo(Email, ProviderUserId, FirstName, EmailVerified,
  IssuedAt, Nonce)`. `email_verified` is read as a boolean or the string "true"; anything else is not verified.
- `OAuthLoginHandler`: the account is found by its stored provider login first, then by the verified email. Matched by
  email with no login for the provider: the login is stored. Matched by email with a **different** provider account
  already stored: refused, 422, "We couldn't sign you in with that account. Try again, or sign in another way."
  (D51-C1), and a warning with the user id only.
- `RegisterOAuthUserHandler`: refuses an unverified email; stores the login at creation; a provider account that
  already has an account is told to sign in instead (D51-C2).
- `IIdentityService`: `FindUserIdByLoginAsync`, `AddLoginAsync`, `GetLoginMatchAsync` (`ExternalLoginMatch`: none,
  same, different). Identity's user-logins table is in `InitialBaseline`: no migration (F1).

## 2. P2. Confirmations and account info (AS3, AS4, AS7, AS10, AC1). Commit `6c14285`

`feat(account): re-sign-in nonces, action links and account info`

| Endpoint | Policy | Limiter | Answers |
|---|---|---|---|
| `GET /api/v1/account/me` | `ListenerAndAbove` | — | `{ email, hasPassword, signInMethods }` (never `sub`) |
| `POST /api/v1/account/reauth/nonce` | `ListenerAndAbove` | `auth` | `{ nonce, expiresAt }` (5 minutes, one use, user and action bound) |
| `POST /api/v1/account/action-links` | `ListenerAndAbove` | `auth` | 202 always; mail with a 30-minute single-use link; 3 per user per hour, then 429 |

- `ReauthProofService` over `IReauthProofStore` (`RedisReauthProofStore`, keys under `account:reauth`): nonces,
  the link counter, the failure counter and the lockout (5 failures in 15 minutes → 15 minutes).
- `AccountActionLinkTokens`: HMAC-SHA256, own key, purpose-bound, user id and action inside, 30 minutes, the token id
  spent on first use.
- `AccountProofVerifier` (`IAccountProofVerifier`): the one place a confirmation is checked; one generic 422 for every
  failure; 404 for a genuine link presented by another user (not used up).
- `TooManyAttemptsException` → 429, code `TOO_MANY_ATTEMPTS`, `Retry-After` (`ExceptionMiddleware`).
- AC1: `AccountActionLinkRegistration.ResolveKey`; `.env.example`, `docker-compose.yml` and `start.sh` name
  `AccountActionLink__Key`. **`.env` was not edited.** Details: D51-C3.

## 3. P3. The three actions (AS2, AS5, AS6, AS9, PD113). Commit `5573f8a`

`feat(account): delete, change email and set a password without a current password`

- `DeleteMyAccountRequest(Password?, GoogleIdToken?, ConfirmationToken?)`,
  `RequestChangeEmailRequest(CurrentPassword?, NewEmail, GoogleIdToken?, ConfirmationToken?)`,
  `SetPasswordRequest(NewPassword, GoogleIdToken?, ConfirmationToken?)`: exactly one confirmation (validators).
- A password account: its password, as before, same messages. A Google or link token for it: 422 "Enter your password
  to confirm."
- An account without a password: `VerifyPasswordlessAsync` with the action. The delete handler's data steps after the
  confirmation are untouched.
- `POST /api/v1/account/set-password` (`ListenerAndAbove`, `auth` limiter, 204). Password policy first, then the
  confirmation (D51-C10).
- Audit: `account.deleted`, `account.email_change_requested`, `account.password_set` with `{ "method": … }` only.

## 4. P4. Account pages (AS8). Commit `b60a381`

`feat(account): an Account page and confirmation without a password`

- `/account` (`AccountPage`), every role, behind the existing guard: email, "How you sign in", and the actions.
  `LISTENER_ACCOUNT_PATH` → `/account` (closes N7).
- **Account links changed:** `UserMenu` (every signed-in layout: creator, label manager, admin, listener) gains
  "Account" as its first item; `ClientLayout`'s Account section gains "Overview"; the public header's listener item
  now opens `/account`. The three direct links (Change password, Change email, Delete account) stay (D51-C12).
- `/account/delete`, `/account/change-email` and the new `/account/set-password` branch on `hasPassword`:
  `PasswordlessProofStep` ("Confirm with Google" with a nonce from `reauth/nonce`, "Email me a link instead"), the
  `?confirm=` landing step, the generic failure message, the rate-limited and locked-out states. Delete keeps the
  final dialog. `/account/change-password` points an account without a password to Set a password.
- `GoogleSignInButton` takes an optional `nonce` (`initialize({ nonce })`); sign-in and sign-up pass none.
- Found and fixed: after a deletion the guard sent the person to the sign-in page (D51-C14).
- **Tours:** the listener tour has no account step; no tour changed.

### Benchmark (two consumer account pages, checked 2026-12-07)

The settings pages themselves are behind sign-in, so this is what the two help centres say; it is thinner than a look
at the live pages would be.

| Site | Email | Sign-in methods | Account actions |
|---|---|---|---|
| Bandcamp (help centre, read in full) | Settings > Account: "update the email address used for login" | Username or email with a password only; no Google or Apple sign-in mentioned | Settings > Fan > Termination: "Click here to permanently delete your Fan account."; password through "forgot password". The pages don't say what confirmation deletion asks |
| SoundCloud (help centre refused automated reading, 403: search-result excerpts only) | In account settings | Google, Apple and Facebook can be connected; help articles cover connecting and managing social logins and switching from a social login to email sign-in | Settings > Account > "Delete account", with a checkbox ("Yes, I want to delete my account and all my tracks, comments and stats") and "Delete my account"; the person must be signed in |

What it means for SynthCrate: one Account page with the email, the sign-in methods and the actions is the common
shape, and it is now built. **Gap, flagged:** SoundCloud lets people connect and disconnect sign-in methods;
SynthCrate shows them read-only (managing them is out of scope, prompt §5). SoundCloud's deletion appears to ask for
no fresh proof beyond the session; SynthCrate asks for one (PD103), which is the stricter and safer choice.

## 5. P5. PD110 (AC2). Commit `f37f560`

`fix(catalog): a published track keeps a genre when an admin edits it`

`TrackGenreRules.EnsureAllowedAfterPublish`: an admin's write that sets `genreId` to null on a published track that
has a genre is 422 "A published track keeps a genre: choose another one." Removing the sub-genre stays allowed. A
published track that never had a genre can still be edited without one (D51-C11). Nothing changes, and the audit row
is not written, when the write is refused.

## 6. Tests

Final self-check on the branch, suites one after another (§11 has the commands):

| Suite | Baseline | Final | Result |
|---|---|---|---|
| Build (Release) | 0 warnings | 0 errors, 0 warnings | green |
| `dotnet format --verify-no-changes` | clean | clean | green |
| Unit | 2119 | 2351 | green |
| Integration | 527 | 629 | green |
| `tsc -b` | clean | clean | green |
| Lint | 0 errors, 7 warnings | 0 errors, 7 warnings | green |
| Vitest | 1790 | 1857 (170 files) | green |
| Playwright (light and dark) | 304 | 318 | green |
| `test:csp` | 14 | 15 | green |
| Entry chunk | 297.5 KB | 298.7 KB of 325 KB | under budget |

Each earlier commit was also built and tested alone in a throwaway worktree: `d75ffd6` 2141 unit / 539 integration,
`6c14285` 2283 / 576, all green (P1 to P3 were developed together and split into per-phase commits: see §9, "How
the commits were made").

What the new tests cover, rule by rule:

| Rule | Tests |
|---|---|
| AS1 `email_verified` | `OAuthTokenValidatorTests` (true, "true", false, missing, for Google and Apple), `OAuthLoginCommandTests`, `RegisterOAuthUserCommandTests`, `OAuthSignInHardeningTests` |
| AC3 sign-in by `sub`, linking, a different `sub` refused | `OAuthLoginCommandTests`, `OAuthSignInHardeningTests`, `AccountActionEndpointTests` (change email, then Google sign-in still works) |
| AS3 nonce: 5 minutes, one use, user and action bound; `iat` | `ReauthProofServiceTests`, `RedisReauthProofStoreTests` (real Redis), `AccountProofVerifierTests`, `AccountProofEndpointTests` |
| AS4 link: signed, 30 minutes, one use, action bound, another user 404, tampered | `AccountActionLinkTokensTests`, `AccountProofEndpointTests`, `AccountActionEndpointTests` |
| AS5, AS6, PD113 each action with each confirmation, every refusal, password accounts unchanged, validators | `DeleteMyAccountHandlerTests`, `RequestChangeEmailHandlerTests`, `SetPasswordHandlerTests`, `AccountActionEndpointTests` |
| AS7 `account/me` never returns `sub` | `AccountActionCommandsTests`, `AccountProofEndpointTests` |
| AS9 audit method only; no PII in logs (request log included) | `AccountActionEndpointTests` with `LogCapture` |
| AS10 lockout and the link limit, 429 with `Retry-After` | `ReauthProofServiceTests`, `ExceptionMiddlewareTests`, `AccountActionEndpointTests` |
| AC1 the key | `AccountActionLinkRegistrationTests` |
| AC2 | `TrackGenreRulesTests`, `GenreEndpointTests` |
| AS8 pages | Vitest: `AccountPage`, `DeleteAccountPage`, `SetPasswordPage`, `RequestChangeEmailPage`, `ChangePasswordPage`, `accountProof`, `GoogleSignInButton` (nonce), menus, router, Help. Playwright: `account-actions.spec.ts` (7 tests × 2 themes). `test:csp`: the four pages with Google loaded |

Playwright is mock-based (D51-C15): the "seeded passwordless account" is a stand-in API that keeps the single-use and
per-action rules, and the emailed link is read from its outbox. The real mail-to-endpoint path is in the integration
tests. Ownership: every new action works on the caller only; `AccountActionEndpointTests` proves another signed-in
user presenting someone's link gets 404.

## 7. Help surfaces

| Surface | Change |
|---|---|
| `helpContent.ts` `account-overview` | New: the Account page |
| `account-change-password` | Retitled "Change your password, or set one"; the Set a password steps |
| `account-change-email`, `account-delete` | The steps without a password: Confirm with Google, or the emailed link (30 minutes, once) |
| FAQ | "I signed up with Google: how do I delete my account?"; "I signed up with Google or Apple: can I add a password?" |
| `admin-genres` (P5) | "A published track always keeps a genre: you can change it, not remove it." |
| `public/user-manual/index.html` | The same sections: `#account-overview` (new, with its menu entry), `#account-change-password`, `#account-change-email`, `#account-delete`, `#admin-genres` |
| Tours | None changed (the listener tour has no account step) |

The old tip "Signed in with Google or Apple only? You need a password to confirm; contact support instead." is gone.

## 8. Security checks done

- **The diff was searched for logged emails, tokens, nonces and `sub`:** the seven log calls the branch adds carry the
  user id, the action, the method, the provider name or an exception type, and nothing else. The frontend adds no
  `console` call and writes neither token to storage.
- Log capture in the integration tests (handler logs and the request log) asserts the same for each action.
- Every new endpoint is `ListenerAndAbove` with a validator; no new anonymous endpoint; no id in a route or body.
- One generic message for every failed confirmation and every refused provider sign-in.
- The link key comes from configuration; no key, token or secret is in source, tests, fixtures or docs. gitleaks
  (pre-commit hook) passed on every commit.
- No drift into §3: the delete handler's data steps, password accounts' fields and messages, the CSP header, token
  issuance, nginx, the genre work other than AC2 and the dormant modules are untouched.

## 9. Open items for Phi and Desktop

1. **D51-C5 (deviation, please confirm).** An account with no password and **no stored provider login** (created
   before D51 and not signed in since) can't change its email with the emailed link; it is told to confirm with Google
   or set a password first. Reason: such an account is matched by email only, so after the change it could not sign in
   at all. Confirming with Google stores the login and then works. Every such account also gets its login stored the
   next time it signs in, so the set shrinks to nothing on its own.
2. **Google confirmation after an email change.** The re-sign-in proof requires the token's email to equal the
   account's (AS3, as specified). Once a Google account has changed its SynthCrate email, its Google email no longer
   matches: sign-in still works (by `sub`, PD112), the emailed link still works, but "Confirm with Google" is refused
   with the generic message. Accepting the stored `sub` in place of the email would fix it; that is a change to AS3,
   so it is left for a decision.
3. **No notice email after "Set a password"** (or after a refused confirmation). Common practice is to tell the
   account's address that a password was added. Not in the spec; not built.
4. **An invalid ID token at sign-in or sign-up still surfaces as 500** (as before D51: the validator's exception isn't
   mapped). The confirmation path maps it to the generic 422. Worth mapping to 422 at sign-in too.
5. **`signInMethods` is empty for a Google account created before D51 until its next Google sign-in.** The Account
   page then says "Google or Apple, the one you signed up with", and Google is still offered as a confirmation.
6. **The `?confirm=` token is in the page address,** so it appears in the web server's access log for the SPA route
   (as specified; single use, bound to the user, 30 minutes, and useless without that user's session). The page takes
   it out of the address once used or refused; `Referrer-Policy: strict-origin-when-cross-origin` keeps it out of
   referrers.
7. **`POST /api/v1/auth/change-email` has no `auth` rate limiter** (unchanged, as the spec leaves it); the lockout
   covers the passwordless confirmations.
8. **The sign-in and sign-up pages show "Sign-in failed. Please try again." for every refused provider sign-in**
   (existing `OAuthButtons` behaviour: it only prints an `Error`'s message, and RTK Query's error isn't one), so the
   server's sentences, D51-C1's and D51-C2's included, aren't shown as written.
9. **Benchmark gap:** no page to connect or disconnect a sign-in method (out of scope, prompt §5).
10. `LoginPage.test.tsx` mocks a wrong password as 401; the API answers 422. Harmless, but a 401 there would also trip
    the session-expired handling. Left as it is (sign-in is out of scope).
11. **A password account's confirmation has no per-account lockout** (as before D51): a wrong password on delete is
    limited by the `auth` rate limiter only, and on change email by nothing (item 7). The new lockout (AS10) covers
    accounts without a password, as specified. Worth extending to the password check.

### How the commits were made

P1 to P3 were written and tested as one change, then split into the three commits by staging per-phase versions of
the shared files. Each of the first two was then built and tested on its own in a worktree (numbers in §6); the third
is the tree the P3 suites ran on.

## 10. Known gaps

- No browser test runs against the real API (the Playwright suite is mock-based by design).
- Apple re-sign-in as a confirmation is not built (prompt §5); Apple-only accounts use the emailed link.
- Recovery for someone who can sign in neither with Google nor by email is not built (prompt §5): Help sends them to
  support.
- Two-factor authentication: not built (prompt §5).

## 11. Verify locally

```bash
dotnet build SynthCrate.slnx -c Release
dotnet format SynthCrate.slnx --verify-no-changes
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # Docker running
cd frontend
node node_modules/typescript/bin/tsc -b
node node_modules/eslint/bin/eslint.js .
node node_modules/vitest/vitest.mjs run
node node_modules/vite/bin/vite.js build && node scripts/check-bundle-size.mjs
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test      # both themes
node node_modules/@playwright/test/cli.js test --config playwright.csp.config.ts   # Docker running
```

To try the flows without a password locally: start the stack (`.claude/skills/run-synthcrate-app/start.sh`; with no
`ACCOUNT_ACTION_LINK_KEY` in the local `.env`, a throwaway key is made and a warning logged), sign up with Google as a
listener, then open **Account** from the account menu. "Delete account", "Change email" and "Set a password" each
offer "Confirm with Google" and "Email me a link instead". The link is mailed through Resend to the account's address
(the local `.env` needs `RESEND_API_KEY`; there is no local mail catcher) and works once, for 30 minutes. The Google
button needs `VITE_GOOGLE_CLIENT_ID` and `Google__ClientId` to be a real client id whose allowed origins include the
local address. Neither was tried by hand in this run: the flows are covered by the tests in §6.
