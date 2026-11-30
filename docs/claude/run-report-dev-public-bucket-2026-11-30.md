# Run report: SynthCrate public dev bucket (D14, 2026-11-30)

Prompt: `docs/claude/overnight-prompt-dev-public-bucket-2026-11-30.md` (Desktop's D14). Phi's decisions PD25 and PD26
(decision form sheet `2026-11-30i`, 20:49). Run by Claude Code on 2026-11-30, about 21:35–22:00 (Europe/Paris),
autonomously.

**Result:** `synthcrate-dev-public` exists, with its r2.dev public development address switched on and a CORS rule for
the local site. The local `.env` points `R2_BUCKET_NAME` and `R2_PUBLIC_URL` at it. **No token was created** (PD26:
Phi makes the key). Local uploads still fail at presign until Phi's key and the account id are in `.env`, so the P3
smoke test was skipped.

**Secrets:** no key, token or account id was read out, printed, or written to a tracked file, this report or
`claude-shared`. `.env` secrets were checked for presence only. Every Cloudflare call returned names and settings only.
`whoami` was not called because it returns the account id.

## Checklist

- [x] 0.1 Live state: `main` = `origin/main` = `4055d73`, no open PRs, tree clean, `.env` ignored,
      `R2_AUDIO_BUCKET_NAME=synthcrate-dev-audio`
- [x] 0.1 Cloudflare MCP can create a bucket (`POST …/r2/buckets`), set CORS (`PUT …/cors`) and switch on r2.dev
      (`PUT …/domains/managed`); all three exist. Before the run the account had 8 buckets (the template project's
      six, `synthcrate-dev-audio`, `synthcrate-prod-audio`) and no `synthcrate-dev-public`
- [x] P1 Bucket created, r2.dev on, CORS set (below); 9 buckets afterwards, nothing else changed
- [x] P2 `.env` wired; `start.sh` already exports `CloudflareR2__BucketName` / `CloudflareR2__PublicUrl` (lines 64–65,
      no change); docs updated
- [ ] P3 Smoke test: **skipped**, waiting for Phi's key (PD26). `R2_ACCOUNT_ID`, `R2_ACCESS_KEY_ID` and
      `R2_SECRET_ACCESS_KEY` are empty; `SHLABS_API_KEY` is absent
- [x] P4 Records: this branch and PR
- [x] Close: handoff and `claude-shared\log.md` (outside the repo)

## P1. Bucket settings (names only)

| Setting | Value |
|---|---|
| Name | `synthcrate-dev-public` |
| Location | EEUR (same as `synthcrate-dev-audio`, read from the API before creating), Standard class, default jurisdiction |
| Custom domain | none |
| r2.dev public development address | **enabled**: `https://pub-6568be97e6d745038b54f7254e10ee71.r2.dev` (public by design) |
| CORS | one rule, id `Local dev presigned upload and image reads (PD25)`: origins `http://localhost:5099`; methods `GET`, `PUT`, `HEAD`; headers `Content-Type`; max age 3600 (CF3) |
| Token | none (PD26) |

**CORS shape.** D13's `synthcrate-dev-audio` rule allows only `PUT` with `Content-Type`, max age 3600. This bucket
holds images that the browser reads from r2.dev, and `GetPresignedUploadUrlQuery` presigns a browser PUT through
`IR2Service`, so the rule adds `GET` and `HEAD`. That's the set `tools/deploy-checks/check-r2-cors.sh` recommends.
Recorded as CF3.

**Checks.** The CORS rule and r2.dev status were read back through the API after they were set. An anonymous `GET` of a
missing object on the r2.dev address returned 404, so public access is on (a disabled r2.dev returns 401).
`check-r2-cors.sh` was **not run**: it takes the account id as an argument and `R2_ACCOUNT_ID` is empty in `.env`.
Getting the id from the MCP would have put it in the conversation. Run it once Phi's values are in `.env` (below).

## P2. Local wiring and docs

- `.env` (untracked): `R2_BUCKET_NAME=synthcrate-dev-public`, `R2_PUBLIC_URL=https://pub-6568be97e6d745038b54f7254e10ee71.r2.dev`
  (no trailing slash; `R2Service` trims one anyway). `R2_AUDIO_BUCKET_NAME` unchanged; the audio key pair left empty.
- `docs/infra/private-audio-bucket.md`: status table row for `synthcrate-dev-public`; the "no public bucket" paragraph
  now says the dev one exists and the production one waits for the domain; step 4 and "Local development" describe the
  single dev key (PD26, PB2).
- `.claude/skills/run-synthcrate-app/SKILL.md` gotcha and `docs/claude/backend.md` "Local setup": the two dev bucket
  names and the single key.
- `docs/claude/architecture.md` Decisions Log: PD25, PD26, CF3.

## Deviations

- `check-r2-cors.sh` not run (reason above); the API read-back and the r2.dev probe stand in for it.
- `backend.md` "Local setup" was updated as well as the two docs the prompt named, because it lists the same `.env`
  variables.

## Open for Phi

1. **The dev key (PD26):** R2 → Manage R2 API Tokens → Create API token, Object Read & Write, Apply to specific
   buckets only → `synthcrate-dev-public` and `synthcrate-dev-audio`. Put the Access Key ID, Secret Access Key and
   account id in `.env` as `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`, `R2_ACCOUNT_ID`; leave `R2_AUDIO_ACCESS_KEY_ID`
   / `R2_AUDIO_SECRET_ACCESS_KEY` empty. Then P3 can run (any Code session: "run D14 P3").
2. The SH Labs key (`SHLABS_API_KEY`) if AI detection should run locally.
3. Production items after the domain: a production public bucket on a custom domain, production audio CORS, the
   production audio token.
4. The test track P3 will create: none yet.

## Tests

No code, package or config change in the repo (docs and the untracked `.env` only), so no build or test run locally.
The PR's required checks ran on GitHub and passed before merge.

## Help surfaces

No Help change: there's no user-visible change (dev infrastructure and docs).

## Verify locally

```bash
git log --oneline -3 main
grep -E '^(R2_BUCKET_NAME|R2_PUBLIC_URL|R2_AUDIO_BUCKET_NAME)=' .env
for k in R2_ACCOUNT_ID R2_ACCESS_KEY_ID R2_SECRET_ACCESS_KEY; do grep -qE "^$k=.+" .env && echo "$k set" || echo "$k empty"; done
curl -s -o /dev/null -w '%{http_code}\n' https://pub-6568be97e6d745038b54f7254e10ee71.r2.dev/missing   # 404 = public on
# After Phi's key is in .env (reads the id without echoing it):
( set -a; . ./.env; set +a; bash tools/deploy-checks/check-r2-cors.sh "$R2_ACCOUNT_ID" synthcrate-dev-public http://localhost:5099 )
```
