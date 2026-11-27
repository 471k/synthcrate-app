# Overnight runbook: merge the extraction, clean up, run the risk-areas hardening (2026-11-27)

**Requester:** Phi · **Origin:** decisions form 2026-11-27 and the follow-up "include all of these in the instructions to let Claude Code do it" · **Mode:** fully autonomous, no user present. Take the most reasonable reading, log it, never stop to ask, except where a rule below says STOP.
**Where to start:** Claude Code in `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`, on `chore/extraction`, with Docker running and `gh` signed in. This file and the two prompts it calls are expected to be untracked or modified there (stage 1 commits them).

This runbook only sequences work. Each stage's own rules live in the document it names: **follow that document exactly; this file adds only the gates between stages.**

## Rules for the whole run

- **Log** every stage start, result and STOP reason in `C:/Users/User/Documents/Projects/SynthCrate/runbook-log-2026-11-27.md` (outside the repo on purpose, so the sub-prompts' `git add -A` checkpoints never commit it). Append one line per event: `YYYY-MM-DD HH:MM (Europe/Paris) | stage | result`.
- Use the task list: one task per stage, marked complete only when its gate passes.
- **STOP means:** write the reason and the exact command(s) Phi needs to run next into the log, and end the run. Do not skip ahead to a later stage, ever: each stage needs the one before it.
- Never force-push, never push to `main`, never delete a branch, never edit a test to make it pass, never print secrets. The only pushes allowed are the one in stage 2 and nothing else; `feat/` and `chore/pre-run-cleanup` stay local.
- **Pena e Artë is a separate project.** If your session loaded rules from `Pena_e_Artë_AIO_Studio\claude-shared` (folder ownership, `log.md`, POK ids, Desktop/Code handoffs) through the global `~/.claude/CLAUDE.md`, they do **not** govern this run. Never read, write, branch, push or log anywhere under that folder or the Pena e Artë repo, and do not append to any `log.md` or shared folder there. This repo's `CLAUDE.md` and the documents named here are the only rules. If those rules conflict with this runbook, this runbook wins; note the conflict once in the log and carry on.
- Constraints for any code you touch (restated): no new npm/NuGet packages without flagging them in the log; no `useEffect` for data fetching; TypeScript strict, no `any`; explicit C# types; MediatR + FluentValidation, no logic in endpoints; every endpoint `.RequireAuthorization()` with the right policy; ownership via `OwnershipGuard` (global catalog, no tenancy); never log PII; Serilog structured logs only; tests ship with every change.

## Stage 0: preflight

1. `git branch --show-current` must print `chore/extraction`; `git log --oneline -1` should show `686d527` or a later commit that is only docs. Otherwise STOP.
2. `docker info` works; `gh auth status` works; `dotnet --version`, `pnpm --version` work. If `gh` or Docker is missing, STOP (stages 2 and 3 need them).
3. Record in the log: HEAD, `git status --short`, and whether `gitleaks` and `dotnet-ef` are installed.

## Stage 1: commit the 2026-11-27 documents on `chore/extraction`

Stage exactly these files (and nothing else: no `git add -A`), then commit:

```bash
git add docs/claude/architecture.md docs/claude/database.md \
        docs/claude/backlog-impersonation-2026-11-27.md \
        docs/claude/overnight-prompt-pre-run-cleanup-2026-11-27.md \
        docs/claude/overnight-runbook-2026-11-27.md
git commit -m "docs: record 2026-11-27 decisions, impersonation backlog spec, pre-run cleanup prompt and runbook"
git status --short
```
If `git status --short` still lists other files, list them in the log and leave them untouched; if `git diff --cached` showed any file outside `docs/claude/`, STOP.

## Stage 2: review by gates, then squash-merge `chore/extraction` into `main`

Phi chose a squash merge and keeping the branch (decisions form, 2026-11-27). The branch is 1,308 files, so it is reviewed by gates, not line by line. **Run every gate; the merge happens only if all pass.**

1. **Build and tests on the branch tip.** `dotnet build SynthCrate.slnx -c Release`; `dotnet test tests/SynthCrate.UnitTests -c Release --no-build`; `dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build`; `cd frontend && pnpm install --frozen-lockfile && pnpm exec tsc -b && pnpm lint && pnpm test`. Expected from the run report: **1,577 unit, 230 integration, 1,391 frontend (128 files)**, all green. A lower number or any red suite: STOP.
2. **Residue greps must be empty** (run each, log the output): `git grep -l -E "ICurrentTenant|TenantEntity" -- '*.cs'`; `git grep -l -i -E "Pena_e_Arte|tattooos" -- . ':(exclude)docs'`.
3. **Safety checks.** `.github/workflows/cd.yml` must not exist and `docs/infra/cd.yml.inherited` must; the repo must be private (`gh repo view --json isPrivate`; if public, STOP: the early commits contain a personal address and the template operator's identity). If `gitleaks` is installed, run it over the whole history (`gitleaks git .`); the only accepted finding is the test fixture `valid-secret-key-of-32-bytes-okk` in `AuthenticationExtensionsTests.cs`; any other finding: STOP. If `gitleaks` is not installed, note it in the log and continue.
4. **Deviation list.** Read "Deviations from the prompt" in `docs/claude/run-report-extraction-2026-11-24.md`; log one line per item with "accepted per Phi's decisions" or "needs Phi" (e.g. deviation 6, the build-time `VITE_FEATURES_*` flags). Items marked "needs Phi" do not block the merge; list them in the final log summary.
5. **Merge.**
```bash
git push origin chore/extraction
gh pr create --base main --head chore/extraction \
  --title "Extract the SynthCrate platform from the template" \
  --body "Squash merge. Reviewed by gates in docs/claude/overnight-runbook-2026-11-27.md: suites green, residue greps empty, CD disabled, repo private. Run report: docs/claude/run-report-extraction-2026-11-24.md."
gh pr merge --squash --subject "Extract the SynthCrate platform from the template"
git checkout main && git pull --ff-only origin main
git diff --quiet chore/extraction main -- . ':(exclude)docs' && echo "content identical outside docs"
```
Do **not** pass `--delete-branch`: the branch is kept for reference. If `gh pr create` or `gh pr merge` fails (permissions, branch protection, required reviews), STOP and log the exact commands Phi must run. After the merge, the content check must print "content identical outside docs"; if not, STOP.

## Stage 3: pre-run cleanup

Read `docs/claude/overnight-prompt-pre-run-cleanup-2026-11-27.md` and execute it end to end, following its section 0.1 git commands exactly (including its ABORT and STOP rules), on `chore/pre-run-cleanup`. Its run report is `docs/claude/run-report-pre-run-cleanup-2026-11-27.md`.

**Gate to continue:** the run report exists, every phase P1-P6 is marked done (P3 may be marked skipped only if `dotnet-ef` was unavailable, and then **stages 4 and 5 are skipped too**: STOP with that reason), the final self-check is all true, and the full build and all three suites were green at the last commit. Otherwise STOP.

## Stage 4: recreate the local database (only after P3 is done)

The table names changed, so a database built from the old baseline cannot be used. Scope it narrowly:
1. Read `docker-compose.yml` (`docker compose config`) and identify **only the MySQL service and its data volume**. Do not touch Redis, observability or any other volume, and do not run `docker compose down -v`.
2. Stop the MySQL service, remove only that volume, start the MySQL service again so it is empty. (Test databases named `sctest_*` live in the same server and go with it; that is expected.)
3. Apply the new baseline the way the repo documents it (`CLAUDE.md`, `README.md`, `CONTRIBUTING.md`): find it, use it, and log which way. If no documented way exists, leave the database empty and log that Phi must start the API once or run the migrations.
4. Verify with a read-only query that every table matches `^[a-z][a-z0-9_]*$` except names starting `hangfire_` and `__EFMigrationsHistory`. Log the result.
If anything in this stage fails, log it and **continue to stage 5**: the integration suite creates its own databases and does not depend on this one.

## Stage 5: risk-areas hardening

1. **Branch.** The risk-areas prompt's section 0.1 branches from `main`, which would drop the cleanup (it is not on `main`). So create its branch from the cleanup branch **first**; the prompt's resume path then picks it up:
```bash
git checkout chore/pre-run-cleanup
git rev-parse --verify --quiet feat/risk-areas-hardening >/dev/null || git checkout -b feat/risk-areas-hardening
git checkout feat/risk-areas-hardening
```
2. Read `docs/claude/overnight-prompt-risk-areas-2026-11-24.md` and execute it end to end, following its own section 0.1 (which will take the resume path), its gates, phases and final self-check. Where it says the repo does not exist yet, the cleanup's P6 note supersedes that line.
3. If its gates fail (for example G1 or G2), do not work around them: STOP with the gate's message. The Decisions Log already holds the tenancy line (2026-11-24) and the soft-delete line (2026-11-27); G1 reads the "Studio-keyed code kept dormant" list in the extraction run report.
4. If the session ends before it finishes, that is fine: the prompt resumes from its report and branch when started again with the same instruction.

## Final log summary (always write, even after a STOP)

Stage reached; what merged (PR number and merge commit); suites and counts at each gate; flagged package bumps from stage 3; "needs Phi" items (deviations, `pendingReferralCode` consumers); local database status; the branch each piece of work lives on; and what Phi must do next.
