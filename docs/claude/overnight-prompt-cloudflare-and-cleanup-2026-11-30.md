# Overnight master prompt: Cloudflare audio buckets, CD settings, npm alerts (D13, 2026-11-30)

**Requester:** Phi · **Origin:** Phi in the Desktop chat, 2026-11-30 16:02 ("Claude Code has cloudflare's MCP
installed. give instructions to implement everything else possible"), recorded as PD22–PD24 in
`claude-shared\handoffs\desktop-decisions-2026-11-30.md`. Facts: the 13:47 handoff block, `docs/infra/private-audio-bucket.md`,
live git at `80a8497`. · **Mode:** fully autonomous, no user present. Never stop to ask. A STOP skips that phase and
what depends on it; record why and continue.
**Assumed (decided, don't reopen):** global catalog + ownership guards; non-tenant `DeletedAt` filter; PD4/PD20 (private
audio bucket, refuse to start without it outside Development/Testing); PB1–PB3.

**What this run may do, and nothing else:**
- **Cloudflare (through the Cloudflare MCP only):** read the account's R2 buckets and their settings; **create** two new
  buckets (P2); set CORS on the **dev** audio bucket only; create bucket-scoped R2 tokens **only if** the MCP offers it.
  **Never** delete, rename or change the settings of an existing bucket; never enable a custom domain or r2.dev on any
  bucket; never touch DNS, Workers, Pages or anything outside R2.
- **GitHub:** branches + PRs, merged only on green required checks (README rule 10). No direct push to `main`, no
  force-push, no `--admin`, no closing keyword followed by `#<number>` in any commit message or PR body.
- **Local:** write non-secret bucket names, and secret values only as P3 allows, into the local `.env` (git-ignored).

**Secrets rule (hard):** a token value, secret key or account id is never printed in the chat or a log, never written to
a tracked file, a run report, the handoff or `claude-shared`. If a tool would print one, don't call it that way. Names
of buckets and variables are fine.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main     # 80a8497 80a8497
gh pr list --state open --json number                             # []
git status --short                                                # empty
git check-ignore .env && echo ignored                             # ignored (STOP if .env is tracked)
```
**Cloudflare MCP:** list its tools and record, by name, which of these exist: list buckets, create bucket, get/set
bucket CORS, get custom-domain / r2.dev status, create API tokens. The phases below use only what exists. If the MCP
isn't connected or can't reach the account: skip P1–P4, record it, continue with P5–P7.

### 0.2 Run report
`docs/claude/run-report-cloudflare-and-cleanup-2026-11-30.md`: checklist P1–P7 + Close; for Cloudflare, record
**names and settings only**.

---

## 1. Decisions
| ID | Decision | Phases |
|---|---|---|
| PD22 | Create the private audio bucket now, plus a dev audio bucket; production CORS waits for the production domain | P1–P4 |
| PD23 | Add the three audio variable names to `docs/infra/cd.yml.inherited` and the runbook now | P5 |
| PD24 | Lift the three npm alerts to fixed versions in a small PR | P6 |
**Taken by this run (Decisions Log, "Claude Code (Cloudflare setup, design choice)"):** the bucket names (follow the
account's existing naming pattern, e.g. `<prefix>-audio` and `<prefix>-audio-dev`; record why); location hint: the
same as the existing primary bucket.

## 2. Do not touch
| What | Why |
|---|---|
| Existing buckets' settings, objects, domains; deleting anything in Cloudflare | Not decided; irreversible or public-facing. |
| Production CORS origins | The production domain isn't decided (TODO §5). |
| A production deployment, Vault, CD workflows that run | CD stays disabled; nothing is deployed. |
| The SH Labs key | Phi's account; not in reach. |
| `main` directly, `chore/extraction`, `c2508a9`, dormant modules | Standing rules. |

## 3. Constraints (restated)
No new packages (P6 changes only lockfile resolutions of existing transitive packages, plus a `pnpm.overrides` entry if
needed). TypeScript strict, no `any`; RTK Query, no `useEffect` for data fetching; explicit C# types; MediatR +
FluentValidation; `.RequireAuthorization`; `OwnershipGuard` + 404 tests: unchanged. Never log PII or secrets; Serilog
only. Tests after each phase; never push red.

---

## P1. Inventory (read-only)
Through the MCP: list R2 buckets. For each, record name, creation date, and whether it has a custom domain and whether
r2.dev is enabled (if the MCP exposes it). Answer these in the run report:
1. Does `synthcrate-prod-private` exist (named in `docs/infra/secrets-rotation-runbook.md`, text from the template)?
2. Which bucket is the primary (public images) one, and is it publicly served? If yes, objects under `audio/` in it
   are reachable by key (they can exist only from local dev uploads under the PB1 fallback). Count them if the MCP can
   list by prefix; **don't delete** them; record it for Phi.
3. Is there already a dev bucket the local `R2_*` settings were meant for?
**Help:** no Help change.

## P2. Create the two audio buckets (PD22)
If the MCP can create buckets: create the production audio bucket and the dev audio bucket (names per §1). Then verify
each has **no custom domain** and **r2.dev disabled** (the default); if r2.dev is on, turn it off (it's a new bucket of
this run, so that's allowed). If a bucket with the chosen name already exists, don't reuse or change it: pick the
pattern's next name and record it.
**CORS:** on the dev audio bucket only, allow `PUT` from `http://localhost:5099` with the `Content-Type` header (the
runbook's step 3 shape; add `GET`/`HEAD` only if the runbook says the app needs them). Production bucket: no CORS yet;
record "pending the production domain".
If the MCP can't create buckets or set CORS: record it and list the exact manual steps for Phi (from the runbook).
**Help:** no Help change.

## P3. Tokens
Only if the MCP can create an R2 API token **scoped to one bucket** with Object Read & Write:
- create one for the **dev** audio bucket and write its access key id and secret straight into `.env` as
  `R2_AUDIO_ACCESS_KEY_ID` / `R2_AUDIO_SECRET_ACCESS_KEY`, without printing them (pipe the tool output into the file, or
  use the MCP's write path; if values would appear in the transcript, don't create the token);
- **don't** create a production token: there's no deployed environment and no approved store for it. Record it as a
  Phi step for the first deployment.
If the MCP can't scope a token to a bucket, create none; record the manual step.

## P4. Local wiring
- `.env`: `R2_AUDIO_BUCKET_NAME=<dev audio bucket>` (a name, not a secret).
- If the primary `R2_*` settings are still empty, local uploads still fail at presign (the audio bucket alone isn't
  enough). Record this, and the existing dev bucket from P1 if any, as a Phi step; don't create a public primary bucket.
- If the dev token was created (P3) **and** primary R2 is configured: start the app with the run skill, upload a short
  track as the demo creator, and confirm in the API log that the original went to the audio bucket (no
  "audio key on the public bucket" warning). Otherwise skip and say why.

## P5. CD settings (PD23)
Branch `docs/cd-audio-settings` from `main`. In `docs/infra/cd.yml.inherited`, wherever the other `CloudflareR2__*`
values are passed to the deployment, add `CloudflareR2__AudioBucketName`, `CloudflareR2__AudioAccessKeyId`,
`CloudflareR2__AudioSecretAccessKey` from secrets with the same naming style as their neighbours, plus a comment citing
PD20. In `docs/infra/private-audio-bucket.md` and `docs/infra/secrets-rotation-runbook.md`, add the audio token to the
secrets list, and correct the `synthcrate-prod-private` text from P1's finding. Commit
`docs(infra): pass the audio bucket settings in the inherited CD workflow`; PR; merge on green.
**Help:** no Help change (operator docs).

## P6. npm alerts (PD24)
Branch `chore/npm-security-alerts` from `main`. Facts at `80a8497`: `frontend/pnpm-lock.yaml` resolves
`source-map-js@1.2.1` (CVE-2026-93749, fixed in 1.2.2; `1.2.4` is also present), `browserslist@4.28.2`
(CVE-2026-73088/73089, fixed in 4.28.7), `baseline-browser-mapping@2.10.33` (medium; read its advisory on GitHub's
Security tab with `gh api repos/471k/synthcrate-app/dependabot/alerts` and use the fixed version it names).
1. `cd frontend && corepack pnpm update source-map-js browserslist baseline-browser-mapping` (transitive updates within
   their parents' ranges). If a parent's range blocks a fixed version, add a `pnpm.overrides` entry for that package
   only, with a comment naming the CVE.
2. The lockfile must no longer resolve any vulnerable version (`grep` each name); `package.json` dependencies unchanged
   except `pnpm.overrides`.
3. Full frontend checks: `tsc -b`, lint, Vitest, `pnpm build`, Playwright both projects (`PLAYWRIGHT_PORT=5098`).
4. Commit `chore(frontend): lift transitive source-map-js, browserslist and baseline-browser-mapping to fixed versions`
   (no `#` numbers); PR; merge on green. Afterwards `gh api repos/471k/synthcrate-app/dependabot/alerts --jq '[.[] | select(.state=="open")] | length'`
   → 0 (record; alerts may take a few minutes to close).
**Help:** no Help change.

## P7. Records
Branch `docs/cloudflare-and-cleanup-2026-11-30`: Decisions Log rows PD22–PD24 ("Phi, in chat, 2026-11-30 16:02") and the
naming choice; Feature Module Map or `backend.md` note of the bucket names (names only); this prompt copied to
`docs/claude/overnight-prompt-cloudflare-and-cleanup-2026-11-30.md`; the run report. Commit
`docs(decisions): record PD22-PD24 and the Cloudflare setup`; PR; merge on green.

---

## 4. Do not build blind
- Production CORS, the production token and setting production variables: after the production domain and the first
  deployment target are decided.
- Moving or deleting dev `audio/` objects in the public bucket (P1 item 2): Phi decides.

## 5. Close
- [ ] Nothing in Cloudflare deleted or changed except the two new buckets (and the dev bucket's CORS).
- [ ] No secret value in any tracked file, run report, handoff, log, or the chat transcript; `.env` still git-ignored.
- [ ] PRs from P5, P6, P7 merged on green (or skipped with a reason); `main` == `origin/main`; full checks green.
- [ ] Dependabot open alerts: 0, or the remaining ones listed with why.
- [ ] Refresh `claude-shared\handoffs\handoff-2026-11-30.md` (new block, real time) with a short **"Phi still needs to"**
      list: anything the MCP couldn't do (tokens, CORS, production values), the primary dev bucket if local uploads still
      fail, the SH Labs key; append `claude-shared\log.md` lines; give Phi a short report to paste to Desktop.
