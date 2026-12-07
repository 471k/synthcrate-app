# Prompt: land PR #71, account actions (D52, 2026-12-07)

**Requester:** Phi · **Origin:** Phi's answers on the status page, 2026-12-07 15:54: PD115 (dismiss the 8 CodeQL
alerts as false positives), PD116 (keep D51-C5), PD117 (accept the stored Google account id in place of the email match
for "Confirm with Google"), PD118 (Code carries these out, then merges #71 on the 7 required checks). Context:
`claude-shared\handoffs\code-instructions-desktop-2026-12-07c.md` (D51) and Desktop's review in the decisions file
(no blocking issue in `AccountProofVerifier.cs`, `AccountActionLinks.cs`, `RedisReauthProofStore.cs`,
`OAuthLoginCommand.cs`). Facts read by Desktop from branch `feat/account-actions-2026-12-07` at `76bad85`, 2026-12-07
15:58. · **Mode:** fully autonomous, no user present. Never stop to ask. A STOP ends the run where it is: record why,
push nothing more, merge nothing.
**GitHub (PD118):** push new commits to the existing branch `feat/account-actions-2026-12-07` (PR #71), dismiss the
alerts per P3 (PD115), and merge #71 with a merge commit once the 7 required checks pass, **only if** every local suite
is green, no phase hit a STOP and P3's alert check holds. Never push to `main` directly, never force-push, never rewrite
the branch's history, never write a closing keyword followed by `#<number>`. Nothing else on GitHub (Dependabot #56/#63
untouched).

---

## 0. Before anything

### 0.1 Live-state check (STOP and report if it differs)
```bash
git status --short                                   # empty (the .git/stale-*-desktop-2026-12-07 files may exist: ignore)
git fetch --prune origin
git rev-parse --short main origin/main               # both 9025a5c
git rev-parse --short feat/account-actions-2026-12-07 origin/feat/account-actions-2026-12-07   # both 76bad85
gh pr view 71 --json state,mergeable,headRefOid --jq '.state + " " + .mergeable + " " + .headRefOid[0:7]'   # OPEN MERGEABLE 76bad85
gh pr list --state open                              # #71, #56, #63
```
If `main` moved, merge `origin/main` into the branch (a merge commit, no rebase), record it, and rerun everything in
0.3 on the result.

### 0.2 Git
`git checkout feat/account-actions-2026-12-07 && git pull --ff-only`.

### 0.3 Baseline
Full suite on `76bad85`, one after another: build, unit, integration (Docker), `dotnet format --verify-no-changes`,
`tsc -b`, lint, Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`), `pnpm test:csp`, the entry-chunk budget.
Expected (D51's final run): 2351 / 629 / 1857 / 318 / 15, lint 0 errors / 7 warnings, entry 298.7 KB of 325 KB. One
red test → PD65. Still red → STOP. Run report: `docs/claude/run-report-land-pr71-2026-12-07.md`.

## 1. Facts (from `76bad85`)

| # | Fact | Where |
|---|---|---|
| F1 | `AccountProofVerifier.GoogleTokenHoldsAsync`: validate → `EmailVerified` → **email equals the account's** → `GetLoginMatchAsync(userId, "google", sub)` (`Different` → refuse) → `iat` window → nonce consumed last → store the login when `None`. | `SynthCrate.Application/Account/AccountProofVerifier.cs:119-153` |
| F2 | The 8 alerts (Code's D51 table): #2, #4, #5, #8 and #1, #3 on `AccountProofVerifier.cs:117` and `:152`; #6, #7 on `OAuthLoginCommand.cs:57` and `:76`; all from log calls carrying a user id, an action name, a method name or a provider name. Line numbers will move with P1. | PR #71 description, "CodeQL" section |

## 2. Decisions
PD115–PD118 as above, and:

| ID | Decision |
|---|---|
| AD1 | **PD117's rule:** order in `GoogleTokenHoldsAsync`: validate → `EmailVerified` → `GetLoginMatchAsync` first. `Same` → skip the email comparison. `None` → the email must equal the account's (as today), and the login is stored on success. `Different` → refuse. Everything after (`iat` window, nonce consumed last, one generic failure, lockout counting) unchanged. |

## 3. Do not touch
Everything in D51's §3; the rest of AS3/AS4; D51-C5 (PD116 keeps it); the email-link path; the lockout; password
accounts' flows; `main` directly; `chore/extraction`, commit `c2508a9`; CD stays disabled; dormant modules stay off.

## 4. Constraints (restated)
No new packages. TypeScript strict, no `any`; explicit C# types; MediatR + FluentValidation; every endpoint keeps its
policy; ownership unchanged (current user only). Never log PII: user id and request id only; **don't name anything
that reaches a log call `…Password…` or `…Email…`** (the scanner reads names). No secrets in source. Serilog structured
logs only. Tests ship with the change; build and test after each phase.

---

## P1. "Confirm with Google" by the stored account id (PD117, AD1)
1. `AccountProofVerifier.GoogleTokenHoldsAsync` per AD1; update its doc comment.
2. Tests (unit and integration): an account with a stored Google login whose email changed confirms with a token for
   that `sub` and a different email (holds); a token for another `sub` is refused even with the account's email; an
   account with no stored login still needs the email match, and the login is stored after; the nonce, `iat`,
   `email_verified` and lockout cases still behave as in D51.
**Help (definition of done):** check `account-delete`, `account-change-email` and the Google FAQ for any sentence that
says the Google account's email must match; adjust it if so ("Confirm with the Google account you sign in with."), the
manual the same; otherwise state "No Help change" with the sentence checked. Tours: none.
**Benchmark:** Google's guidance keys accounts on `sub`, not on the email, which can change.
**Commit:** `fix(account): confirm with Google by the stored account id after an email change`.

## P2. Records
- Decisions Log rows: PD115–PD118 (Phi, status page, 2026-12-07 15:54), AD1 (Desktop, D52); mark D51-C5 "kept by Phi
  (PD116)" and AS3 "amended by PD117".
- Run report (P1, tests, Help, P3's alerts and checks, open items); copy this prompt to
  `docs/claude/overnight-prompt-land-pr71-2026-12-07.md`.
- Commit: `docs(claude): record PD115-PD118 and the D52 run`.
- Final self-check (suites one after another): clean build, all green, format, `tsc -b`, lint 0 errors, entry chunk
  under budget, `test:csp` green, a grep of the diff for logged emails, tokens, nonces or `sub`.

## P3. GitHub (PD118, PD115)
Only if P2's self-check is green and no phase hit a STOP:
1. `git push origin feat/account-actions-2026-12-07` (fast-forward only).
2. Wait for the 7 required checks and the CodeQL analysis on the new head. Red required check → one rerun of a flaky
   job at most; still red → STOP (leave #71 open).
3. List the **open** code-scanning alerts for the PR's head (`gh api` on the repo's code-scanning alerts, `ref` = the
   PR's merge ref). For each alert, check it is one of D51's name-based pattern: a log call in `AccountProofVerifier.cs`
   or `OAuthLoginCommand.cs` whose arguments are a user id, an action name, a method name or a provider name. **Any
   alert that is not → STOP, dismiss nothing, merge nothing**, and list it. Otherwise dismiss each with reason
   `false positive` and comment `False positive: logs a user id and fixed names (PD115).` Alerts already dismissed stay.
4. Confirm by API that no open alert remains on the PR. If the CodeQL results check still shows red after the
   dismissals, rerun only that check once; if it stays red while no open alert remains, record it and go on (it is not
   required).
5. `gh pr merge 71 --merge` (merge commit). After the merge: post-merge CI and CodeQL on `main` (full SHA for `gh run
   list --commit`); `git checkout main && git pull --ff-only`; `git branch -d feat/account-actions-2026-12-07`.
6. Records: `claude-shared\handoffs\code-report-land-pr71-2026-12-07.md` (README row verbatim; the PR, merge commit,
   checks, the alerts dismissed with numbers, the new baseline), refreshed handoff, `log.md` lines.
