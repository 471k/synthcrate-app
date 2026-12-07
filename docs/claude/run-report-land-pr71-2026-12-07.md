# Run report: land PR #71, account actions (D52, 2026-12-07)

Prompt: `docs/claude/overnight-prompt-land-pr71-2026-12-07.md` (Desktop's D52, copied in this commit). Run by Claude
Code, autonomously, on 2026-12-07 from 15:57 (Europe/Paris), on the existing branch
`feat/account-actions-2026-12-07` (PR #71, D51). Decisions: PD115 to PD118 (Phi, status page, 2026-12-07 15:54), AD1
(Desktop). D51's own report is `docs/claude/run-report-account-actions-2026-12-07.md`.

This report is in the branch's records commit, so it is written before the push. What happens on GitHub after it (the
7 checks on the new head, the alerts dismissed with their numbers, the merge commit, the post-merge runs) is in
`claude-shared\handoffs\code-report-land-pr71-2026-12-07.md`; §4 says what P3 does and what it found before the push.

**No phase hit a STOP.** One Code decision (D52-C1: no Help change). No migration, no package, no endpoint, no
contract and no frontend change.

## 0. Live state and baseline

Live state matched §0.1: clean tree, `main` = `origin/main` = `9025a5c`, the branch and its remote at `76bad85`, PR
#71 open and mergeable, open PRs #71, #56 and #63. `main` had not moved, so nothing was merged into the branch.

Baseline on `76bad85`, suites one after another, green on the first run, equal to D51's final run (no PD65 rerun):

| Suite | Measured |
|---|---|
| Build (Release, `--no-incremental`) | 0 errors, 0 warnings |
| `dotnet format --verify-no-changes` | clean |
| Unit | 2351 passed |
| Integration (Docker) | 629 passed |
| `tsc -b` | clean |
| Lint | 0 errors, 7 warnings |
| Vitest | 1857 passed |
| Playwright (light and dark, `PLAYWRIGHT_PORT=5098`) | 318 passed |
| `test:csp` | 15 passed |
| Entry chunk | 298.7 KB of 325 KB |

## 1. P1. "Confirm with Google" by the stored account id (PD117, AD1). Commit `3e357e0`

`fix(account): confirm with Google by the stored account id after an email change`

Before: `AccountProofVerifier.GoogleTokenHoldsAsync` compared the token's email with the account's before it looked at
the stored Google login. An account that had changed its SynthCrate email was refused, because Google goes on sending
the address the person has there.

Now, after the token validates and `EmailVerified` holds, `GetLoginMatchAsync` comes first:

| Stored Google login | The token's email | Result |
|---|---|---|
| The token's Google account (`Same`) | not compared | goes on to the `iat` window and the nonce |
| Another Google account (`Different`) | not compared | refused, even with the account's email |
| None yet (`None`) | must be the account's | goes on; the login is stored when the confirmation holds |

Unchanged: `email_verified` is required in every case; the token must be at most 5 minutes old; the nonce is used up
last; every refusal is the same 422 and counts toward the lockout; nothing but the user id, the action's name and the
method's name is logged. D51-C5, the emailed-link path, the lockout and password accounts' flows were not touched.

One file of production code changed (14 lines added, 4 removed, the doc comment included). No name in the change carries "Password" or
"Email" into a log call (prompt §4).

**Benchmark** (Google's "Verify the Google ID token on your server side", read 2026-12-07): "Only use Google ID token
sub field as identifier for the user as it is unique among all Google Accounts and never reused", and "don't use email
address as an identifier"; the samples add that the email "can be changed by the user". The page allows the email for
finding out whether a person already has an account, which is what the `None` case does. PD112 did this for sign-in;
P1 does it for the confirmation. No gap to flag.

## 2. Tests

Final self-check, suites one after another (§6 has the commands):

| Suite | Baseline | Final | Result |
|---|---|---|---|
| Build (Release, `--no-incremental`) | 0 warnings | 0 errors, 0 warnings | green |
| `dotnet format --verify-no-changes` | clean | clean | green |
| Unit | 2351 | 2361 | green |
| Integration | 629 | 632 | green |
| `tsc -b` | clean | clean | green |
| Lint | 0 errors, 7 warnings | 0 errors, 7 warnings | green |
| Vitest | 1857 | 1857 | green |
| Playwright (light and dark) | 318 | 318 | green |
| `test:csp` | 15 | 15 | green |
| Entry chunk | 298.7 KB | 298.7 KB of 325 KB | under budget |

What changed in the tests:

| Rule | Tests |
|---|---|
| The stored Google account holds with another email | Unit `TheStoredGoogleAccount_Holds_WhateverEmailItCarries` (and stores no second login); integration `AfterItsEmailChanged_AGoogleAccount_StillConfirmsWithTheSameGoogleAccount`, for each of the three actions, after a real email change (link, confirmation mail, new address) |
| Another Google account is refused, even with the account's email | Unit `AnotherGoogleAccountThanTheStoredOne_IsRefused_EvenWithTheSameEmail` (kept); integration: the same theory first presents another `sub` carrying the account's new address (422), and `other-google-account` in `EachWayAGoogleProofCanFail_…` (kept) |
| No stored login: the email must match, and the login is stored after | Unit `AnotherEmail_IsRefused_ForAnAccountWithNoStoredGoogleLogin`, `AnAccountWithNoStoredGoogleLogin_IsConfirmedByItsVerifiedEmail` (kept), `…_AndAnUnverifiedEmail_IsRefused_AndStoresNothing`; integration `AnAccountWithNoStoredGoogleLogin_NeedsTheEmailMatch_AndARefusalStoresNoLogin`, and D51's `…ChangesItsEmailWithGoogle_WhichStoresTheLogin_ButNotByLink` (kept) |
| Nonce, `iat`, `email_verified` behave as in D51, also for a stored account with another email | Unit theory `TheStoredGoogleAccount_WithAnotherEmail_StillNeedsEveryOtherCheck` (7 cases; the refusal uses nothing up), `…_HoldsOnce`; every D51 case kept |
| Lockout | D51's tests kept, unchanged |

Unit 2351 → 2361 (ten new cases). Integration 629 → 632 (four new cases; the `wrong-email` case became its own
test). The frontend suites are unchanged: no frontend file changed.

Four D51 tests used "a different email on the account's own Google account" as their example of a refusal. That is
no longer a refusal, so they now use another example and assert the same thing: the unit tests
`ARefusedToken_DoesNotUseUpItsNonce` and `ARefusal_LogsTheUserIdTheActionAndTheMethod_AndNothingElse` and the
integration log-capture test use an unverified email; the `wrong-email` case of `EachWayAGoogleProofCanFail_…` became
the test for an account with no stored login.

## 3. Help surfaces

**No Help change** (D52-C1). Sentences checked, in `helpContent.ts` and in the manual:

- `account-delete`: "Choose "Confirm with Google", or choose "Email me a link instead" and open the link we send to
  your address."
- `account-change-email`: the same sentence with "your current address"; "A Google account keeps signing in with the
  same Google account after the change."
- `account-change-password`: "choose "Confirm with Google" and continue with your Google account".
- FAQ: "confirm it's you with Google or with a link we email you" (both entries).
- The page: "Continue with the Google account you use for SynthCrate."

None says the Google account's email must match. Tours: none has an account step.

## 4. P3: what it does, and what was found before the push

P3 pushes the branch (fast-forward), waits for the 7 required checks and the CodeQL analysis on the new head, then
handles the alerts (PD115) and merges (PD118). Its results are in the code report.

The alert check: every **open** code-scanning alert on the PR's merge ref must be a log call in
`AccountProofVerifier.cs` or `OAuthLoginCommand.cs` whose arguments are a user id, an action name, a method name or a
provider name. Any other alert stops the run with nothing dismissed and nothing merged.

Before the push, on `76bad85`, the open alerts were the eight of D51:

| Alert | Rule | Where | Logged values |
|---|---|---|---|
| #1 | `cs/cleartext-storage-of-sensitive-information` | `AccountProofVerifier.cs:117` | action name, user id, method name |
| #2 | same | `AccountProofVerifier.cs:117` | same call |
| #3 | same | `AccountProofVerifier.cs:152` | provider name, user id |
| #4 | same | `AccountProofVerifier.cs:117` | same call as #1 |
| #5 | `cs/exposure-of-sensitive-information` | `AccountProofVerifier.cs:117` | same call as #1 |
| #6 | same | `OAuthLoginCommand.cs:57` | user id, provider name |
| #7 | same | `OAuthLoginCommand.cs:76` | provider name, user id |
| #8 | same | `AccountProofVerifier.cs:117` | same call as #1 |

P1 moves the two `AccountProofVerifier.cs` calls down (to lines 122 to 124 and 162); it adds no log call and changes
none.

## 5. Open items

Carried over from D51, not part of this prompt:

1. No notice email after "Set a password".
2. An invalid ID token at sign-in or sign-up still answers 500 (the confirmation path maps it to the generic 422).
3. The sign-in and sign-up pages show "Sign-in failed. Please try again." for every refused provider sign-in.
4. A password account's confirmation has no per-account lockout, and `POST /api/v1/auth/change-email` has no `auth`
   rate limiter.
5. `LoginPage.test.tsx` mocks a wrong password as 401; the API answers 422.
6. `AccountActionLink__Key` must be in production's secret store before this is deployed.
7. No page to connect or disconnect a sign-in method (out of scope).

New, from this run: none. D51's open item "Confirm with Google is refused after an email change" is closed by P1.

## 6. Verify locally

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

Only the PD117 rule:

```bash
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~AccountProofVerifierTests"
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~AccountActionEndpointTests"
```
