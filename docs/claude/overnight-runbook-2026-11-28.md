# Overnight runbook: public catalog UX → AI detection → browse and template removal → tattoo remnant removal (2026-11-28)

**Requester:** Phi · **Origin:** Engineering Consultation chat 2026-11-28 ("give instructions for Claude Code") ·
**Mode:** fully autonomous, no user present. Take the most reasonable reading, log it, never stop to ask, except where
a rule below says STOP.
**Where to start:** Claude Code in `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`, on `main`, with Docker
running.

This runbook only sequences four overnight prompts and puts gates between them. **Each stage's own rules live in the
prompt it names: follow that prompt exactly. This file adds only the order, the gates and the local merges.**

| Stage | Prompt | Branch it creates | Decisions |
|---|---|---|---|
| 2 | `docs/claude/overnight-prompt-public-catalog-ux-2026-11-28.md` | `feat/public-catalog-ux` | UX1–UX3 |
| 3 | `docs/claude/overnight-prompt-ai-detection-2026-11-28.md` | `feat/ai-detection` | F10, AD* |
| 4 | `docs/claude/overnight-prompt-browse-and-template-removal-2026-11-28.md` | `feat/browse-and-template-removal` | UX4–UX8 |
| 5 | `docs/claude/overnight-prompt-tattoo-remnant-removal-2026-11-28.md` | `chore/tattoo-remnant-removal` | UX9 |

Stages 4 and 5 check that the earlier runs are **on `main`** before they start. This runbook satisfies that with a
**local** `--no-ff` merge after each stage passes its gate. Nothing is pushed: Phi reviews the whole stack in the morning
and decides what to push. Each merge is tagged first, so any of them can be undone with one `git reset`.

---

## Rules for the whole run

- **Log** every stage start, gate result, merge and STOP reason in
  `C:/Users/User/Documents/Projects/SynthCrate/runbook-log-2026-11-28.md` (outside the repo on purpose, so the prompts'
  `git add -A` checkpoints never commit it). Append; never rewrite earlier lines.
- **Task list:** one task per stage, marked complete only when its gate passes.
- **STOP means:** log the reason and the exact command(s) Phi needs to run next, and end the run. Never skip to a later
  stage: each one needs the one before it.
- **Resume:** if this runbook is started again, read the log, and continue from the first stage without a "PASSED"
  line. A stage whose branch exists is resumed through that prompt's own resume path, never recreated.
- **Never:** push, open a PR, force anything, delete a branch or tag, rewrite history on `main` (except the documented
  rollback below), edit a test to make it pass, print or write a secret, run a migration against any database other than
  the local dev one and the integration fixtures.
- **Pena e Artë is a separate project.** If your session loaded rules from `Pena_e_Artë_AIO_Studio\claude-shared`
  (folder ownership, `log.md`, POK ids, Desktop/Code handoffs) through a global `~/.claude/CLAUDE.md`, they do not
  apply here. This repo's `CLAUDE.md` and `docs/claude/*` are the rules.
- **Constraints for any code you touch** (restated; the prompts repeat them): no new npm/NuGet packages without flagging
  them in the log; no `useEffect` for data fetching; TypeScript strict, no `any`; explicit C# types; MediatR +
  FluentValidation, no logic in endpoints; every endpoint `.RequireAuthorization()` with the right policy or
  `.AllowAnonymous()` + rate limit with its AllowAnonymous row; ownership guards per the recorded tenancy decision
  (global catalog, 2026-11-24); never log PII; Serilog structured logs only; tests ship with every change.
- **`AGENTS.md`** is an untracked file of Phi's. The first prompt's checkpoint (`git add -A`) will commit it; that is
  allowed by every prompt. Do not edit it.

---

## Stage 0: preflight

1. `git branch --show-current` prints `main`; `git log --oneline -1` shows `9e93329` or a later commit. Otherwise STOP.
2. `docker info`, `dotnet --version`, `corepack pnpm --version` work; `dotnet ef --version` works (stages 3 and 4 add
   migrations). Any missing: STOP.
3. Playwright's Chromium is installed (`corepack pnpm exec playwright --version` in `frontend/`; install the browser
   with `corepack pnpm exec playwright install chromium` if missing: a browser binary, not a package).
4. Log HEAD, `git status --short`, and whether `AiDetection__ShLabs__ApiKey` is **set** in the environment (log only
   "set" or "not set", never the value). Stage 3 handles both cases by its own rules.

## Stage 1: commit the 2026-11-28 consultation documents on `main`

Stage exactly these files (no `git add -A`), then commit:
```bash
git add docs/claude/architecture.md docs/claude/frontend.md \
        docs/claude/ui-reference-2026-11-28.md docs/claude/ui-reference/README.md \
        docs/claude/copy-placeholders-2026-11-28.md \
        docs/claude/overnight-prompt-public-catalog-ux-2026-11-28.md \
        docs/claude/overnight-prompt-ai-detection-2026-11-28.md \
        docs/claude/overnight-prompt-browse-and-template-removal-2026-11-28.md \
        docs/claude/overnight-prompt-tattoo-remnant-removal-2026-11-28.md \
        docs/claude/overnight-runbook-2026-11-28.md
git diff --cached --name-only
git commit -m "docs: 2026-11-28 decisions UX1-UX9, UI reference, copy placeholders, four overnight prompts and runbook"
git status --short
```
If `git diff --cached --name-only` shows any file outside `docs/claude/`, unstage everything and STOP. If a listed file
does not exist, log it and continue without it, except a prompt file: a missing prompt is a STOP. Any other file still
listed by `git status` afterwards (e.g. `AGENTS.md`) is left untouched.

## Stages 2–5: the same five steps for each prompt

For stage *N* with prompt *P* and branch *B* from the table:

**a. Start.** `git checkout main`; log HEAD. (The tag is taken in step d, right before the merge, so it includes any
checkpoint commit *P* makes on `main` in its section 0.1.)

**b. Run.** Read *P* and execute it end to end, following its section 0.1 git commands exactly (including its gates,
ABORT and STOP rules), its phases and its final self-check. If *P* STOPs, this runbook STOPs (log *P*'s reason).

**c. Gate.** All must hold; log each:
1. *P*'s run report exists and every phase is marked done (a phase *P* itself allows to be skipped may be skipped,
   with *P*'s stated reason).
2. *P*'s final self-check section in the run report shows every item passing.
3. On *B*, re-run independently: `dotnet build SynthCrate.slnx -c Release`;
   `dotnet test tests/SynthCrate.UnitTests -c Release --no-build`;
   `dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build`;
   `cd frontend && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test && corepack pnpm exec playwright test`.
   All green. Log the counts.
4. `git status --short` is empty on *B* (everything committed).
5. `git diff --stat main..B -- package.json frontend/package.json frontend/pnpm-lock.yaml '*.csproj'` is empty, or every
   change is one *P* explicitly allows and flags. Otherwise STOP.

Any failure: STOP, leave *B* as it is, do not merge.

**d. Merge locally.**
```bash
git checkout main
git tag runbook-2026-11-28/before-merge-N
git merge --no-ff B -m "Merge B (stage N of overnight-runbook-2026-11-28)"
dotnet build SynthCrate.slnx -c Release
cd frontend && corepack pnpm exec tsc -b && corepack pnpm test && cd ..
```
- Merge conflict: `git merge --abort`, log the conflicting files, STOP.
- Build or tests red after the merge: roll back with `git reset --hard runbook-2026-11-28/before-merge-N` (this only
  undoes the local merge you just made; *B* keeps all its work, and untracked files are untouched), log the failures,
  STOP.

**e. Log** "Stage N PASSED", the merge commit, and the run report's open items, then go to the next stage.

### Stage-specific notes
- **Stage 3 (AI detection):** its sequencing note says it runs after the public-catalog run and touches
  `PublicTrackPage.tsx` in one place; after stage 2's merge it branches from a `main` that contains that run. If the SH
  Labs key is not set, follow the prompt's own rules for that case (no secret is ever requested, read or printed).
- **Stage 4 (browse and template removal):** its migration drops the portfolio, review and saved-image tables on the
  local dev database only. Its "Before you deploy this branch" section must be present in its run report (gate item 2
  covers it). Copy that section into the log. Note in the log that the AI-detection prompt records the app as local
  only today (decision AD3), which is consistent with the UX5 data assumption; Phi still confirms before any deploy.
- **Stage 5 (tattoo remnant removal):** its §0.1 gate checks `main` for the stage 2 and stage 4 work; the merges above
  satisfy it.

## Stage 6: bring the local dev database up to date

Apply the migrations the way the repo documents it (`docs/claude/database.md` "Migrations", `README.md`,
`CONTRIBUTING.md`, `.claude/skills/run-synthcrate-app/`): find it, use it, log which way. Do not drop or recreate
volumes. If it fails, log it and continue: the integration suites create their own databases.

## Stage 7: morning summary (in the log)

Write a final section with:
1. Each stage: PASSED / STOPPED, branch, merge commit, run report path, test counts.
2. The tags created, and how to undo any stage: `git reset --hard runbook-2026-11-28/before-merge-N` on `main`
   (undoes that stage's merge and every later one; the branches keep their work).
3. What Phi has to do, collected from the run reports:
   - review `main` (it is ahead of `origin/main` and **not pushed**), then push or open PRs as Phi decides;
   - confirm the stage 4 data gate before deploying anywhere;
   - give Legal the "For Legal" section from the tattoo-remnant run report;
   - give Marketing `docs/claude/copy-placeholders-2026-11-28.md`;
   - the SH Labs key, if it was not set and Phi wants live scans (set it in the environment, never in a file);
   - every open decision and flagged item the run reports list.

---

## If the night runs out

Each prompt is resumable and this runbook is too: starting it again reads the log and continues at the first stage
without "PASSED". Never start a later stage by hand while an earlier one is unfinished.
