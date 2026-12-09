# Run report: account hardening follow-ups (D53 Part A, 2026-12-09)

Prompt: `docs/claude/overnight-prompt-remaining-audit-work-2026-12-09.md` (Desktop's D53, copied in this commit), Part A.
Source of the five items: `claude-shared\handoffs\code-instructions-desktop-2026-12-07d.md` §3. Run by Claude Code,
autonomously, on 2026-12-09 from 13:30 (Europe/Paris). Decisions: PD119 (Phi), DH1–DH5 (Desktop spec), D53-C1 to
D53-C6 (Code). GitHub: PD119 (one PR, merge commit on the 7 required checks, only if every local suite is green and
no STOP hit the part).

This report is in the branch's records commit, so it is written before the pull request exists. The PR number, the
checks and the merge commit are in `claude-shared\handoffs\code-instructions-desktop-2026-12-09.md`.

**No STOP.** All five items are built as written. No migration, no new package, no CSP change, no new anonymous
endpoint.

## 0. Live state and baseline

Live state matched §0.1: `main` = `origin/main` = `ce793a8` ("Merge pull request #71 …"), a clean tree, open PRs #56
and #63 (Dependabot) only, 0 open code-scanning alerts. Branch `fix/account-hardening-2026-12-09` from `ce793a8`.

Baseline on `ce793a8`, suites one after another, green on the first run, equal to the prompt's numbers (no PD65 rerun):

| Suite | Measured |
|---|---|
| Build (Release) | 0 errors |
| `dotnet format --verify-no-changes` | clean |
| Unit | 2361 passed |
| Integration (Docker) | 632 passed |
| `tsc -b` | clean |
| Lint | 0 errors, 7 warnings |
| Vitest | 1857 passed (170 files) |
| Playwright (light and dark, `PLAYWRIGHT_PORT=5098`) | 318 passed |
| `test:csp` | 15 passed |
| Entry chunk | 298.7 KB of 325 KB |

## 1. What was built

| # | Change | Commit |
|---|---|---|
| A2 | `OAuthLoginHandler.ValidateAsync` wraps the provider's validator; its `InvalidOperationException` (bad signature, audience, issuer, lifetime, malformed, missing claims) becomes the generic 422 at sign-in and at sign-up. A JWKS fetch failure (Google or Apple unreachable) still answers 500: that one is the server's problem | `2291b66` |
| A1 | `SetPasswordHandler` sends `IEmailRenderer.RenderPasswordAddedNotice()` to the account's address after `AddPasswordAsync` succeeds (D53-C4 has the text). A send failure is caught, logged with the user id, and the password stays | `a7011b2` |
| A4 | `IAccountProofVerifier.ConfirmWithPasswordAsync` (D53-C1): lockout check, the handler's own password check, then count or clear, on the same Redis counters as AS10. Delete account (password path), change email (password path) and change password use it; each keeps its sentence. New `IIdentityService.CheckPasswordAsync`. `POST /auth/change-email` gets `.RequireRateLimiting("auth")`. The change password and change email pages show a 429's sentence (D53-C3) | `47cffd0` |
| A3, A5 | `oauthErrorMessage` (shared util): a 422 shows the server's `message`; network errors, 5xx and other statuses show "Sign-in failed. Please try again."; a plain `Error` (the Apple popup) keeps its message. `OAuthButtons` uses it for Google and Apple. `LoginPage.test.tsx` mocks a wrong password as 422 | `caf411d` |
| Help | See §3 | `99a1a38` |

Deviations from the prompt's file list (not from its rules): no sign-up page uses `OAuthButtons` (D53-C2), so A3 lives
in the shared component.

### Benchmark (checked 2026-12-09)

- **Notice after a security change.** Google's "Respond to security alerts" help page: Google sends a security alert
  when an important action happens on the account, so the owner can react if it wasn't them
  (support.google.com/accounts/answer/2590353). A search for Spotify's own help page on password-change emails found
  only community threads, in which Spotify staff treat the "password changed" mails as normal and tell members to
  secure the account if they didn't make the change; no official article was found. Conclusion: a notice to the
  account's address, with no action link in it, matches what large consumer services do.
- **Lockout on repeated failures.** OWASP's Web Security Testing Guide, "Testing for Weak Lock Out Mechanism", treats a
  lockout as the defence against guessing a password and asks that its unlock can't be abused; the Authentication
  Cheat Sheet asks for re-authentication on sensitive actions. 5 failures in 15 minutes and a 15-minute lockout are
  within the thresholds such guidance cites (3 to 10). The same guidance notes that lockouts can be used to annoy an
  account's owner; here only the three account actions lock, sign-in does not, which limits that.

## 2. Tests

| Item | Tests |
|---|---|
| A1 | Unit `SetPasswordHandlerTests`: the notice goes once to the account's address after the password is added; a failed send keeps the password and throws nothing; no notice when the password wasn't set. Integration `AccountHardeningEndpointTests`: one mail to the account's address with the subject, the two sentences, no password, no token, no nonce, no `href`, no `confirm=`; a refused Set a password sends nothing |
| A2 | Unit `OAuthLoginCommandTests`, `RegisterOAuthUserCommandTests` (Google and Apple: 422 with the generic message; no account looked up or created). Integration: a malformed token at `/oauth/login` and `/oauth/register`, both providers, answers 422 with the generic message |
| A4 | Unit `AccountProofVerifierTests` (a right password logs nothing; a wrong one is 422 with the action's sentence and logs the user id only; five lock out and the sixth isn't even checked; password and passwordless failures share the count; a right one clears it), `ChangePasswordHandlerTests`, `DeleteMyAccountHandlerTests`, `RequestChangeEmailHandlerTests` (wrong password through the lockout, 429 changes nothing). Integration: five wrong passwords on each of the three actions lock all three with 429 `TOO_MANY_ATTEMPTS` and `Retry-After` 840–900 s even for the right password, sign-in still works, another account is unaffected; failures on different actions count together; four wrong then a right one goes through and the count restarts; wrong sign-ins don't count; change-email carries the `auth` limiter; no log line holds the email, the passwords or the token. Vitest: the change password and change email pages show the lockout sentence |
| A3, A5 | Vitest `oauthErrorMessage.test.ts` (422 with and without a message, 500, 503, 429, fetch error, Error, other); `LoginPage.test.tsx` (a 422 refusal shows the server's sentence; 500 and a network error keep the fixed one; the three wrong-password tests use 422) |
| Renamed | `AnAccountWithAPassword_IsNeverLockedOutByThis_ItsPasswordCheckIsUnchanged` became `…_ThatSendsGoogleProofs_IsNotLockedOut_ItConfirmsWithItsPassword` (still true: a missing password is "Enter your password to confirm." and counts nothing) |

Suite on the branch: see §5.

## 3. Help surfaces

- `helpContent.ts`: `account-change-password` tip and `faq-google-set-password` end with "We'll email you to say a
  password was added."; `account-overview` gains the lockout tip and three keywords ("too many attempts", "locked",
  "locked out"); new FAQ `faq-too-many-attempts` ("It says "Too many attempts". What do I do?" → "Wait 15 minutes, then
  try again. …").
- `frontend/public/user-manual/index.html`: the same notice sentence in `#account-change-password`, the lockout tip in
  `#account-overview` (the manual has no FAQ section).
- Tours: none (no tour has an account step). `helpContent.test.ts` checks both texts in the app and the manual.

## 4. Security checks

- Logs: the new log lines carry the user id only (`ConfirmWithPasswordAsync` refusal, notice send failure); the
  integration log test looks for the email, three passwords and a token in every captured line, request log included.
- CodeQL names: no value whose name contains "password" or "email" reaches a log call in new code (D53-C5).
- The notice holds no link, token or password (integration test).
- No new endpoint; `change-email` gained a rate limiter.

## 5. Suite on the branch

One after another, `PLAYWRIGHT_PORT=5098`. Build, format and tsc clean.

| Suite | Before | After |
|---|---|---|
| Unit | 2361 | 2376 (+15) |
| Integration | 632 | 644 (+12) |
| Vitest | 1857 | 1871 (+14, 171 files) |
| Playwright | 318 | 318 (first run 317 + 1 timeout, see below; PD65 full rerun 318) |
| `test:csp` | 15 | 15 |
| Lint | 0 / 7 | 0 / 7 |
| Entry chunk | 298.7 KB | 299.0 KB of 325 KB |

PD65: the first full Playwright run had one red test, `e2e/account-actions.spec.ts:300` in `chromium-dark` (test
timeout of 30 s while waiting for "Confirm with Google"). Alone it passed 3 of 3 at 22.7 to 24.5 s, close to its 30 s
budget, the pattern recorded for `accessibility.spec.ts:232`; the one full rerun passed 318 of 318. Recorded as a
timing flake, not a regression (it loops over three pages at two widths with axe on each).

## 6. Open items

- Questions for Phi: none from this part.
- Not built (outside §3 of 07d): a page to connect or disconnect a sign-in method.

## 7. Known gaps

- The notice's "contact us" points to Help → Contact support in words, not as a link.
- Change email checks a right password twice (D53-C1).
- The passwordless flows and the new notice were not tried by hand (no local mail catcher; tests cover them).

## 8. Verify locally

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
