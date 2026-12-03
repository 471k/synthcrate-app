# Overnight prompt: get the CSP ready to enforce (D21, 2026-12-03)

**Requester:** Phi ("give instructions for code", 2026-12-03 02:09; picked "D21: enforce the CSP"). · **Origin:** D20's
enforcement plan (`docs/claude/run-report-csp-report-only-2026-12-01.md` §P3, §P5, Findings) and the queue entry D21.
Facts read by Desktop from `main` at `ff49793`, 2026-12-03 ~02:15. · **Mode:** fully autonomous, no user present.
Never stop to ask. A STOP skips that phase and anything depending on it: record why and continue.
**Run order:** last, after D29 and D30. Branch from `main` as it is then.
**Scope:** everything that makes the policy enforceable **without** switching production to enforcement. nginx keeps
`Content-Security-Policy-Report-Only`: enforcing needs `CSP_IMAGE_ORIGINS` for staging/production (the image-domain
decision, deferred) and an environment to watch reports in. The enforced policy is exercised locally by a new e2e guard.
**Decisions this run depends on:** PD47 (inline styles) and PD48 (email previews), form sheet `2026-12-03b`, recorded by
Desktop in `claude-shared\handoffs\desktop-decisions-2026-11-30.md`. Read that file first. **Unanswered → skip the
phase that needs it (P3 or P4) and record "waiting for PD47/PD48".**
**GitHub:** as D29's header (PD46). No push without a recorded go-ahead.

---

## 0. Before anything
`git status --short` empty; `git fetch --prune origin`; `main` = `origin/main` (= `ff49793` or D29/D30's merges:
record which); no open PRs except tonight's if PD46 said to wait for checks. Branch
`feat/csp-enforcement-prep-2026-12-03` from up-to-date `main`. Baseline suite (as D29 §0). Red → STOP.
Run report `docs/claude/run-report-csp-enforcement-prep-2026-12-03.md`, checklist P1–P6 + Close.

## 1. Facts (from `ff49793`)

| # | Fact | Where |
|---|---|---|
| F1 | Report-only policy (CSP2) on `location /` and the catalog location: `default-src 'self'; script-src 'self' https://accounts.google.com/gsi/client https://appleid.cdn-apple.com; style-src 'self' https://accounts.google.com/gsi/style; img-src 'self' data: blob: ${CSP_IMAGE_ORIGINS} https://*.tile.openstreetmap.org; font-src 'self'; connect-src 'self' ${CSP_UPLOAD_ORIGINS} https://accounts.google.com/gsi/; frame-src https://accounts.google.com/gsi/ https://appleid.apple.com; media-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self' https://appleid.apple.com; report-uri /api/v1/csp-reports; report-to csp`, plus `Reporting-Endpoints: csp="/api/v1/csp-reports"`. Enforced today: only `frame-ancestors 'none'` (`*` on embeds). Guard test `scripts/__tests__/nginxCsp.test.ts`. | `frontend/nginx.conf.template:189-195, 227-237` |
| F2 | D20 sweep, every page: `style-src-elem inline` from **sonner** and from **Google Identity Services**; `script-src eval` from **Zod 4**'s JIT probe. | D20 run report §P3 |
| F3 | **sonner 2.0.8** injects its CSS at module load (`__insertCSS`: `document.createElement('style')`, no option, no nonce); the package also exports `sonner/dist/styles.css`. | `node_modules/sonner/dist/index.mjs` |
| F4 | **react-easy-crop 6.2.5** supports `disableAutomaticStylesInjection` (and a `nonce` prop). Used in `ImageCropDialog`. | `frontend/src/shared/components/ImageCropDialog.tsx:119` |
| F5 | The GSI script loads on **every** page from `index.html:44` (`<script src="https://accounts.google.com/gsi/client" async defer>`); `GoogleSignInButton` reads `window.google.accounts.id`. GSI injects an inline `<style id="googleidentityservice_button_styles">`; a nonce doesn't cover it (reported by developers in 2024), and Google's guide lists only host allowances. | `frontend/index.html:44`; `shared/components/GoogleSignInButton.tsx` |
| F6 | Email previews: `NotificationDetailModal` renders the email HTML in a sandboxed `iframe srcDoc={log.body}`, which inherits the page's CSP; templates use inline styles. | `features/notifications/components/NotificationDetailModal.tsx:59` |
| F7 | Delivery: with `report-to` present, headless Chromium sent no report in 75 s and ignored `report-uri`; without `report-to`, every report arrived. D20's plan: check headed Chrome; if it doesn't deliver, drop `report-to` (keep `report-uri`) or make `Reporting-Endpoints` absolute and retest. | D20 run report §P3, Findings 1 |
| F8 | D20's local setup: `vite build`, served by `nginxinc/nginx-unprivileged:1.27-alpine` with the committed template on port **18081** (8081 is Windows-reserved), `BACKEND_HOST=host.docker.internal BACKEND_PORT=5078`, API from the run skill. | D20 run report §P3, Verify |

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| CE1 | **Zod:** `z.config({ jitless: true })` once, before any schema is used (top of `main.tsx`, imported before the router). | Desktop spec (D21), from D20 §P5 | P1 |
| CE2 | **react-easy-crop:** `disableAutomaticStylesInjection` + `import "react-easy-crop/react-easy-crop.css"` in `ImageCropDialog`. | Desktop spec, from D20 §P5 | P1 |
| CE3 | **GSI only where it's used:** remove the script from `index.html`; `GoogleSignInButton` loads it once on mount (one shared promise, `<script async src>` appended to `<head>`; already-loaded → reuse). Pages without the button no longer load GSI. | Desktop spec, D20 Findings 2 | P1 |
| CE4 | **Delivery:** follow D20's rule after the headed check (F7); record the result either way. | D20 plan | P2 |
| CE5 | **Guard:** a Playwright project `csp-enforced` that serves the production build behind the real nginx image with the policy rewritten from Report-Only to enforcing (test-only transform of the template; the committed template stays report-only), and fails on any `securitypolicyviolation` not on a short, named allowlist. | Desktop spec, D20 §P5.5 | P5 |
| PD47 | Inline styles from sonner and GSI | Phi (form) | P3 |
| PD48 | Email previews | Phi (form) | P4 |

## 3. Do not touch
The committed nginx policy's disposition (stays Report-Only); `CSP_IMAGE_ORIGINS` values for staging/production; the
embed and crawler-shell policies (CSP6, later); auth flows beyond where GSI loads; email templates' content; `main`
directly; `chore/extraction`, `c2508a9`; CD; dormant modules.

## 4. Constraints
No new npm/NuGet packages (if a phase needs one, STOP it and flag). RTK Query; no `useEffect` for data (CE3's script
load is an approved DOM/side-effect use). TypeScript strict, no `any`. Explicit C# types. Any new endpoint: MediatR +
FluentValidation, `.RequireAuthorization("<Policy>")`, ownership guard returning 404 for another user, with its
integration test. Never log PII; no secrets. Tests with every change; build and test after each phase.

---

## P1. Decision-free app fixes (CE1–CE3)
Apply CE1–CE3. **Tests:** Vitest: `GoogleSignInButton` injects the script once across two mounts, renders the button
when `window.google` appears, handles a load error (existing error state); a guard test that `index.html` no longer
references `gsi/client`; `ImageCropDialog` passes `disableAutomaticStylesInjection`. Playwright: Google button still
renders on `/login`, `/register`, `/creator-register` (wherever it rendered before: grep its usages); `/discover`
requests nothing from `accounts.google.com`.
**Help:** no Help change (no visible change). **Commit:** `fix(app): load Google sign-in only where it's used, Zod jitless, crop CSS file`.

## P2. Report delivery in headed Chrome (CE4)
Run the F8 setup; open pages in **headed** Chrome (Playwright `channel: "chrome", headless: false`) with the current
template; wait up to 120 s for `report-to` reports at the endpoint (API log lines `CSP violation …`). Then:
- arrive → keep both; record;
- don't arrive → retest with an absolute `Reporting-Endpoints` URL (`http://localhost:18081/api/v1/csp-reports`); still
  nothing → remove `report-to csp` and the `Reporting-Endpoints` header from both locations (keep `report-uri`), update
  `nginxCsp.test.ts` and `docs/infra/content-security-policy.md`; record.
**Help:** no Help change. **Commit (only if changed):** `fix(infra): CSP reports through report-uri only`.

## P3. Inline styles (PD47) — skip if unanswered
Apply the option Phi chose; each option's exact change:
- **(a) Allow inline `<style>` elements:** add `'unsafe-inline'` to a new `style-src-elem 'self' 'unsafe-inline'
  https://accounts.google.com/gsi/style` directive; keep `style-src` without it (so `style=""` attributes in markup stay
  blocked). No hashes or nonces in `style-src-elem` (they would disable `'unsafe-inline'`).
- **(b) Hash sonner, keep GSI's style blocked:** add sonner's stylesheet hash: a script computes `'sha256-…'` of the exact
  text sonner injects from the installed package; put it in `style-src` in both locations; a guard test recomputes it
  from `node_modules` and fails when an upgrade changes it. GSI's inline style stays blocked: record how the Google
  button looks (screenshot) with its style refused.
- **(c) Hash sonner, replace the GSI button:** STOP and record: this is an auth change Desktop must spec first.
Update `nginxCsp.test.ts` and `content-security-policy.md`.
**Help:** no Help change. **Commit:** `fix(infra): CSP rule for injected stylesheets (PD47)`.

## P4. Email previews (PD48) — skip if unanswered
- **(a) Separate document:** `GET /api/v1/notifications/{id}/preview` (`ListenerAndAbove`; the owner only, 404 for
  anyone else, admin per the existing notification-read rule) returns the stored email HTML with
  `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; img-src https: data:; base-uri 'none';
  form-action 'none'; frame-ancestors 'self'`, `X-Content-Type-Options: nosniff`, `Cache-Control: no-store`. The modal's
  iframe uses `src` (still `sandbox` with no `allow-scripts`). Validator, handler, integration tests (owner 200 with the
  header, other user 404, unauthenticated 401).
- **(b) Sanitised text:** the modal shows a plain-text rendering of the email (tags stripped, links listed below);
  no iframe.
- **(c) Leave it:** record that previews will lose their styling under enforcement.
**Help:** if (b), update the notification article that describes opening an email (grep `helpContent.ts` for
"email" under notifications) and the manual; (a)/(c): no Help change.
**Commit:** `fix(notifications): email previews outside the app's CSP (PD48)`.

## P5. Enforced-policy guard (CE5)
New Playwright project `csp-enforced` (opt-in locally: `pnpm exec playwright test --project=csp-enforced`, and a CI
job only if it fits in the existing frontend job's time; otherwise record it as local-only). It builds the app, starts
the nginx image with the template transformed to `Content-Security-Policy` (test fixture only), proxies `/api` to a
mocked or test API, and visits: home, `/discover`, a track, a release, a creator page, `/charts/top-100`, `/login` and
`/register` (Google and Apple buttons render), the profile editor with the crop dialog open, an image and an audio
upload against a mocked storage host on the allowed wildcard, admin Live Traffic (tiles), and an email preview.
It fails on any violation not on the allowlist; the allowlist names each remaining item with its reason (for example
GSI's inline style under PD47 (b)). **Help:** no Help change. **Commit:** `test(e2e): enforced-CSP guard`.

## P6. Enforcement checklist (docs)
`docs/infra/content-security-policy.md`: what's left to switch to enforcement (per environment `CSP_IMAGE_ORIGINS`;
watch reports for N days on staging; flip `-Report-Only`; merge `frame-ancestors 'none'` and add
`upgrade-insecure-requests`; CSP6 later), and the guard command. Decisions Log: CE1–CE5, PD47, PD48 (as answered), and
Code's own. **Commit:** `docs(infra): CSP enforcement checklist`.

## Close
Copy this prompt to `docs/claude/overnight-prompt-csp-enforcement-prep-2026-12-03.md`. Self-check (clean build, all
suites, format, `tsc -b`, lint, no drift into §3). Push only per PD46. `claude-shared\handoffs\code-report-csp-enforcement-prep-2026-12-03.md`
(README row verbatim). **End of session:** refresh `handoff-2026-11-30.md` once for D29, D30 and D21; log lines.
