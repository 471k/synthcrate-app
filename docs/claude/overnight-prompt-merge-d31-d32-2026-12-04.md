# Prompt: merge provenance v2 and the email preview links, tidy the consultation repo (D34, 2026-12-04)

**Requester:** Phi · **Origin:** form sheet `2026-12-04a`, submission `q5on20di7w6zy0fls5fv`, 00:56: PD51 and PD52
(push and merge D31 and D32 on green), PD53 (keep `frame-src 'self'`), PD54 (keep the lyrics rule), PD55 (D31 first),
PD56 and PD57 (consultation repo: delete the merged branch and the stray `AGENTS.md`). Facts from
`code-instructions-desktop-2026-12-04.md` and live refs read by Desktop at 00:52. · **Mode:** fully autonomous, no user
present. Never stop to ask. A STOP ends that part: record why and continue with the parts that don't depend on it.
**GitHub (README rule 10):** the go-ahead covers **`feat/provenance-v2-2026-12-03`** and
**`feat/email-preview-link-2026-12-03`** in the app repo, and deleting **`docs/todo-ai-store-backlog-2026-12-03`** in
the consultation repo. One PR per app branch, merged only when the **7** required checks are green, merge commit. No
direct push to `main`, no force-push, no `--admin`, no empty commits. Never write a closing keyword followed by
`#<number>`. PR bodies end with your session's attribution lines.

## 0. Live-state check (STOP and report if a line differs)
```bash
cd synthcrate-app
git status --short                                            # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main # de4558d twice
git rev-parse --short feat/provenance-v2-2026-12-03           # eb22ce9 (8 commits on de4558d)
git rev-parse --short feat/email-preview-link-2026-12-03      # 8676f25 (6 commits on de4558d)
git ls-remote --heads origin feat/provenance-v2-2026-12-03 feat/email-preview-link-2026-12-03   # nothing
gh pr list --state open --json number                         # []
cd "../Engineering Consultation"
git status --short                                            # only "?? AGENTS.md"
git rev-parse --short main; git rev-parse --short origin/main # 68c6321 twice
```

## 1. D31 first (PD51, PD54, PD55)
1. `git checkout feat/provenance-v2-2026-12-03`. One commit `docs(claude): record PD51, PD53-PD55`: Decisions Log rows
   PD51 (go-ahead for this branch), PD54 ("Keep: lyrics don't change the label; confirms PV4"), PD55 (D31 then D32),
   and PD53 ("Keep `frame-src 'self'`; confirms D32-C2", recorded here so it lands with the first merge); where PV4's
   row or D31's run report says the lyrics reading waits for Phi, add "confirmed by Phi (PD54)". Body `[skip-help-sync]`.
2. Full suite (build, unit, integration, format, `tsc -b`, lint, Vitest, Playwright both projects, `pnpm test:csp`).
   `e2e/scroll-restoration.spec.ts` is a known flaky check (D29): if it alone fails, rerun that spec once and record it;
   anything else red → STOP part 1 and part 2.
3. Push, `gh pr create --base main --title "feat(provenance): per-part AI declaration and the Fully AI / AI-assisted label"`.
   Body: D31 summary (parts, plan + channel, PD38 publish gate, AS1 label with PD54, derived v1 fields, backfill
   migration, DDEX spec, Help), **the save request changes shape** (frontend and API in this one PR), tests.
4. `gh pr checks <n> --watch` (no `jq`; up to 60 minutes). Green → `gh pr merge <n> --merge`. A red check: rerun once only
   for the known flaky spec; otherwise STOP, leave the PR open.
5. `git checkout main && git pull --ff-only`; record the merge commit; post-merge CI/CodeQL noted (wait ≤ 20 minutes).

## 2. D32 next (PD52, PD53)
Only if part 1 merged.
1. `git checkout feat/email-preview-link-2026-12-03 && git merge --no-ff origin/main -m "Merge main (D31 provenance v2) into feat/email-preview-link-2026-12-03"`.
   Expected conflict: `docs/claude/architecture.md` Decisions Log appends only. Keep both sides, rows in date order,
   nothing dropped. Any other conflict: resolve keeping both changes and record each file; a code conflict you can't
   resolve with certainty → STOP part 2.
2. One commit `docs(claude): record PD52 and the D34 merges`: Decisions Log row PD52; where D32-C2 says it waits for
   Phi, add "confirmed by Phi (PD53)"; and the run report `docs/claude/run-report-merge-d31-d32-2026-12-04.md` covering
   §0, part 1 (PR number, merge commit, checks, post-merge CI) and part 2 up to this commit (the D32 merge itself goes in
   the code report and handoff only, so no further docs PR is needed). Copy this prompt to
   `docs/claude/overnight-prompt-merge-d31-d32-2026-12-04.md`. Body `[skip-help-sync]`.
3. `corepack pnpm install --frozen-lockfile`; full suite as in part 1. Red (other than the one flaky rerun) → STOP.
4. Push, `gh pr create --base main --title "feat(notifications): single-use signed links for email previews"`. Body: D32
   summary, the **new anonymous endpoint** and its mitigations (single use, 60 s, bound to user and notification, Redis,
   no-referrer, kept out of nginx and API logs, AllowAnonymous row), PD53 `frame-src 'self'`, `NotificationPreview__LinkKey`
   needed per environment (D32-C5; empty → simplified preview), tests incl. `test:csp` 14.
5. Checks, merge on green, `git pull --ff-only`, post-merge CI noted, as in part 1.

## 3. Consultation repo (PD56, PD57), independent of parts 1–2
```bash
cd "../Engineering Consultation"
git push origin --delete docs/todo-ai-store-backlog-2026-12-03   # remote branch (merged in #10)
git branch -d docs/todo-ai-store-backlog-2026-12-03              # local; -d refuses an unmerged branch: if it refuses, STOP and record
rm AGENTS.md                                                     # untracked, never committed
git status --short                                               # empty
```
Don't touch `docs/todo-2026-11-29` or anything else.

## Do not touch
Anything beyond the two app branches and the two consultation items above; the content of D31/D32 beyond the records
commits and the merge resolution; `chore/extraction`, `c2508a9`; CD; dormant modules; production CSP disposition
(still report-only).

## Help
No Help change in this run (both branches carry their own Help).

## Close
`claude-shared\handoffs\code-report-merge-d31-d32-2026-12-04.md`: both PRs (numbers, merge commits, checks, post-merge
CI), the conflict resolution, the consultation cleanup, the final `main`, README row verbatim. Refresh
`handoff-2026-11-30.md`; log lines. Update Code's `project-state` memory if you keep one.
