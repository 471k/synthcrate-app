# Overnight master prompt: SynthCrate public dev bucket (D14, 2026-11-30)

**Requester:** Phi · **Origin:** decision form sheet `2026-11-30i`, submitted 20:49: PD25 (Code creates the public dev
bucket through the Cloudflare MCP) and PD26 (Phi makes one key for both dev buckets), recorded in
`claude-shared\handoffs\desktop-decisions-2026-11-30.md`. Background: the D13 run report's finding that SynthCrate has no
main (public) bucket of its own. · **Mode:** fully autonomous, no user present. Never stop to ask. A STOP skips that
phase and what depends on it; record why and continue.

**What this run may do, and nothing else:**
- **Cloudflare (Cloudflare MCP only):** create **one** bucket, `synthcrate-dev-public`; switch on its r2.dev public
  development address; set its CORS. Nothing else in the account: no other bucket created, changed or deleted, no
  custom domain, no DNS, no token (PD26: Phi makes the key).
- **Local:** write `R2_BUCKET_NAME` and `R2_PUBLIC_URL` into `.env` (bucket name and public address, not secrets).
  **Never** write, read out or print `R2_ACCOUNT_ID`, `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY` or any other secret;
  check those only for presence (set / empty).
- **GitHub:** one docs PR for the records (P4), merged on green required checks. No direct push to `main`, no
  force-push, no `--admin`, no closing keyword followed by `#<number>`.

**Secrets rule (hard):** no key, token or account id in the chat, a log, a tracked file, the run report, the handoff or
`claude-shared`. The r2.dev address is public by design and may be written to `.env` and the run report.

---

## 0. Before anything
### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main     # 4055d73 4055d73
gh pr list --state open --json number                             # []
git status --short                                                # empty
git check-ignore .env && echo ignored                             # ignored
grep -E '^R2_AUDIO_BUCKET_NAME=' .env                             # synthcrate-dev-audio (a name; fine to show)
```
Cloudflare MCP: confirm it can create a bucket, set CORS, and switch on r2.dev (managed/public dev domain). Record
which of the three exist. List buckets and confirm `synthcrate-dev-public` doesn't exist yet (if it does, STOP P1–P2:
don't reuse or change it; record who made it if visible).

### 0.2 Run report
`docs/claude/run-report-dev-public-bucket-2026-11-30.md`: checklist P1–P4 + Close.

---

## 1. Decisions
| ID | Decision (Phi, 2026-11-30 20:49) | Phase |
|---|---|---|
| PD25 | Code creates `synthcrate-dev-public` through the MCP: r2.dev on (dev images only), CORS for `http://localhost:5099`; name and public address into `.env` | P1–P2 |
| PD26 | Phi makes one key for both dev buckets and puts it and the account id into `.env`; the audio key pair stays empty | Phi (P3 only checks) |

## 2. Do not touch
| What | Why |
|---|---|
| The template project's six buckets, `synthcrate-prod-audio`, `synthcrate-dev-audio` | Not decided; D13 already set the audio buckets. |
| Tokens, DNS, custom domains, Workers, Pages | PD26 and standing rules. |
| `main` directly, `chore/extraction`, `c2508a9`, CD, dormant modules | Standing rules. |
| Application code | Nothing to change: the app already reads `R2_*` through `start.sh` (P2). |

## 3. Constraints (restated)
No code or package change. Never log PII or secrets. Tests after each phase; never push red.

---

## P1. Create the bucket (PD25)
1. Create `synthcrate-dev-public` in the same location as `synthcrate-dev-audio` (EEUR), Standard class.
2. Switch on its **r2.dev public development address**. This bucket holds dev images only (profile and cover images
   served to the local site). Record the address (`https://pub-….r2.dev`); it's public by design. If the MCP can't
   switch it on, record it and add the dashboard click (Settings → Public Development URL → Allow) to Phi's list.
3. **CORS:** allow `PUT` and `GET` (and `HEAD`) from `http://localhost:5099`, headers `Content-Type`. Before setting it,
   read how image uploads work (`SynthCrate.Application/Files/Queries/GetPresignedUploadUrlQuery.cs`, which presigns a
   browser PUT) and the shape D13 used for `synthcrate-dev-audio`, and match them. Check with
   `bash tools/deploy-checks/check-r2-cors.sh` if it runs without printing a secret (it takes the account id as an
   argument: read it from `.env` into a shell variable without echoing it, or skip the script and record why).
4. No custom domain. Record the final settings (names only) in the run report.
**Help:** no Help change.

## P2. Local wiring
- `.env`: `R2_BUCKET_NAME=synthcrate-dev-public`, `R2_PUBLIC_URL=<the r2.dev address>`. Leave `R2_AUDIO_BUCKET_NAME`
  as it is (`synthcrate-dev-audio`) and the audio key pair empty (PD26).
- Confirm `.claude/skills/run-synthcrate-app/start.sh` exports `CloudflareR2__BucketName` and `CloudflareR2__PublicUrl`
  from those two (it does since D3); no change expected.
- `docs/infra/private-audio-bucket.md` "Local development" section and `SKILL.md`'s gotcha: name `synthcrate-dev-public`
  as the dev public bucket, and say one key with Object Read & Write on both dev buckets is enough (PD26, PB2).

## P3. Smoke test, only if Phi's key is already in `.env`
Check presence only: `for k in R2_ACCOUNT_ID R2_ACCESS_KEY_ID R2_SECRET_ACCESS_KEY; do grep -qE "^$k=.+" .env && echo "$k set" || echo "$k empty"; done`.
- All three set: start the app with the run skill, sign in as the demo creator, upload a short audio file to a draft
  track, and confirm from the API log (no values printed) that the incoming and original objects went to the audio
  bucket, with no "audio key on the public bucket" warning; then upload a profile image and confirm it's served from the
  r2.dev address. If `SHLABS_API_KEY` is set too, note whether the AI scan ran (the dispatcher's one log line). Delete
  nothing afterwards; record the test track's title so Phi can remove it.
- Any empty: skip P3 and record "waiting for Phi's key (PD26)".
**Help:** no Help change.

## P4. Records
Branch `docs/dev-public-bucket-2026-11-30`: Decisions Log rows PD25 and PD26 ("Phi (decision form, 2026-11-30 20:49)");
the doc updates from P2; this prompt copied to `docs/claude/overnight-prompt-dev-public-bucket-2026-11-30.md`; the run
report. Commit `docs(infra): record the SynthCrate dev public bucket`; PR; merge on green.

## 4. Close
- [ ] Exactly one bucket created; nothing else in Cloudflare changed.
- [ ] `.env` has the bucket name and r2.dev address; no secret was read out, printed or written by this run.
- [ ] P3 done or skipped with the reason; the records PR merged; `main` == `origin/main`.
- [ ] Refresh `claude-shared\handoffs\handoff-2026-11-30.md` (new block, real time) with what's left for Phi (the key if
      still missing, r2.dev if the MCP couldn't, the SH Labs key, production items after the domain); append
      `claude-shared\log.md` lines; give Phi a short report to paste to Desktop.
