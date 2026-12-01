# Run report: SynthCrate public dev bucket (D14, 2026-11-30)

Prompt: `docs/claude/overnight-prompt-dev-public-bucket-2026-11-30.md` (Desktop's D14). Phi's decisions PD25 and PD26
(decision form sheet `2026-11-30i`, 20:49). Run by Claude Code on 2026-11-30, about 21:35–22:00 (Europe/Paris),
autonomously.

**Result:** `synthcrate-dev-public` exists, with its r2.dev public development address switched on and a CORS rule for
the local site. The local `.env` points `R2_BUCKET_NAME` and `R2_PUBLIC_URL` at it. **No token was created** (PD26:
Phi makes the key). Local uploads still fail at presign until Phi's key and the account id are in `.env`, so the P3
smoke test was skipped.

**Update 2026-12-01:** Phi's key is in `.env`, and P3 ran and passed: audio went to `synthcrate-dev-audio` with no
public-bucket warning, an image was served from the r2.dev address, and `check-r2-cors.sh` passed for both dev buckets.
AI scan not run: no SH Labs key. One gap was flagged: creators can't set a profile image (P3 section).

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
- [x] P3 Smoke test: skipped on 2026-11-30 (waiting for Phi's key, PD26); **run on 2026-12-01 and passed**, see
      "P3. Smoke test (2026-12-01)" below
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

## P3. Smoke test (2026-12-01)

Run by Claude Code on 2026-12-01, about 01:13–01:30 (Europe/Paris), autonomously, from Desktop's go-ahead (prompt §P3
plus the skipped §P1.3 CORS check). No code, Cloudflare setting, token or `.env` was changed.

**Live state before:** tree clean, `main` = `origin/main` = `2577792`, no open PRs. Presence only: `R2_ACCOUNT_ID`,
`R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY` set; `R2_AUDIO_ACCESS_KEY_ID`, `R2_AUDIO_SECRET_ACCESS_KEY` empty (PD26);
`SHLABS_API_KEY` empty.

| Check | Result | Evidence (names and settings only) |
|---|---|---|
| App start | **Pass** | `start.sh`; the API process started at 01:16:54, after `.env` was last written (01:11:59), so it ran with Phi's key. `/health/ready` Healthy, `/api/v1/charts/top-100` 200 through Vite |
| Audio placement at startup | **Pass** | No `Audio is stored in the public bucket` warning (PB1 fallback not taken), so `IAudioStorage` is `R2AudioStorage` on `synthcrate-dev-audio`. Startup warnings were only the MediatR licence notice, an EF value-comparer notice, the dev sign-in notice and `ForwardedHeaders:TrustedProxyCidr` unset: all known, none about storage |
| Incoming object → `synthcrate-dev-audio` | **Pass** | Signed in as the demo creator (dev sign-in), created a draft release and track, `POST …/original-upload` 200. The presigned PUT's bucket (path-style URL, first path segment, read by a script that printed nothing else) was `synthcrate-dev-audio`, key under `audio/incoming/`. Browser-style PUT of a 3 s WAV (529,278 bytes) 200 |
| Original object → `synthcrate-dev-audio` | **Pass** | `POST …/original-upload/complete` 200: HEAD, sniff and copy to `audio/original/…` all go through `IAudioStorage` (`UploadCommands.cs`). Track `originalContentType` `audio/wav`, `originalBytes` 529278. `HashOriginalJob` read the original through `IAudioStorage` and logged `hashed, AI scan requested`; Hangfire job succeeded. Track status then `Processed` ("Ready to publish" in the UI) |
| No `Audio key on the public bucket` warning | **Pass** | 0 occurrences in the whole API log for the run |
| Image upload served from the r2.dev address | **Pass**, through the generic presign (see gap below) | `POST /api/v1/files/presign` (`image/png`, folder `avatars`) 200; presigned bucket `synthcrate-dev-public`; PUT 200; the returned public URL is on `https://pub-6568be97e6d745038b54f7254e10ee71.r2.dev`, and an anonymous GET returned 200 `image/png` with the same 206 bytes |
| AI scan | **Not run: no SH Labs key** | Scan requested by `HashOriginalJob`, stays `Pending` ("Scan queued" in the UI); `AiDetectionDispatchJob: not configured` as documented in `backend.md` "Local setup" |
| `check-r2-cors.sh` (§P1.3), `synthcrate-dev-public` | **Pass** | `OK http://localhost:5099 may upload (HTTP 204)` |
| `check-r2-cors.sh` (§P1.3), `synthcrate-dev-audio` | **Pass** | `OK http://localhost:5099 may upload (HTTP 204)` |

**How the CORS script was run without exposing the account id.** The id was read from `.env` with `grep`/`cut` into a
shell variable (not sourced, not echoed) and passed as the argument; the script's stderr went to `/dev/null`, because a
curl error would name the storage host, which contains the id. The script itself prints only the origin and the status.

**Observed, not a failure:** the UI shows "duration check pending" (`inspectionPending: true`). Development registers
`NotConfiguredAudioInspector` (`AudioProcessingGateways.cs`), so there's no duration check locally.

**Test data left in place (delete nothing; Phi removes it):**
- Track **"D14 P3 smoke test 2026-12-01"** (id `0b9a42c3-772d-4be6-afdc-04c3e09ed09c`), draft, unpublished, in release
  **"D14 P3 smoke test release 2026-12-01"** (id `9107e63d-d5de-414d-a2c9-c82feb25e69f`), owned by the demo creator
  ("Cato Demo"), in the local `synthcrate_dev` database.
- Its original in `synthcrate-dev-audio` under `audio/original/0b9a42c3772d4be6afdc04c3e09ed09c/` (the app deleted the
  incoming object itself after the copy, as designed).
- Test image in `synthcrate-dev-public`: `dddd0000-0000-0000-0000-000000000002/avatars/b3caf315761a4b829394cb0d11b2643c.png`
  (not attached to any profile; nothing can reference it, see the gap below, so the orphan sweep will report it).

**Gap found (flagged, not fixed): creators can't set a profile image.** `Artist.ProfileImageUrl` and `Artist.AvatarUrl`
exist and public payloads return them, but no command, endpoint or UI writes either. "My profile" opens the public
artist page, and `FileUploadField` (the presigned image upload component) is not used anywhere. Beatport, SoundCloud
and Bandcamp all let an artist set a profile photo, so this falls short of the standard (CLAUDE.md rule 6). The §P3
step "upload a profile image" was therefore run as the upload a profile photo would make: the generic presign, PUT, and
public read. Building a profile-photo editor (and its moderation path, `CreatorProfile` is already a moderation target)
waits for a prompt.

## Deviations

- 2026-11-30: `check-r2-cors.sh` not run (reason above); the API read-back and the r2.dev probe stood in for it.
  It ran on 2026-12-01 for both dev buckets and passed (P3 section).
- 2026-12-01: the profile-image step used the generic `POST /api/v1/files/presign`, because the app has no profile-photo
  upload (P3 gap).
- `backend.md` "Local setup" was updated as well as the two docs the prompt named, because it lists the same `.env`
  variables.

## Open for Phi

1. **Done by 2026-12-01** (Phi put the key and account id in `.env`; P3 passed). The original step, for the record.
   **The dev key (PD26):** R2 → Manage R2 API Tokens → Create API token, Object Read & Write, Apply to specific
   buckets only → `synthcrate-dev-public` and `synthcrate-dev-audio`. Put the Access Key ID, Secret Access Key and
   account id in `.env` as `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`, `R2_ACCOUNT_ID`; leave `R2_AUDIO_ACCESS_KEY_ID`
   / `R2_AUDIO_SECRET_ACCESS_KEY` empty. Then P3 can run (any Code session: "run D14 P3").
2. The SH Labs key (`SHLABS_API_KEY`) if AI detection should run locally.
3. Production items after the domain: a production public bucket on a custom domain, production audio CORS, the
   production audio token.
4. Remove P3's test data when convenient: track "D14 P3 smoke test 2026-12-01", its release, its original in
   `synthcrate-dev-audio`, and the test image in `synthcrate-dev-public` (P3 section lists keys).
5. Decide whether a profile-photo editor goes into a coming prompt (P3 gap).

## Tests

No code, package or config change in the repo (docs and the untracked `.env` only), so no build or test run locally.
The PR's required checks ran on GitHub and passed before merge.

2026-12-01 (P3): a live smoke test against the local app and the two dev buckets (table above), no build or test run,
because the change is this report only. P3 is recorded on branch `docs/d14-p3-smoke-2026-12-01`, committed locally and
waiting for Phi's go-ahead to push.

## Help surfaces

No Help change: there's no user-visible change (dev infrastructure and docs).

## Verify locally

```bash
git log --oneline -3 main
grep -E '^(R2_BUCKET_NAME|R2_PUBLIC_URL|R2_AUDIO_BUCKET_NAME)=' .env
for k in R2_ACCOUNT_ID R2_ACCESS_KEY_ID R2_SECRET_ACCESS_KEY; do grep -qE "^$k=.+" .env && echo "$k set" || echo "$k empty"; done
curl -s -o /dev/null -w '%{http_code}\n' https://pub-6568be97e6d745038b54f7254e10ee71.r2.dev/missing   # 404 = public on
# CORS, as run in P3 (reads the id without echoing it; stderr hidden because a curl error would name the host):
( acct=$(grep -E '^R2_ACCOUNT_ID=' .env | head -n1 | cut -d= -f2- | tr -d '\r"'"'"' ')
  for b in synthcrate-dev-public synthcrate-dev-audio; do bash tools/deploy-checks/check-r2-cors.sh "$acct" "$b" http://localhost:5099 2>/dev/null; done )
# P3 test track (app running, dev sign-in): the creator page
#   http://localhost:5099/creator/tracks/0b9a42c3-772d-4be6-afdc-04c3e09ed09c
curl -s -o /dev/null -w '%{http_code}\n' https://pub-6568be97e6d745038b54f7254e10ee71.r2.dev/dddd0000-0000-0000-0000-000000000002/avatars/b3caf315761a4b829394cb0d11b2643c.png   # 200
```
