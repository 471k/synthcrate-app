# Overnight master prompt: Content Security Policy, report-only (PD32, D20, 2026-12-01)

**Requester:** Phi · **Origin:** decision PD32 (form, 2026-12-01 12:13: "Spec a CSP, report-only first"), from D16's
finding "no content CSP" (`claude-shared\handoffs\code-report-creator-profile-editor-2026-12-01.md` §4). Facts read by
Desktop from branch `feat/creator-profile-editor` at `6ac0f01` on 2026-12-01 around 12:40. · **Mode:** fully
autonomous, no user present. Never stop to ask. A STOP skips that phase and anything depending on it; record why and
continue.
**Assumed (decided, don't reopen):** the nginx crawler shell is interim (F11); framing rules from risk-areas P6.6 (only
`/embed/track|release` may be framed).
**Run order:** independent of D18/D19 (it touches nginx, the Dockerfile, k8s env and one API endpoint). If D18 has
merged, include `react-easy-crop`'s style injection in the sweep (P3).
**GitHub (README rule 10):** branch + PR, merged only on green required checks, and **only if Phi has given the
go-ahead for this run**. Without it: commit locally, don't push, and record "waiting for Phi's go-ahead". No direct
push to `main`, no force-push, no `--admin`. Never write a closing keyword followed by `#<number>`.

**Purpose.** The SPA sends only `frame-ancestors`; any injected script or style would run unchallenged. This run adds
the target policy as **`Content-Security-Policy-Report-Only`** on every SPA response, a small anonymous endpoint that
logs violation reports without personal data, and a local sweep that lists every violation the current app produces.
Nothing is blocked yet; enforcement is a later run once reports from real traffic are clean.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git status --short                                           # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main  # equal: the newest merge named in
                                                             # claude-shared\handoffs\handoff-2026-11-30.md
gh pr list --state open --json number                        # [] (or another D-run's PR: record it)
```
A dirty tree gets `chore: checkpoint before csp-report-only` (never a stash).

### 0.2 Git
`git checkout main && git pull --ff-only && git checkout -b feat/csp-report-only` (resume if it exists).

### 0.3 Baseline
Build, unit, integration (Docker), `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both projects
(`PLAYWRIGHT_PORT=5098`). Red → record and STOP the run.

### 0.4 Run report
`docs/claude/run-report-csp-report-only-2026-12-01.md`: checklist P1–P5 + Close.

---

## 1. Facts (from `6ac0f01`; re-read on `main` before editing)

| # | Fact | Where |
|---|---|---|
| F1 | nginx serves the SPA. `location /` and the public-page location (`~ ^/(artist\|track\|release\|genre\|charts)/[^/]+/?$`) send `Content-Security-Policy "frame-ancestors 'none'"`, `X-Frame-Options DENY`, `nosniff`, `Referrer-Policy`, `Permissions-Policy` (the first only). `/assets/` sends cache and `nosniff`. The embed location sends `frame-ancestors *`. Each location repeats its own `add_header` set (no server-level inheritance). | `frontend/nginx.conf.template:40-60, 120-145, 178-215` |
| F2 | Template variables are filled by `envsubst` at container start; defaults in `frontend/Dockerfile` (`BACKEND_HOST`, `BACKEND_PORT`, `IS_STAGING`); staging overrides in `k8s/overlays/staging/frontend-staging-env-patch.yaml`; base in `k8s/base/frontend-deployment.yaml`; local in `docker-compose.yml`. | as listed |
| F3 | A Vitest guard reads the template and checks each location's framing headers. | `frontend/scripts/__tests__/nginxFraming.test.ts` |
| F4 | Third parties loaded by the SPA: Google Identity Services `<script src="https://accounts.google.com/gsi/client">` and Apple Sign In `<script src="https://appleid.cdn-apple.com/appleauth/static/jsapi/appleid/1/en_US/appleid.auth.js">` (index.html); OpenStreetMap tiles `https://{s}.tile.openstreetmap.org` (admin Live Traffic map, Leaflet); Stripe billing links (dormant, navigation only). Fonts are self-hosted (`/fonts/*.woff2`). | `frontend/index.html:37-52`, `features/platform/components/LiveTrafficPage.tsx:69-70` |
| F5 | The browser talks to storage directly: images load from the public image address (`CloudflareR2:PublicUrl`, an `r2.dev` address in dev, a custom domain later) and uploads `PUT` to presigned URLs on the R2 S3 endpoint (`https://<account>.r2.cloudflarestorage.com`). The API and SignalR are same-origin (`/api/`, `/hubs/`). | `Infrastructure/Services/R2Service.cs`, `nginx.conf.template` (`/api/`, `/hubs/`) |
| F6 | `NotificationDetailModal` renders email bodies in a sandboxed `<iframe srcDoc>`; a `srcdoc` document inherits the page's CSP, so inline styles in email templates will show up in reports. | `features/notifications/components/NotificationDetailModal.tsx:57-70` |
| F7 | Anonymous endpoints are listed with their mitigation in `architecture.md` "AllowAnonymous Exceptions". The anonymous report form uses the Redis rate-limit policy `report-create`. | `docs/claude/architecture.md`, `API/Extensions/RateLimitingExtensions.cs:74` |
| F8 | The Vite dev server (used by Playwright) doesn't run nginx, so no current test sees nginx headers in a browser. | `frontend/playwright.config.*` |

---

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD32 | A CSP shipped report-only first, enforced in a later run once reports are clean | Phi (form, 2026-12-01 12:13) | all |
| CSP1 | **The report-only header carries the target (strict) policy**, not a loosened one: that's how the reports show exactly what enforcement would break. | Desktop spec | P1 |
| CSP2 | **Target policy** (one line in nginx; `${…}` from envsubst): `default-src 'self'; script-src 'self' https://accounts.google.com/gsi/client https://appleid.cdn-apple.com; style-src 'self' https://accounts.google.com/gsi/style; img-src 'self' data: blob: ${CSP_IMAGE_ORIGINS} https://*.tile.openstreetmap.org; font-src 'self'; connect-src 'self' ${CSP_UPLOAD_ORIGINS} https://accounts.google.com/gsi/; frame-src https://accounts.google.com/gsi/ https://appleid.apple.com; media-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self' https://appleid.apple.com; report-uri /api/v1/csp-reports; report-to csp` | Desktop spec | P1 |
| CSP3 | **Keep the enforced `Content-Security-Policy "frame-ancestors 'none'"`** header next to the new report-only one: browsers ignore `frame-ancestors` in a report-only policy, so framing protection must stay enforced. | Desktop spec | P1 |
| CSP4 | **Env defaults:** `CSP_IMAGE_ORIGINS` and `CSP_UPLOAD_ORIGINS`, defaulting to empty in the Dockerfile; local compose sets the dev r2.dev address and `https://*.r2.cloudflarestorage.com` (a wildcard, so no account id appears in any header or file); staging/production overlays get placeholders with a comment ("set to the public image domain") because the production domain isn't decided. | Desktop spec | P1 |
| CSP5 | **Report endpoint** `POST /api/v1/csp-reports`, anonymous, accepts `application/csp-report` (legacy `report-uri`) and `application/reports+json` (Reporting API, via `Reporting-Endpoints: csp="/api/v1/csp-reports"`). Body capped at 16 KB; Redis rate limit per client (reuse the `report-create` mechanism with its own policy `csp-report`, e.g. 60/hour); answers 204. It **stores nothing** and logs one structured line per report with only: effective directive, blocked origin (scheme + host, or the keyword `inline`/`eval`/`data`/`blob`), document path without query string or fragment, disposition. No IP, user agent, full URL, sample or line numbers. | Desktop spec | P2 |
| CSP6 | **No policy on API-rendered pages in this run** (embed HTML, crawler shell): noted for the enforcement run. | Desktop spec | — |

**Open (flag, never guess):** enforcement date and the production image domain (depends on the domain decision);
whether to add a dashboard of violation counts (not built: logs only).

---

## 3. Do not touch

| What | Why |
|---|---|
| Framing rules and the embed location's headers | CSP3; risk-areas P6.6 stays as is. |
| The crawler shell / SEO rendering approach | F11, a separate decision. |
| Application behaviour (no code changes to make reports go away) | This run only measures; fixes come with enforcement. |
| `.env`, tokens, Cloudflare, real production values | CSP4 placeholders only. |
| `main` directly, force-push, `chore/extraction`, commit `c2508a9` | README rule 10; public repo. |
| CD (stays disabled even though k8s files change); Billing and Subscriptions, PromoCodes, Referrals, payment plumbing | Standing rules. |

## 4. Constraints (restated)
No new npm or NuGet packages. RTK Query / no `useEffect` for data fetching (no frontend data change expected).
TypeScript strict, no `any`; explicit C# types. MediatR + FluentValidation: the endpoint only reads the capped raw body
and sends a command; a validator checks the size and content type. Every endpoint `.RequireAuthorization` except the new
anonymous one, which gets an AllowAnonymous Exceptions row with its mitigation. Never log PII, IPs, full URLs or
secrets; Serilog structured logs only. Tests ship with every change; build and test after each phase.

---

## P1. Headers in nginx (CSP1–CSP4)

1. In `location /` and the public-page location, add:
   - `add_header Content-Security-Policy-Report-Only "<CSP2 policy>" always;`
   - `add_header Reporting-Endpoints 'csp="/api/v1/csp-reports"' always;`
   and keep the existing `Content-Security-Policy "frame-ancestors 'none'"` (CSP3). Don't add the report-only policy to
   `/embed/…`, `/assets/`, `/api/`, `/hubs/`, `/hangfire`, robots or sitemaps.
2. `frontend/Dockerfile`: `CSP_IMAGE_ORIGINS=""` and `CSP_UPLOAD_ORIGINS=""` in the `ENV` defaults, and add both to the
   envsubst variable list if the entrypoint restricts it.
3. `docker-compose.yml` (frontend service): the dev values (CSP4). `k8s/base/frontend-deployment.yaml` and the staging
   patch: the two variables with placeholder values and a comment.
4. Extend `nginxFraming.test.ts` (or add `nginxCsp.test.ts`): both SPA locations carry the report-only header with
   every directive of CSP2 and the `Reporting-Endpoints` header, still carry the enforced `frame-ancestors 'none'`, and
   the embed/assets locations don't carry the report-only header.

**Help:** no Help change (no user-visible change).
**Benchmark:** report-only rollout before enforcement is the standard way to introduce a CSP without breaking a live
site; B2B back-office standard for security headers.

## P2. Report endpoint (CSP5)

1. `Application/Security/CspReports/` (feature folder): `RecordCspReportCommand(string ContentType, string Body)`,
   validator (content type is one of the two; body ≤ 16 KB and non-empty), handler that parses either shape with
   `System.Text.Json` (both a single `csp-report` object and an array of Reporting API reports), reduces fields per
   CSP5 and logs `CSP violation {Directive} {BlockedOrigin} {DocumentPath} {Disposition}` at Information. Malformed
   JSON → 400, nothing logged beyond a Debug line.
2. Endpoint in a small `SecurityEndpoints.cs` (or the closest existing file): `MapPost("/api/v1/csp-reports")`,
   `.AllowAnonymous().RequireRateLimiting("csp-report")`, request size limit 16 KB (`RequestSizeLimit` or reading at
   most 16 KB), returns 204.
3. Rate limit `csp-report` next to `report-create`, configurable.
4. `architecture.md` AllowAnonymous Exceptions: a row for `/api/v1/csp-reports` with the mitigation (rate limit, size
   cap, nothing stored, reduced fields only, no PII).

**Tests:** unit for the reducer (blocked URL → origin; `inline`/`eval` keywords; document URL → path without query;
both payload shapes; oversized and malformed bodies); integration: 204 for each shape, 400 malformed, 413/400 over 16
KB, 429 past the limit, the log line contains no IP or query string (assert on the captured log event's properties).

**Help:** no Help change.
**Benchmark:** as P1.

## P3. Local violation sweep

1. Build the production frontend and run the stack with `docker compose up` (nginx in front, API behind). Using a
   short Playwright script pointed at the nginx port (a separate project or a one-off script under `frontend/e2e/csp/`,
   not part of the default runs), visit: home, `/discover`, a chart, a track, a release, a creator page, sign-in (with
   the Google and Apple buttons rendered), the creator catalog and track page, the profile editor (and the crop dialog
   if D18 merged), notifications with an email body open, the admin Live Traffic map, and the admin moderation queue.
2. Collect the API's `CSP violation` log lines during the sweep. Record each unique `(directive, blocked origin,
   page)` in the run report with the likely cause and the fix the enforcement run would need (allow the origin, move
   an inline style to a class, use a nonce/hash, set `disableAutomaticStylesInjection` on `react-easy-crop` and import
   its CSS, etc.). **Don't change the app or loosen the policy in this run.**
3. If the sweep can't run (Docker, ports), record why and list the expected violations from reading the code instead.

**Help:** no Help change.
**Benchmark:** n/a.

## P4. Docs
- `docs/infra/` (the security or deployment doc that lists headers, or a new `docs/infra/content-security-policy.md`):
  the policy, why it's report-only, the two env variables, how to read the log lines, and the steps to enforce later
  (switch the header name, resolve the sweep's list, add `upgrade-insecure-requests`, consider CSP for API-rendered
  pages).
- Decisions Log rows: PD32 ("Phi (decision form, 2026-12-01 12:13)"), CSP1–CSP6 ("Desktop spec, D20; built by Claude
  Code"). Feature Module Map: the CSP report endpoint. Copy this prompt to
  `docs/claude/overnight-prompt-csp-report-only-2026-12-01.md`.

## P5. Enforcement run, specified (not built)
Write in the run report, as a ready list for a later Desktop prompt: every change the sweep showed is needed, the final
policy, and the test that will prove enforcement doesn't break sign-in, uploads, the map and email previews.

---

## 5. Do not build blind (specified, not built)
- Enforcing the policy (a later run, after real-traffic reports are clean).
- Nonces or hashes for inline scripts/styles (decided in the enforcement run from the sweep's list).
- CSP for API-rendered HTML (embed, crawler shell).
- A violations dashboard or storage.

## 6. Close
1. Self-check:
   - [ ] Build, unit, integration, `dotnet format --verify-no-changes`, `tsc -b`, lint, Vitest, Playwright both
         projects: all green.
   - [ ] The enforced `frame-ancestors 'none'` and `X-Frame-Options DENY` are still on every SPA location (test).
   - [ ] No account id, key or production value in any committed file (`git grep -n "r2.cloudflarestorage.com"` shows
         only the wildcard).
   - [ ] The new anonymous endpoint has its AllowAnonymous Exceptions row, a validator, a rate limit and a size cap.
   - [ ] No IP, user agent or query string in the CSP log line (test).
   - [ ] Help: "no Help change" recorded for every phase (no user-visible change).
2. Commits (scope = feature folder), for example:
   - `feat(security): send the target content security policy as report-only`
   - `feat(security): log CSP violation reports without personal data`
   - `docs(security): record the report-only CSP and the local violation sweep`
3. Run report `docs/claude/run-report-csp-report-only-2026-12-01.md` (with the sweep's list and the P5 enforcement
   plan).
4. GitHub per the header.
5. Refresh `claude-shared\handoffs\handoff-2026-11-30.md` (new block, real time); append `claude-shared\log.md`; write
   `claude-shared\handoffs\code-report-csp-report-only-2026-12-01.md` with a README row for Desktop; give Phi a short
   report to paste to Desktop.
