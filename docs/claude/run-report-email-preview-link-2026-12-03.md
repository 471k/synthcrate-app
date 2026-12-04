# Run report: signed links for email previews (D32, 2026-12-03)

Prompt: `docs/claude/overnight-prompt-email-preview-link-2026-12-03.md` (Desktop's D32; PD49, EP1–EP6). Run by Claude
Code on 2026-12-04, from about 00:12 to 00:45 (Europe/Paris), second of D31 → D32 → D33.
**GitHub: local only.** Branch `feat/email-preview-link-2026-12-03`, with no push, PR or merge. **Waiting for Phi's
go-ahead.** This change adds an anonymous endpoint, so Phi reviews it before it reaches GitHub.

## 0. Live state and baseline

- The tree was clean. `main` = `origin/main` = **`de4558d`** after `git fetch --prune`, and there were no open PRs.
- D31 is on its local branch `feat/provenance-v2-2026-12-03` (head `eb22ce9`), not merged. D32 branched from `main`
  as it is, as the prompt allows.
- Baseline on `de4558d`: D31's full baseline at 23:03 ran on this same commit, and `main` hadn't moved, so it stands:
  - build: 0 warnings
  - unit 1992, integration 454
  - Vitest 1602, Playwright 230
  - `tsc -b` clean, lint 0 errors / 7 warnings
- `pnpm test:csp` was run fresh on `de4558d`: 13 passed.

## Checklist

| Phase | What | Commit | State |
|---|---|---|---|
| P1 | EP1–EP4: POST preview-link, `NotificationPreviewTokens`, GET accepts a link, `Referrer-Policy` | `eb1facd` | done |
| P2 | EP5: modal and bell load the preview through the link; fallback; 404 state; CSP suite flow | `33b4693` | done (D32-C1, D32-C2) |
| P3 | EP6: nginx preview location and log format; guard test; `nginx -t`; live log check | `d1d2a94` | done |
| P4 | Records: AllowAnonymous row, Decisions Log, CSP doc, backend.md, prompt copy | `2be804e` | done |
| Close | Self-check, this report, code report, handoff refresh, log lines | this commit | done |

## What was built

**API**
- `POST /api/v1/notifications/{id}/preview-link`:
  - requires `ListenerAndAbove`, with a new rate-limit policy `preview-link` (60 an hour per user; no existing policy
    fitted);
  - runs `CreateNotificationPreviewLinkCommand`, with the same visibility as the preview (`NotificationReadRule`);
    another user's row, a missing row and a non-email row all answer 404;
  - answers 503 "Email previews aren't available right now." when the key is missing or malformed;
  - returns `{ url: "/api/v1/notifications/{id}/preview?t=…", expiresAt }`.
- `NotificationPreviewTokens` follows `PlayTokens`' shape: HMAC-SHA256 over notification, user, issue time and token
  id, base64url.
  - TTL is 60 s; the issue time may be at most 30 s ahead.
  - Tokens over 512 characters, malformed parts and wrong field counts are refused.
  - The key is `NotificationPreview:LinkKey`: base64, at least 32 bytes, from the environment only.
- `GET /api/v1/notifications/{id}/preview` is `AllowAnonymous` at the routing level. The endpoint filter
  `PreviewAccess` decides:
  - **Signed in:** the `ListenerAndAbove` policy (403 if it fails), then the handler's `NotificationReadRule`.
    Unchanged from before.
  - **Signed out without `t`:** the JWT challenge (401) before anything runs.
  - **Signed out with `t`:** the handler checks the signature, the expiry, that the notification id matches the
    route, and single use (Redis `SET NX`, `notifications:preview:{tokenId:N}`, 60 s). The row must still exist and
    be an email, else 404.
  - A rejected link gets the same bare 401 as no link.
- The preview response adds `Referrer-Policy: no-referrer` and keeps its CSP, `nosniff` and `no-store`.
- `RedisNotificationPreviewReplayStore` handles single use in Redis, never in memory.
- Local setup:
  - `.env.example` has an empty `NOTIFICATION_PREVIEW_LINK_KEY=` placeholder;
  - `docker-compose.yml` maps it to `NotificationPreview__LinkKey`;
  - the run skill's `start.sh` generates a random 32-byte key for a new `.env` and exports it for the host run.

**Frontend**
- The mutation `createNotificationPreviewLink` is fresh on every open and never cached.
- The `useEmailPreview` hook is shared by the Notifications page and the bell. It asks for the link from the open
  handler, never from an effect, and closing drops it.
- `NotificationDetailModal` shows one of four states:
  - **loading:** a status line;
  - **link:** `<iframe src={url} title="Email preview" sandbox="allow-top-navigation-by-user-activation">`, with no
    scripts and no same origin;
  - **fallback:** the old `srcDoc` frame, with "Showing a simplified preview.";
  - **notFound:** "This email is no longer available."
- The app's report-only policy adds `'self'` to `frame-src` (D32-C2).

**nginx**
- `log_format preview_no_query`, defined at `http` level, records `$uri`, with no query and no client address.
- A regex location for the preview path carries the `/api/` proxy settings, that access log, and `error_log … crit`.

## Deviations (flagged)

| ID | What | Why |
|---|---|---|
| D32-C1 | The link frame's sandbox is `allow-top-navigation-by-user-activation`, not the prompt's `""` | It still allows no scripts and no same origin, which was EP5's stated intent. Links in emails (verify, reset password) keep opening on a click, and an existing test pins that |
| D32-C2 | **The app's report-only CSP adds `'self'` to `frame-src`.** §3 had the app's nginx CSP as do-not-touch | An `<iframe src>` is governed by `frame-src` (the old `srcdoc` wasn't). Without it, every preview is a violation, and it would be blocked once the policy is enforced. P2's "no CSP violation under `test:csp`" can't hold otherwise. It's the one narrow change, confirmed by Phi (PD53) |
| D32-C3 | The bell's modal uses the link too | Both the bell and the Notifications page open the same modal |
| D32-C4 | A signed-in request that carries a link uses the header rule and doesn't consume the link. The nginx format leaves out the client address, and the preview's error log keeps only `crit` | CLAUDE.md: no IP in clear. nginx's error-level lines quote the request line with its query (seen in the live check) |
| D32-C5 | No k8s mapping for the key | k8s maps none of the app's signing keys yet, the play keys included |
| — | The baseline reused D31's run on the same commit, plus a fresh `test:csp` | `main` hadn't moved between the two runs |

## Open decisions (for Phi, via Desktop)

1. Confirm D32-C2 (`frame-src 'self'`) or choose another way. Confirmed by Phi (PD53): keep it.
2. A GitHub go-ahead for `feat/email-preview-link-2026-12-03`. D31 and D32 both append to `architecture.md`, so merge
   one and rebase the other.

## Tests (self-check on `2be804e`)

| Suite | Baseline | Now |
|---|---|---|
| Build (Release) | 0 warnings | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean | clean (exit 0) |
| Unit | 1992 | **2015** |
| Integration (native MySQL) | 454 | **478** |
| Vitest | 1602 | **1616** (158 files) |
| Playwright (light + dark) | 230 | **230** |
| `pnpm test:csp` (enforced policy, nginx image) | 13 | **14** |
| `tsc -b` | clean | clean |
| Lint | 0 errors / 7 warnings | the same |

**New tests**
- Unit `NotificationPreviewTokensTests` (23): fresh token, 0/60/61/3600 s, skew 30/31 s, another key, a swapped
  payload, malformed and overlong input, the wrong field count, URL safety, and key decoding.
- Integration `NotificationPreviewLinkTests`:
  - **POST:** owner 200 with a 60 s expiry; another creator, listener or admin 404; non-email and missing rows 404;
    signed out 401; four unusable keys 503 with the message; empty id 422; the policies (rate limit, auth, only the
    GET anonymous).
  - **GET with a link:** 200 with every header, then 401 with an empty body on reuse; expired 401; another
    notification 401; tampered signature, payload or garbage 401; another key 401; key removed after issue 401; row
    deleted after issue 404; no header and no link, or an empty link, 401.
  - **Logs:** every log event captured at the API's production levels (read from `appsettings.json`), with Serilog's
    request log and the real enrichment. No event carries the token, its signature, `?t=` or a query string, and the
    request log records the path.
- `NotificationPreviewTests` (D21's): unchanged except that the 401 case was renamed, plus `Referrer-Policy` and a 403
  for a signed-in caller with no listener role.
- Vitest `EmailPreviewLink.test.tsx` (9): loading; link frame (src, sandbox tokens, no srcdoc); fallback on 503 and
  on a network error; 404; a fresh POST per open; no POST for an SMS; and the state mapping.
- Vitest `nginxPreviewLog.test.ts` (5): the location matches only the preview path; the format has `$uri` and none
  of `$args`, `$query_string`, `$request_uri`, `$request`, `$arg_`, `$remote_addr`, X-Forwarded-For or the referer;
  error log `crit`; proxy parity with `/api/`; no CSP of its own. `nginxCsp.test.ts` pins `frame-src` and keeps the
  report-only policy off the new location.
- `test:csp`:
  - "opening an email notification loads its preview through a signed link, with no violation": one POST, the token
    reaches the preview URL, the frame renders, and nothing is allowlisted;
  - "without a preview link key, the simplified preview shows with its note": the one allowlisted entry, now scoped
    to the fallback.

**`nginx -t`** passes in `nginxinc/nginx-unprivileged:1.27-alpine` after envsubst.

**Live log check:** the image ran with the template, with an unreachable backend to force a 502 and an error line.
- `GET …/preview?t=MARKERTOKEN123` logged `"GET /api/v1/notifications/…/preview HTTP/1.1" 502`, and the marker
  appeared 0 times.
- A control request to another `/api/` path logged its query in the access line and in the error line.

## Help surfaces

No Help change. Help and the user manual don't describe the email preview, and it looks the same. The fallback adds
one line, "Showing a simplified preview.", which is self-explanatory.

## §3 "Do not touch": checked

These are unchanged since `de4558d`: `NotificationReadRule` and `GetNotificationsQuery.cs`; the header path of the GET
(same policy and rule; D21's tests pass); `PreviewContentSecurityPolicy` (only EP4's header was added next to it);
email templates; and the other notification endpoints. The app's nginx CSP is still report-only; its one change is
D32-C2. No pushes, no CD, no dormant module, no new package, no log statement, no secret in source (the test keys are
generated).

## Benchmark

Short-lived presigned URLs are the standard way to hand a browser a capability it can't authenticate for with
headers: S3 and R2 presigned URLs, which this app already uses for uploads. Single use, binding to the user and the
notification, `no-referrer` and query-free logs limit what a leaked URL is worth.

## Known gaps

- The link path depends on Redis (single use). If Redis is down, the GET fails like any other Redis-backed path.
- A link inside an email opens in the app's own tab (top-level navigation on a click), not in a new tab. That's
  today's behaviour, kept on purpose (D32-C1).
- The key isn't wired in k8s (D32-C5).

## Local verify

```bash
git checkout feat/email-preview-link-2026-12-03
dotnet build SynthCrate.slnx -c Release && dotnet format SynthCrate.slnx --verify-no-changes
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter NotificationPreview
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter NotificationPreview
cd frontend && node node_modules/vitest/vitest.mjs run src/features/notifications scripts
node node_modules/@playwright/test/cli.js test --config playwright.csp.config.ts        # Docker, port 18082
docker run --rm -e BACKEND_HOST=127.0.0.1 -e BACKEND_PORT=8080 -e IS_STAGING= -e CSP_IMAGE_ORIGINS= -e CSP_UPLOAD_ORIGINS= \
  -v "$PWD/nginx.conf.template:/etc/nginx/templates/default.conf.template:ro" nginxinc/nginx-unprivileged:1.27-alpine \
  sh -c "/docker-entrypoint.d/20-envsubst-on-templates.sh >/dev/null; nginx -t"
```
