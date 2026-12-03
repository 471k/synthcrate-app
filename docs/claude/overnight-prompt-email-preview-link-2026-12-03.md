# Overnight prompt: signed links for email previews (D32, 2026-12-03)

**Requester:** Phi · **Origin:** form sheet `2026-12-03d`, submission `j1gwlckxohr3wfiffdsy`, 22:39: PD49 (a) short-lived
signed link; follows PD48 (a) and D21 (`code-report-csp-enforcement-prep-2026-12-03.md` §3). Facts read by Desktop from
`main` at `de4558d`, 2026-12-03 ~22:40. · **Mode:** fully autonomous, no user present. Never stop to ask. A STOP skips
that phase and anything depending on it: record why and continue.
**Run order:** any time; independent of D31 (different files). If D31 has merged or is on a local branch, branch from
`main` as it is and record it.
**GitHub:** **local only.** PD49 is a design decision, not a GitHub go-ahead. Never write a closing keyword followed by
`#<number>`. This change adds an anonymous endpoint, so Phi reviews it before it reaches GitHub.

---

## 0. Before anything
`git status --short` empty; `git fetch --prune origin`; `main` = `origin/main` = `de4558d` (or a later merge named in
`handoff-2026-11-30.md`; record it); no open PRs. `git checkout -b feat/email-preview-link-2026-12-03` from up-to-date
`main`. Baseline suite (build, unit, integration, format, `tsc -b`, lint, Vitest, Playwright, and `pnpm test:csp`).
Red → STOP. Run report `docs/claude/run-report-email-preview-link-2026-12-03.md`.

## 1. Facts (from `de4558d`)

| # | Fact | Where |
|---|---|---|
| F1 | `GET /api/v1/notifications/{id}/preview` (`ListenerAndAbove`) → `GetNotificationPreviewQuery`: the row must be visible to the caller through `NotificationReadRule.VisibleAsync(db, currentUser)` and be an email; otherwise 404. Response headers: `Content-Security-Policy` = `PreviewContentSecurityPolicy` (`default-src 'none'; style-src 'unsafe-inline'; img-src https: data:; base-uri 'none'; form-action 'none'; frame-ancestors 'self'`), `nosniff`, `no-store`. Tests in `NotificationPreviewTests.cs`. | `API/Endpoints/NotificationEndpoints.cs`; `Application/Notifications/Queries/GetNotificationPreviewQuery.cs` |
| F2 | The modal still renders `iframe srcDoc={log.body}` (sandboxed): an `<iframe src>` can't send the app's `Authorization: Bearer` header, so the endpoint would answer 401 inside it. | `features/notifications/components/NotificationDetailModal.tsx` |
| F3 | Pattern to copy: play tokens are HMAC-SHA256 over a `|`-joined payload, base64url, expiry checked on verify (`PlayTokens.Issue/Verify`), key from options as base64 (`PlayOptions.TokenKey`), single use through Redis `SET NX` with the TTL (`RedisPlayTokenReplayStore`). Never in memory (CLAUDE.md "Never"). | `Application/Plays/PlayCrypto.cs`; `Application/Plays/PlayCommands.cs:20-26`; `Infrastructure/Services/PlayServices.cs:52-56` |
| F4 | API request logging: `UseSerilogRequestLogging` with `RequestLoggingEnrichment` (request_id, user_id). nginx `location /api/` proxies with the default access log (which records the request line, query string included). | `API/Program.cs:248-249`; `frontend/nginx.conf.template:75-83` |
| F5 | AllowAnonymous Exceptions table: `docs/claude/architecture.md` §"AllowAnonymous Exceptions" (Endpoint · Why anonymous · Mitigation). | as listed |

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD49 | Short-lived signed link; GET accepts it instead of the header; AllowAnonymous row; nginx logs that path without its query string | Phi (form, 2026-12-03 22:39) | all |
| EP1 | `POST /api/v1/notifications/{id}/preview-link` (`ListenerAndAbove`) → `CreateNotificationPreviewLinkCommand`: same visibility as F1 (404 otherwise); returns `{ url, expiresAt }` with `url` = `/api/v1/notifications/{id}/preview?t={token}`. Validator on the id. Rate limit: an existing per-user policy if one fits (record which), else a new `preview-link` policy, 60/hour per user. | Desktop spec (D32) | P1 |
| EP2 | Token: `NotificationPreviewTokens` (copy of `PlayTokens`' shape) over `{notificationId, userId, issuedAt, tokenId}`, TTL **60 s**, key `NotificationPreview:LinkKey` (base64 ≥ 32 bytes) from environment/Vault, never in source. Missing key: POST returns 503 "Email previews aren't available right now." and the modal falls back (EP5). Local: `.env.example` gets an empty `NOTIFICATION_PREVIEW_LINK_KEY=` placeholder mapped in compose; the run skill's `start.sh` generates a random value for a new `.env` (like `JWT_SECRET_KEY`). Tests get a fixed test key in test configuration. | Desktop spec (D32) | P1 |
| EP3 | GET accepts **either** the Bearer header (today's rule, unchanged) **or** a valid `t`: signature and expiry valid, `notificationId` equals the route id, and single use through Redis `SET NX` (`notifications:preview:{tokenId:N}`, TTL 60 s). With a token, the read is for the token's user: the row must still be an email and must still exist (no other check; visibility was checked at issue, 60 s earlier). Invalid, expired, reused or mismatched token, and no header → **401** with no body detail. The endpoint becomes `AllowAnonymous` at the routing level with the authorization decision inside the handler path; record the AllowAnonymous row (EP6). | Desktop spec (D32) | P1 |
| EP4 | Extra response header on the preview: `Referrer-Policy: no-referrer` (remote images in emails must not receive the URL with its token). Keep F1's headers. | Desktop spec (D32) | P1 |
| EP5 | Modal: on open, call the POST, then `<iframe src={url} sandbox="" title="Email preview">` (no `allow-scripts`, no `allow-same-origin`). On 503 or network error: keep today's `srcDoc` rendering and show a one-line note "Showing a simplified preview." On 404: the existing "not found" state. A new link per open; never cached by RTK Query (`keepUnusedDataFor: 0` or a mutation). | Desktop spec (D32) | P2 |
| EP6 | nginx: an exact-pattern location `location ~ ^/api/v1/notifications/[0-9a-fA-F-]+/preview$` with the same proxy settings as `/api/` and `access_log` using a log format that records `$uri` (no `$args`/`$request_uri`); define that format once at `http` level in the template if the image's config allows, else `access_log off` for that location and record why. Same check for any API-side request log: confirm Serilog's request log records the path without the query string (prove it in a test or a captured log line); if it doesn't, strip `t` before logging. | Desktop spec (D32) | P3 |

## 3. Do not touch
`NotificationReadRule`; the Bearer-header path of the GET (must behave exactly as today); `PreviewContentSecurityPolicy`
(add only EP4's header); the app's nginx CSP (still report-only); email templates; other notification endpoints;
`main` directly, pushes, PRs; `chore/extraction`, `c2508a9`; CD; dormant modules.

## 4. Constraints
No new packages. MediatR + FluentValidation on both endpoints; no logic in endpoints. 404 (never 403) for another
user's notification on the POST. Never log the token, the URL with its token, emails or names; Serilog structured logs
only. No secrets in source, tests, fixtures or docs (test key generated in the test host). Redis for single use. RTK
Query for the POST; no `useEffect` for data fetching (the POST runs from the modal's open handler). TypeScript strict,
no `any`. Tests with every change.

---

## P1. API (EP1–EP4)
Build EP1–EP4. **Integration tests:**
- POST: owner 200 with a URL; another user 404; non-email row 404; unauthenticated 401; missing key 503; rate limit.
- GET with token: 200 with all F1 headers plus `Referrer-Policy: no-referrer`; same token again 401; expired (clock
  advanced past 60 s) 401; token for another notification id 401; tampered signature 401; no header and no token 401.
- GET with the Bearer header: unchanged (existing `NotificationPreviewTests` pass as they are, except the old "401
  signed out" case, which becomes "401 without a header or valid token").
- No log line contains `t=` or the token (capture logs in the test host).
**Unit:** token issue/verify (signature, expiry, clock skew bound, malformed input).
**Commit:** `feat(notifications): single-use signed links for email previews (PD49)`.

## P2. Modal (EP5)
Mutation in the notifications API slice; modal flow per EP5. **Vitest:** loading state while the link is fetched;
iframe `src` set to the returned URL with an empty `sandbox`; fallback to `srcDoc` with the note on 503 and on network
error; 404 state; a fresh POST on each open. **Playwright:** open an email in Notifications: the frame loads the
preview URL (mock the API) and the page shows no CSP violation under `pnpm test:csp` (add the flow to that suite).
**Help:** no Help change (the preview looks the same); state it. **Commit:** `feat(notifications): load email previews through a signed link`.

## P3. Logging (EP6)
nginx location and log format per EP6; update `scripts/__tests__/nginxCsp.test.ts` (or a sibling guard test) to assert
the location exists and its log format has no `$args` / `$request_uri`; `nginx -t` in the image as in D20. Serilog check
per EP6. **Commit:** `fix(infra): keep preview link tokens out of access logs`.

## P4. Records
`architecture.md`: AllowAnonymous Exceptions row: `GET /api/v1/notifications/{id}/preview?t=` · "An iframe can't send
the Bearer header" · "HMAC-signed single-use token (60 s, bound to user and notification, Redis SET NX), 401 otherwise;
own narrow CSP; no-referrer; token kept out of nginx and API logs; issue endpoint is ListenerAndAbove with a rate
limit". Decisions Log: PD48 note "modal switched in D32", PD49, EP1–EP6, Code's own. `docs/infra/content-security-policy.md`:
tick PD49 in the enforcement checklist. `docs/claude/backend.md` or `seo.md`-style note if the project documents token
patterns there (check). Copy this prompt to `docs/claude/overnight-prompt-email-preview-link-2026-12-03.md`.
**Commit:** `docs(claude): record PD49 and the preview link exception`.

**Benchmark:** presigned, short-lived URLs are the standard way to hand a browser a capability it can't authenticate
for with headers (S3/R2 presigned URLs, which this app already uses for uploads); single use and no-referrer limit
leakage.

## Close
Self-check: clean build; all suites (incl. `pnpm test:csp`) green; format; `tsc -b`; lint; no token in logs; no drift
into §3. `claude-shared\handoffs\code-report-email-preview-link-2026-12-03.md` (README row verbatim; "waiting for
Phi's go-ahead"), handoff refresh, log lines.
