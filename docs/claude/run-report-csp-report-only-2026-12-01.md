# Run report: Content Security Policy, report-only (D20, 2026-12-01)

Prompt: `docs/claude/overnight-prompt-csp-report-only-2026-12-01.md` (Desktop's D20, PD32). Run by Claude Code on
2026-12-01, autonomously, last of D18 → D19 → D20. Branch `feat/csp-report-only` from `main` `353edcb`. D18 and D19
are local branches, not on `main`, so the sweep couldn't include covers or the crop dialog. **GitHub: none.** There is
no go-ahead for D18–D20, so this is committed locally, not pushed, with no PR, and **waiting for Phi's go-ahead**.

**Update (D22, 2026-12-01):** with Phi's go-ahead (PD36) this branch merged `main` (D18 and D19; only
`architecture.md` conflicted) and was pushed as PR #41, which is **not merged**: CI's Backend job found two
`CspReportReducerTests` failing on Linux only (see `run-report-merge-d18-d20-2026-12-01.md`, "D20: STOP"). The sweep
above predates covers and the crop dialog.

**Update (D23, 2026-12-02):** Phi decided PD37. `DocumentPath` now trusts a parsed path only from an http/https URL,
and `BlockedOrigin` answers `other` for a relative value that Linux parses as `file://`. Four tests were added
(`run-report-d20-reducer-fix-2026-12-02.md`). PR #41 merges once all 8 checks are green.

**Result:** every SPA response now carries the target CSP as `Content-Security-Policy-Report-Only`, next to the
enforced `frame-ancestors 'none'`. Browsers can post violations to a new anonymous endpoint, which stores nothing and
logs four reduced fields. A local sweep through the real nginx found two violations on every page (sonner's injected
CSS and Zod's `eval` probe) and one on the sign-in page (Google's injected button styles), and showed that headless
Chromium doesn't deliver Reporting API reports. Nothing is blocked.

## Checklist

- [x] 0.1 Live state: tree clean; `main` = `origin/main` = `353edcb`; no open PRs (D18 and D19 are local)
- [x] 0.2 Branch `feat/csp-report-only` from up-to-date `main`
- [x] 0.3 Baseline: the same commit as D18's baseline (green, see that report); not rerun
- [x] P1 Headers in nginx (CSP1–CSP4): `330d452`
- [x] P2 Report endpoint (CSP5): `b8be89f`
- [x] P3 Local violation sweep (below)
- [x] P4 Docs: `docs/infra/content-security-policy.md`, Decisions Log, Module Map, AllowAnonymous row (P2), prompt copy
- [x] P5 Enforcement run, specified (below)
- [x] Close: self-check; handoff, code report, `claude-shared\log.md`

## What was built

**P1.** In `frontend/nginx.conf.template`, `location /` and the public catalog location each gained
`Content-Security-Policy-Report-Only` (the CSP2 policy, with `${CSP_IMAGE_ORIGINS}` and `${CSP_UPLOAD_ORIGINS}`) and
`Reporting-Endpoints: csp="/api/v1/csp-reports"`. The enforced framing headers are unchanged.

- `frontend/Dockerfile` defaults both variables to `""`.
- `docker-compose.yml` sets them for local use (the r2.dev address from `.env`, and the R2 S3 wildcard).
- The k8s base and the staging patch get placeholders with a comment.
- Checked with `nginx -t` in `nginxinc/nginx-unprivileged:1.27-alpine` after its envsubst step.
- New guard test `scripts/__tests__/nginxCsp.test.ts`.

**P2.** `POST /api/v1/csp-reports` lives in `SecurityEndpoints`, with `Application/Security/CspReports`
(`RecordCspReportCommand`, its validator and `CspReportReducer`). It is anonymous, with the new `csp-report` rate limit
(60/hour per user, else per hashed client address). It reads at most 16 KB (413 past it), accepts both formats, and
answers 204. Each violation is logged as
`CSP violation {Directive} {BlockedOrigin} {DocumentPath} {Disposition}`, with at most 20 per request.

## P3. Local violation sweep

**How it ran:**

- The production frontend was built with `vite build`.
- It was served by the same nginx image with the committed template, on port **18081**. Compose's 8081 is
  Windows-reserved on this machine.
- nginx proxied `/api` to the API running on the host (`run-synthcrate-app/start.sh`, this branch's code).
- Image origin: the dev r2.dev address. Upload origin: the wildcard.
- A Playwright script visited:
  - signed out: home, `/discover`, `/charts/top-100`, a track URL and a release URL (no published catalog exists
    locally, so their not-found states), the creator page `/artist/cato-demo`, `/login`, `/register`
  - signed in through the real form as the demo creator: My Tracks, a track page, the profile editor (Edit opened),
    Notifications
  - signed in as the demo admin: Live Traffic (the map), the moderation queue
- Violations were collected two ways: the page's `securitypolicyviolation` events (per page), and the endpoint's log
  lines (end to end).

**Report delivery:** with the committed policy (`report-uri` and `report-to`), headless Chromium sent **no** report
within 75 seconds; with `report-to` present, Chromium ignores `report-uri`. In a diagnostic copy of the template
without `report-to` (in the sweep container only, not committed), every violation reached the endpoint at once and
was logged with the right reduced fields. The full sweep then logged 41 `style-src-elem inline` and 14
`script-src eval` lines. So the endpoint works end to end; Reporting API delivery needs checking in a headed Chrome on
staging (Findings 1).

**Unique violations:**

| Directive | Blocked | Pages | Likely cause | Fix for enforcement |
|---|---|---|---|---|
| `style-src-elem` | `inline` | every page | **sonner** injects its stylesheet as a `<style type="text/css">` at module load (`[data-sonner-toaster]...`) | Import sonner's CSS file (`sonner/dist/styles.css`) and turn off its injection; or a nonce on the injected tag |
| `style-src-elem` | `inline` | every page (from the always-loaded GSI script) | **Google Identity Services** injects `<style id="googleidentityservice_button_styles">` | Follow Google's CSP guidance for GSI: a nonce on the GSI script (the client passes it to its injected styles), or load GSI only on the sign-in and sign-up pages so other pages don't trigger it; `https://accounts.google.com/gsi/style` alone doesn't cover the inline tag |
| `script-src` | `eval` | every page | **Zod 4**'s JIT probe: `try { Function(""); return true } catch { return false }` at load (it checks whether `eval` is allowed, then uses it for faster parsers) | `z.config({ jitless: true })` once at startup; the probe and `new Function` then never run |

**Not seen in the sweep, expected from reading the code:**

| Directive | Blocked | Where | Why | Fix for enforcement |
|---|---|---|---|---|
| `style-src-elem` / `style-src-attr` | `inline` | Notifications, an email opened in the detail modal | `NotificationDetailModal` renders email HTML in a sandboxed `iframe srcDoc`, which inherits the page's CSP; email templates use inline styles. The demo creator had no notification to open | Serve email previews from a separate document with its own relaxed policy (an API route with `default-src 'none'; style-src 'unsafe-inline'; img-src ...`), or render a sanitised text version |
| `style-src-elem` | `inline` | the crop dialog (D18, not on this branch) | react-easy-crop injects its stylesheet | `disableAutomaticStylesInjection` and import `react-easy-crop/react-easy-crop.css` |
| `img-src` | the public image address | covers, profile photos, headers | Allowed when `CSP_IMAGE_ORIGINS` is set; violations wherever it's empty (staging and production today) | Set `CSP_IMAGE_ORIGINS` per environment |
| `connect-src` | the R2 S3 host | uploads (audio, images) | Allowed by the wildcard; not exercised (an upload needs a file and storage) | None, if the wildcard stays |
| `img-src` | `https://*.tile.openstreetmap.org` | admin Live Traffic | Allowed; the map rendered without violations | None |
| `script-src` / `frame-src` | Google, Apple | sign-in | Allowed; the GSI script loaded without a `script-src` violation | None |

Nothing in the sweep required a change to the app or the policy, and none was made (as the prompt requires).

## P5. Enforcement run, specified (not built)

A ready list for a later Desktop prompt:

1. **App changes**:
   - `z.config({ jitless: true })` in `main.tsx`
   - sonner: import its CSS and disable its injected style
   - GSI: load the script only on the auth pages and pass a nonce, or follow Google's nonce flow
   - react-easy-crop: `disableAutomaticStylesInjection` and import its CSS (once D18 is merged)
   - email previews: serve them from an API route with their own narrow policy instead of `srcDoc`
2. **Delivery**:
   - confirm in headed Chrome on staging that Reporting API reports arrive
   - if they don't, drop `report-to` (keep `report-uri`), or make the `Reporting-Endpoints` URL absolute and retest
3. **Environment**: set `CSP_IMAGE_ORIGINS` for staging and production (blocked on the image-domain decision).
4. **Final policy**: the CSP2 policy as an enforced `Content-Security-Policy`, with `frame-ancestors 'none'` merged
   into it, plus `upgrade-insecure-requests`. Nonces only if the GSI step needs them (nginx `sub_filter` or an
   API-served `index.html`, which is a design decision).
5. **Proof**: an e2e project that runs the production build behind nginx (the 18081 setup used here, in CI on a free
   port) with the enforced policy and fails on any `securitypolicyviolation` event. It covers:
   - Google and Apple sign-in buttons rendering
   - an audio upload and an image upload (presigned PUT, mocked storage host on the allowed wildcard)
   - the Live Traffic map tiles
   - opening an email preview
   - the crop dialog
6. **Later**: a CSP for the API-rendered embed card and crawler shell (CSP6).

## Tests

| Suite | Baseline | Final | New |
|---|---|---|---|
| Unit | 1924 | 1949 | 25: the reducer (origins and keywords, paths without query, both shapes, other report types skipped, cleaning and caps, malformed JSON, wrong shapes) and the validator (types, empty, oversized) |
| Integration | 372 | 379 | 7: legacy report 204 with exactly the four log properties and no IP, user agent, query string, sample or email; Reporting API batch 204 with one line per violation; malformed 400; unsupported type 422; over 16 KB 413; route metadata (anonymous, `csp-report`, POST only); 429 past the limit through the real `AddApiRateLimiting` wiring |
| Vitest | 1456 | 1464 | 8: `nginxCsp.test.ts` (every CSP2 directive and `Reporting-Endpoints` on both SPA locations, enforced framing kept, no policy elsewhere, Dockerfile defaults) |
| Playwright (both projects) | 176 | 176 | none (no app change) |

Also: build 0 warnings / 0 errors; `dotnet format --verify-no-changes` clean; `tsc -b` clean; lint 0 errors, 7
warnings (the same 7 as the baseline).

## Self-check (§6)

- [x] All suites green (above).
- [x] The enforced `frame-ancestors 'none'` and `X-Frame-Options DENY` are still on every SPA location (test).
- [x] No account id, key or production value in any committed file. `git grep -n "r2.cloudflarestorage.com"` shows the
      wildcard in the files this run touched; the other hits predate it and are placeholders (`{accountId}`,
      `account`, `acct123`, `${account}`).
- [x] The new anonymous endpoint has its AllowAnonymous Exceptions row, a validator, a rate limit and a size cap.
- [x] No IP, user agent or query string in the CSP log line (integration test on the captured properties).
- [x] Help: no Help change for any phase (no user-visible change).

## Deviations

1. **Baseline not rerun**: it's the same commit as D18's baseline.
2. **The sweep didn't use `docker compose up`**: compose's frontend port 8081 is reserved by Windows here, and the
   full stack also rebuilds the API image. It used the production build behind the same nginx image and template, on
   18081, proxying to the host-run API. The headers and nginx behaviour are the same as production's.
3. **A diagnostic copy of the template without `report-to`** ran in the sweep container to prove end-to-end delivery;
   the committed policy is unchanged.
4. **Signed-in pages were reached through the real sign-in form** with the demo accounts (production build, so no dev
   auto sign-in).

## Findings (flagged, not fixed)

1. **Chromium report delivery**: with `report-to` present, Chromium sends only Reporting API reports, and headless
   Chromium sent none within 75 s. If headed Chrome behaves the same, Chrome traffic (most of it) produces no reports.
   Check on staging first thing; dropping `report-to` would make Chrome use `report-uri`.
2. **The GSI script loads on every page** (`index.html`), so its inline styles and network calls happen site-wide,
   even where nobody signs in. Loading it only on the auth pages would help CSP and performance.
3. **Email previews inherit the app's CSP** through `srcDoc`; under enforcement their inline styles would break.
4. `report-create` and `csp-report` share the hashed-client partitioning; a page with many violations can use up 60
   reports an hour from one visitor. That's fine for measurement; revisit if real traffic shows it's too low.

## Open items (for Phi)

1. **GitHub**: pushed and PR #41 opened in D22. The Linux `DocumentPath` fix was decided (PD37) and applied in D23,
   and #41 merges on green (see `run-report-d20-reducer-fix-2026-12-02.md`). Conflicts with
   D18 and D19 are limited to `architecture.md` (Decisions Log rows, Module Map) and `RateLimitingExtensions.cs` (D18
   adds image policies next to it). The rest is independent.
2. Enforcement date and the production image domain (already open in the spec).

## Help surfaces

No Help change: there is no user-visible change in any phase.

## Verify locally

```bash
git log --oneline main..feat/csp-report-only
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build
dotnet format SynthCrate.slnx --verify-no-changes
cd frontend && corepack pnpm exec vitest run scripts/__tests__/nginxCsp.test.ts
# nginx syntax with envsubst, in the production image:
docker run --rm -e BACKEND_HOST=127.0.0.1 -e BACKEND_PORT=8080 -e IS_STAGING= -e CSP_IMAGE_ORIGINS= -e CSP_UPLOAD_ORIGINS= \
  -v "$PWD/nginx.conf.template:/etc/nginx/templates/default.conf.template:ro" nginxinc/nginx-unprivileged:1.27-alpine \
  sh -c "/docker-entrypoint.d/20-envsubst-on-templates.sh >/dev/null; nginx -t"
# The sweep: start the app, vite build to a folder, serve it with the image above on -p 18081:8080 with BACKEND_HOST=host.docker.internal
# BACKEND_PORT=5078, then watch the API log for "CSP violation" while browsing http://localhost:18081.
```
