# Private audio bucket (PD4)

Owner: Phi (Cloudflare account). Written 2026-11-30 by the private-audio-bucket run (D9). Names only: no value of any
key, token or account id belongs in this file or any tracked file.

## Why

"Originals are never served publicly" (CLAUDE.md). Until 2026-11-30 audio originals (`audio/original/…`) and upload
staging (`audio/incoming/…`) shared the public bucket with images and sitemaps, so anyone who learned a key could fetch
an original through the public domain (risk first flagged in `docs/claude/run-report-risk-areas-2026-11-24.md` §3.1).
Phi decided a **separate private bucket for audio** (PD4, 2026-11-30). In code, audio now goes only through
`IAudioStorage`, which has no public-URL method; this page is the part only Phi can do.

## What the app expects

| Setting (`.env` name → app setting) | Required | Meaning |
|---|---|---|
| `R2_AUDIO_BUCKET_NAME` → `CloudflareR2:AudioBucketName` | outside Development/Testing, yes | The private bucket. Must differ from `R2_BUCKET_NAME` |
| `R2_AUDIO_ACCESS_KEY_ID` → `CloudflareR2:AudioAccessKeyId` | optional (recommended) | A token scoped to the audio bucket only (PB2) |
| `R2_AUDIO_SECRET_ACCESS_KEY` → `CloudflareR2:AudioSecretAccessKey` | with the key id | Set both or neither; half a token refuses to start |

Behaviour (`AudioStorageRegistration`):

- **R2 configured, audio bucket set (and different from the public bucket):** audio uses the private bucket.
- **Development or Testing, audio bucket empty:** audio stays in the public bucket, with one Warning at first use:
  `Audio is stored in the public bucket; set CloudflareR2:AudioBucketName` (PB1). Local work keeps going.
- **Any other environment (Staging, Production, …), audio bucket empty or equal to the public bucket:** the API
  **refuses to start** with a message naming `CloudflareR2:AudioBucketName` and this page (PD20).
- **No token pair:** the primary token (`R2_ACCESS_KEY_ID` / `R2_SECRET_ACCESS_KEY`) is used for the audio bucket, so
  it must then have access to both buckets.
- Any `audio/` key that still reaches the public bucket logs `Audio key on the public bucket (audio/original/)`
  (prefix only), except under the Development fallback.

## Status (2026-11-30, D13, through the Cloudflare MCP)

| Bucket | Use | Location | Custom domain | r2.dev | CORS | Token |
|---|---|---|---|---|---|---|
| `synthcrate-prod-audio` | production audio | EEUR, Standard | none | disabled | none yet: pending the production domain | not created |
| `synthcrate-dev-audio` | local development audio | EEUR, Standard | none | disabled | `PUT` from `http://localhost:5099`, header `Content-Type`, max age 3600 | not created (PD26: the dev key below) |
| `synthcrate-dev-public` | local development public bucket (dev images; D14, PD25) | EEUR, Standard | none | **enabled** (dev images only) | `GET`, `PUT`, `HEAD` from `http://localhost:5099`, header `Content-Type`, max age 3600 | not created (PD26: the dev key below) |

Steps 1–3 below are done for the two audio buckets (production CORS excepted). The MCP connection could not create API
tokens (it lacks the Account API Tokens Write scope), so step 4 is still Phi's. There is **no `synthcrate-prod-private`**:
the runbook text naming it came from the template project by name substitution (see the note in
`docs/infra/secrets-rotation-runbook.md`). The dev public bucket `synthcrate-dev-public` exists since D14 (PD25) and the
local `.env` points `R2_BUCKET_NAME` and `R2_PUBLIC_URL` at it; local uploads still fail at presign until Phi's dev key
and the account id are in `.env` (PD26). There is no SynthCrate **production** public bucket yet: that waits for the
production domain (a custom domain, never r2.dev, serves production images).

## Steps for Phi (Cloudflare dashboard)

1. **Create the bucket** in the same account as the public bucket: R2 → Create bucket. A name like
   `synthcrate-prod-audio` (done, PD22; names follow the account's `<project>-<env>-<qualifier>` pattern and are not
   secret). Default storage class, location hint EEUR like the account's other buckets.
2. **Keep it private.** Bucket → Settings:
   - **Custom Domains: none.** Don't connect a domain.
   - **Public Development URL (r2.dev): Disabled** (the default; leave it).
   R2 presigned URLs work only on the S3 API endpoint (`<account>.r2.cloudflarestorage.com`), never on a custom
   domain, so presigned access keeps working with no public address at all.
3. **CORS policy** (Settings → CORS policy). Browsers upload straight to the bucket through a presigned PUT, so the
   app's origins must be allowed:

   ```json
   [
     {
       "AllowedOrigins": ["https://<app origin>", "http://localhost:5099"],
       "AllowedMethods": ["PUT"],
       "AllowedHeaders": ["Content-Type"],
       "MaxAgeSeconds": 3600
     }
   ]
   ```

   `PUT` with `Content-Type` is all the upload flow needs (the client sends `application/octet-stream`). Don't add
   `GET` or `HEAD`: no browser reads audio from this bucket (the AI-detection vendor fetches a presigned GET
   server-to-server, which CORS doesn't affect). Add the dev origin only to a dev bucket.
   Production stays without CORS until the production domain is decided; the dev bucket has the dev origin only.
   Check it with `bash tools/deploy-checks/check-r2-cors.sh <account-id> <audio-bucket> <origin>` (a preflight; no
   keys, prints neither id nor bucket).
4. **API token** (R2 → Manage R2 API Tokens → Create API token): permission **Object Read & Write**, **Apply to
   specific buckets only** → the audio bucket. Copy the Access Key ID and Secret Access Key once. **Not done yet:**
   for local development, **one** token with Object Read & Write on both `synthcrate-dev-public` and
   `synthcrate-dev-audio`, put in the primary `R2_ACCESS_KEY_ID` / `R2_SECRET_ACCESS_KEY` with `R2_ACCOUNT_ID`, while
   the audio key pair stays empty so audio uses the primary key (PD26, PB2); and one for `synthcrate-prod-audio` at the first
   deployment (into that environment's secret store; GitHub secret names `R2_AUDIO_ACCESS_KEY_ID` /
   `R2_AUDIO_SECRET_ACCESS_KEY`, which `docs/infra/cd.yml.inherited` passes through since PD23).
5. **Set the three variables** where the environment reads its secrets (Vault or the deployment's secret store;
   locally `.env`, which is untracked): `R2_AUDIO_BUCKET_NAME`, `R2_AUDIO_ACCESS_KEY_ID`, `R2_AUDIO_SECRET_ACCESS_KEY`.
   `start.sh` and `docker-compose.yml` already pass them through as `CloudflareR2__Audio*`.
6. **Backups:** nothing to do beyond the existing backup bucket and its token. `R2ExportJob` copies the audio bucket
   into the backup bucket under `audio-bucket/<key>` (PB3), reading with the audio token and writing with the backup
   token. The backup token stays scoped to the backup bucket only.
7. **Restart the API** and look for the absence of the PB1 Warning.

## Local development

- Without `R2_AUDIO_BUCKET_NAME`, local uploads keep working in the public dev bucket (PB1 Warning).
- **Uploads made before you set it stay in the public dev bucket.** Once it's set, the app reads originals only from
  the audio bucket, so those earlier test tracks' originals become unreadable (hashing, AI detection). That's dev
  data: re-upload, or copy the `audio/` objects across by hand if you want them. Nothing was ever deployed, so no
  production data needs moving.
- To work against a private bucket locally, create a separate **dev** audio bucket with the dev origin in its CORS
  policy; never point a local run at the production bucket.
- **The dev buckets (D13, D14):** `synthcrate-dev-public` is the dev public bucket (`R2_BUCKET_NAME`; its r2.dev
  address goes in `R2_PUBLIC_URL`, dev images only) and `synthcrate-dev-audio` is the dev audio bucket
  (`R2_AUDIO_BUCKET_NAME`). One key with Object Read & Write on both buckets is enough: put it in `R2_ACCESS_KEY_ID` /
  `R2_SECRET_ACCESS_KEY` with `R2_ACCOUNT_ID`, and leave `R2_AUDIO_ACCESS_KEY_ID` / `R2_AUDIO_SECRET_ACCESS_KEY` empty
  so the audio bucket uses that key (PD26, PB2).

## Not covered here

- Signed, time-limited **streaming** URLs for renditions and previews: that belongs to the audio worker (F12).
- Per-object encryption keys: R2 encrypts every object at rest by default; not needed.
