# Content Security Policy (report-only)

Since D20 (PD32, 2026-12-01) the SPA sends its **target** Content-Security-Policy as
`Content-Security-Policy-Report-Only`. Browsers report what the policy would block, and nothing is blocked. This is
the standard way to introduce a CSP on a live site. Enforcement is a later run, once reports from real traffic are
clean.

## Where it is set

`frontend/nginx.conf.template`, in `location /` (every SPA route) and in the public catalog location
(`/artist|track|release|genre|charts/:slug`). Each of those locations sends:

```
Content-Security-Policy: frame-ancestors 'none'                       # enforced (unchanged)
Content-Security-Policy-Report-Only: <the policy below>
```

The enforced `frame-ancestors 'none'` header stays because browsers ignore `frame-ancestors` in a report-only policy,
so clickjacking protection must remain enforced. The embed (`/embed/track|release`, framable anywhere), `/assets/`,
`/api/`, `/hubs/`, `/hangfire`, robots and sitemaps get no report-only policy. API-rendered HTML (the embed card and
the crawler shell) has no CSP yet; that's left for the enforcement run.

## The policy

```
default-src 'self';
script-src 'self' https://accounts.google.com/gsi/client https://appleid.cdn-apple.com;
style-src 'self' https://accounts.google.com/gsi/style;
style-src-elem 'self' 'unsafe-inline' https://accounts.google.com/gsi/style;
img-src 'self' data: blob: ${CSP_IMAGE_ORIGINS} https://*.tile.openstreetmap.org;
font-src 'self';
connect-src 'self' ${CSP_UPLOAD_ORIGINS} https://accounts.google.com/gsi/;
frame-src https://accounts.google.com/gsi/ https://appleid.apple.com;
media-src 'self'; object-src 'none'; base-uri 'self';
form-action 'self' https://appleid.apple.com;
report-uri /api/v1/csp-reports
```

`scripts/__tests__/nginxCsp.test.ts` pins every directive on both locations.

**Inline stylesheets (PD47 (a), D21):** `style-src-elem` allows `<style>` elements, which sonner (no option to turn its
injection off), Google sign-in (`googleidentityservice_button_styles`, which a nonce doesn't cover) and Radix's dialog
scroll lock (react-remove-scroll) inject at runtime. `style-src` keeps no `'unsafe-inline'`, so `style=""` attributes in
markup stay blocked. Never add a hash or nonce to `style-src-elem`: browsers then ignore its `'unsafe-inline'` and the
injected stylesheets are blocked again. The guard test checks both rules.

## The two environment variables

nginx-unprivileged's entrypoint fills these with envsubst at container start. Both default to empty in
`frontend/Dockerfile`.

| Variable | What it holds | Local (`docker-compose.yml`) | Kubernetes |
|---|---|---|---|
| `CSP_IMAGE_ORIGINS` | The public image address (covers, profile photos, headers) | `${R2_PUBLIC_URL}` (the dev bucket's r2.dev address, from `.env`) | Placeholder `""` in base and staging: set it to the public image domain once it is decided |
| `CSP_UPLOAD_ORIGINS` | The host of presigned PUT URLs (R2 S3 endpoint) | `https://*.r2.cloudflarestorage.com` | Same wildcard in base |

The upload origin is a wildcard on purpose, so no account id appears in a header or a committed file. An empty value
only means more report-only reports, never a block.

## The report endpoint

`POST /api/v1/csp-reports` (`SecurityEndpoints`, `Application/Security/CspReports`). It is anonymous, which browsers
require; the AllowAnonymous Exceptions row in `docs/claude/architecture.md` lists the mitigations. It:

- accepts `application/csp-report` (the `report-uri` format) and `application/reports+json` (the Reporting API, kept
  for when `report-to` comes back; see the delivery note);
- caps the body at 16 KB (413 past it), rejects other types with 422 and malformed JSON with 400;
- has the `csp-report` rate limit: 60 per hour per user, else per hashed client address (`RateLimits:csp-report`);
- **stores nothing**, and logs one Information line per violation (at most 20 per request):

```
CSP violation {Directive} {BlockedOrigin} {DocumentPath} {Disposition}
```

`BlockedOrigin` is scheme + host (+ port), or a keyword (`inline`, `eval`, `data`, `blob`, ...). `DocumentPath` is the
path without query or fragment. No IP, user agent, full URL, sample or line number is ever logged.

### Reading the reports

In Loki or the API logs, group `CSP violation` lines by `Directive` + `BlockedOrigin`; `DocumentPath` says where they
happen. One line per (directive, origin) pair is one change for the enforcement run: allow the origin, move the
inline code, or add a nonce or hash.

**Delivery: `report-uri` only (CE4, D21).** With both `report-uri` and `report-to` in a policy, Chromium uses only the
Reporting API (`report-to`), which batches. D20 saw no report in headless Chromium within 75 seconds. D21 checked
headed Chrome 158 against the production build behind nginx (port 18081, one injected `img-src` violation):

| Policy | Report at the endpoint |
|---|---|
| `report-uri` + `report-to`, `Reporting-Endpoints: csp="/api/v1/csp-reports"` | none in 121 s |
| the same with an absolute `Reporting-Endpoints` URL | none in 121 s |
| `report-uri` only | after 2 s |

So `report-to csp` and the `Reporting-Endpoints` header were removed from both locations; every browser now reports
through `report-uri`. To bring the Reporting API back, verify delivery on staging over HTTPS first (a secure,
non-localhost origin may behave differently), then re-add both and update the guard test.

## Steps to enforce (the later run)

1. Resolve the sweep list in `docs/claude/run-report-csp-report-only-2026-12-01.md` (P5) and wait for clean reports
   from real traffic.
2. Rename the header `Content-Security-Policy-Report-Only` to `Content-Security-Policy`, merging in
   `frame-ancestors 'none'`, so there is one enforced header.
3. Add `upgrade-insecure-requests`.
4. Set `CSP_IMAGE_ORIGINS` for every environment.
5. Consider a CSP for API-rendered HTML (embed card, crawler shell).
6. Keep a report-only copy of the next, stricter policy running alongside, to catch regressions.
