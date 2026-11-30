# Overnight master prompt: GitHub follow-through of Phi's 09:55 decisions (D11, 2026-11-30)

**Requester:** Phi · **Origin:** decision form sheet `2026-11-30c`, submitted 2026-11-30 09:55, all six answered as
recommended (`claude-shared\handoffs\desktop-decisions-2026-11-30.md`, PD12–PD17). · **Mode:** fully autonomous, no
user present. Never stop to ask. A STOP skips that phase and anything that depends on it; record why and continue.
**Assumed (decided, don't reopen):** global catalog + ownership guards (2026-11-24); non-tenant `DeletedAt` filter
(2026-11-27).

**GitHub actions this run is authorised to take (Phi's go-ahead, PD12–PD17), and no others:**
- push the branches named below and open one PR for each;
- merge, on green required checks, exactly: the flaky-test PR, the WCAG PR, the msw 3 PR, Dependabot #20, the
  Stripe-ignore PR, the closing docs PR, and any open Dependabot PR that bumps MySqlConnector to 3.0.x (PD15);
- close Dependabot #22 with one comment;
- comment `@dependabot rebase` once on #20 if it doesn't rebase by itself;
- delete the remote branches `release/2026-11-30` and `docs/apply-decisions-followup-2026-11-30`.
Nothing else: don't touch #5 by hand, #12, #13; no other branch deleted; no force-push; no direct push to `main`.

**GitHub rules (README rule 10):** `main` takes changes only through a PR with its required checks (no approval).
**Never write "close", "closes", "fix", "fixes", "resolve" or "resolves" followed by `#<number>` in any commit
message or PR body**: GitHub acts on them at merge. Refer to PRs as "PR 20" in text.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git rev-parse --short main; git rev-parse --short origin/main          # fa8db76, fa8db76
git rev-parse --short fix/wcag-label-in-name-2026-11-29                  # 0612ef9
git rev-parse --short chore/msw-3-2026-11-29                             # 8f170d8
git merge-base --is-ancestor a696816 main; echo $?                       # 0 (both branches' base is in main)
gh pr list --state open --json number,title                              # #5 #12 #13 #20 #22 (a new MySqlConnector 3.x PR is fine)
gh auth status
git status --short                                                       # empty
```
**Local cleanup first:** if `.git/objects/maintenance.lock` exists, is 0 bytes, and no `git` process is running,
delete it (Desktop's `git fetch` left it at 09:45; logged in `claude-shared\log.md`). Record it.

### 0.2 Run report
`docs/claude/run-report-github-followthrough-2026-11-30.md`: checklist P1–P7 + Close; every PR number, URL, check
result and merge SHA; PR states before and after.

### 0.3 One rule for every merge in this run
`gh pr checks <n> --watch` (time box 30 minutes per PR); merge only if every required check passed:
`gh pr merge <n> --merge` (merge commit; never squash or rebase, never `--admin`, never `--delete-branch`). If the PR
is behind `main` and GitHub requires it up to date, `gh pr update-branch <n>` and wait again. Red or timed out: don't
merge, record, STOP the phases that depend on it. After each merge: `git checkout main && git pull --ff-only`.

---

## 1. Decisions
| ID | Decision (Phi, form 2026-11-30 09:55) | Phase |
|---|---|---|
| PD12 | Open PRs for the WCAG and msw 3 branches; merge each on green, WCAG first | P2, P3 |
| PD13 | Merge Dependabot #20 after the WCAG PR, on green | P4 |
| PD14 | Close #22; ignore Stripe.net majors until monetization starts | P5 |
| PD15 | Standing pre-approval: a Dependabot MySqlConnector 3.0.x PR merges on green | P6 and future runs |
| PD16 | Fix the flaky PlayIdentity test now | P1 |
| PD17 | Delete `release/2026-11-30` and `docs/apply-decisions-followup-2026-11-30` | P7 |
Record PD12–PD17 as Decisions Log rows in the Close PR, "Phi (decision form, 2026-11-30 09:55)".

## 2. Do not touch
| What | Why |
|---|---|
| `main` directly, force-push, `--no-verify`, `--admin` | Branch protection; README rule 10. |
| #12, #13 (EF Core 10) | Held by PD7. |
| #5 by hand | Dependabot closes it once `main` has msw 3 (P3). If it's still open an hour after P3, record it; don't close it. |
| `chore/extraction`, `c2508a9` | Public repo. Never push or reference them. |
| CD, deploys; dormant modules (Billing code stays as is; only the ignore rule changes) | Disabled / dormant by decision. |
| `.env`, Vault, secrets | Never read or print values. |

## 3. Constraints (restated)
No new packages beyond the Dependabot PRs approved above. RTK Query, no `useEffect` for data fetching; TypeScript
strict, no `any`; explicit C# types; MediatR + FluentValidation with a validator per endpoint; `.RequireAuthorization`
on every endpoint; `OwnershipGuard` + 404 tests: unchanged here, and a PR that breaks one isn't merged. Never log PII,
no IPs in clear, no secrets in source, Serilog only. Tests ship with every change.

---

## P1. Flaky test fix (PD16)
**Current** (`tests/SynthCrate.UnitTests/Plays/PlayTests.cs`, ~line 113):
```csharp
public void TheHash_NeverContainsTheAddress_AndDependsOnThePepper()
{
    string hash = PlayIdentity.IpPrefixHash(IPAddress.Parse("203.0.113.77"), Pepper);
    hash.Should().HaveLength(64).And.NotContain("203");
    PlayIdentity.IpPrefixHash(IPAddress.Parse("203.0.113.77"), RandomNumberGenerator.GetBytes(32)).Should().NotBe(hash);
}
```
**Wrong behaviour:** `"203"` is three hex digits, so a SHA-256 hex string contains it by chance (about 1.5% of
runs; it failed once on PR 23).
**Target:** assert what the test name means: the hash is a 64-character hex digest and doesn't contain the address.
Check `PlayIdentity.IpPrefixHash`'s hex casing, then e.g.
`hash.Should().MatchRegex("^[0-9a-f]{64}$").And.NotContain("203.0.113");` (adjust the character class to the real
casing). Keep the pepper assertion.
**Proof:** the new check can't match by chance (a hex digest never contains a dot). Run the test 30 times in a loop
(`for i in $(seq 30); do dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~TheHash_NeverContainsTheAddress" || break; done`)
with zero failures, and the full unit suite once.
Branch `fix/flaky-play-identity-test` from `main`; commit `test(plays): stop the address check matching hex digits by chance`; push the branch; PR titled the same; merge per 0.3.
**Help:** no Help change. **Benchmark:** none (test hygiene).

## P2. WCAG PR (PD12)
`git push origin fix/wcag-label-in-name-2026-11-29`; `gh pr create --base main --head fix/wcag-label-in-name-2026-11-29`
with a title from the branch's first commit and a body summarising `docs/claude/run-report-wcag-label-in-name-2026-11-29.md`
(no closing keywords). Merge per 0.3. The branch's Help result ("no Help change", with greps) is in its run report.
**Benchmark:** WCAG 2.1 SC 2.5.3.

## P3. msw 3 PR (PD12), after P2 is merged
Push `chore/msw-3-2026-11-29`, open the PR the same way (body from `run-report-msw3-migration-2026-11-29.md`).
Expect it to be behind `main` after P2; both branches change three shared test files (`UserMenu.test.tsx`,
`ConnectionRow.test.tsx`, `PublicCreatorPage.test.tsx`) on different lines. Try `gh pr update-branch`; if GitHub reports
a conflict, merge `origin/main` into the branch locally, resolve **only** if every conflict is in those three test files
and keeps both sides' changes (WCAG's names, msw's `onUnhandledFrame`), run Vitest, push the branch (normal push, not
force). Any other conflict: STOP P3, report. Merge per 0.3. Then check #5 after an hour (§2).
**Help:** no Help change (test-only plus the focus fix already reported in its run report).

## P4. Dependabot #20 (PD13), after P2 is merged
Wait for Dependabot to rebase #20 onto `main` (up to 30 minutes); if it hasn't, comment `@dependabot rebase` once.
Merge per 0.3. Its e2e job runs axe-core 4.14, which is why it waits for P2. Red e2e: don't merge, record which rule
failed.
**Help:** no Help change.

## P5. Stripe.net (PD14)
1. Branch `chore/dependabot-ignore-stripe` from `main`. In `.github/dependabot.yml`, under the `nuget` entry's
   existing `ignore:` list, add:
   ```yaml
      - dependency-name: "Stripe.net"
        update-types: ["version-update:semver-major"]
   ```
   with the comment line `# Billing is dormant; upgrade Stripe.net with the monetization work (PD14, 2026-11-30).`
   Commit `chore(deps): ignore Stripe.net majors while Billing is dormant`; PR; merge per 0.3.
2. Then `gh pr close 22 --comment "Billing is dormant; Stripe.net majors are ignored until monetization work starts, when it will be upgraded and tested against Stripe test mode."`
**Help:** no Help change.

## P6. MySqlConnector 3.0 (PD15)
If an open Dependabot PR bumps MySqlConnector to 3.0.x: merge per 0.3 (after P1–P5 merges settle, so it runs
against the latest `main`). If none is open, record "none open; standing pre-approval recorded". Future runs may merge
such a PR on green without a new form.
**Help:** no Help change.

## P7. Delete the two leftover branches (PD17)
Re-check first: `git fetch origin` then `git merge-base --is-ancestor origin/release/2026-11-30 origin/main` and the
same for `origin/docs/apply-decisions-followup-2026-11-30` (both must be merged). Then
`git push origin --delete release/2026-11-30 docs/apply-decisions-followup-2026-11-30`. Not merged: STOP P7, report.
**Help:** no Help change.

---

## 4. Do not build blind
- Auto-deleting PR head branches after merge (a repository setting): not decided; list the head branches this run
  leaves on GitHub in the report so Phi can decide on the next form.
- PD4 private audio bucket and PD7 Microting: separate prompts later.

## 5. Close
1. Branch `docs/github-followthrough-2026-11-30` from the final `main`: Decisions Log rows PD12–PD17; this prompt copied
   to `docs/claude/overnight-prompt-github-followthrough-2026-11-30.md`; the run report. Commit
   `docs(decisions): record PD12-PD17 and the follow-through run report`; PR; merge per 0.3.
2. Self-check:
   - [ ] `main` == `origin/main`; full local checks green on it (build, unit, integration, `dotnet format`, `tsc -b`,
         lint, Vitest, `pnpm build`, Playwright both projects).
   - [ ] Merged or skipped with a reason: flaky-test PR, WCAG PR, msw PR, #20, Stripe-ignore PR, MySqlConnector 3.x PR if any, docs PR.
   - [ ] #22 closed with the comment; #12, #13 untouched; #5 state recorded.
   - [ ] The two leftover branches deleted; no other branch deleted.
   - [ ] No closing keyword with a `#` number in any commit or PR body from this run (`git log origin/main --since=... --format=%B | grep -iE "(close|fix|resolve)[sd]? #[0-9]+"` empty).
   - [ ] No secret anywhere; `c2508a9` not in `main`.
3. Write `claude-shared\handoffs\handoff-2026-11-30.md`'s new refresh block (or a new dated handoff if the date has
   changed): `main` head, open PRs and why, what's next (PD4, PD7). Append `claude-shared\log.md` lines (real time).
