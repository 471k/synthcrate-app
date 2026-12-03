# Run report: get the CSP ready to enforce (D21, 2026-12-03)

Prompt: `docs/claude/overnight-prompt-csp-enforcement-prep-2026-12-03.md` (Desktop's D21; decisions CE1–CE5, PD47 (a),
PD48 (a)). Run by Claude Code on 2026-12-03, about 15:25 to 16:30 (Europe/Paris), last of D29 → D30 → D21. GitHub per
**PD46**: push, one PR, merge on the 7 required checks.

The committed nginx policy **stays report-only**. Nothing in production is enforced by this run.

## 0. Live state and baseline

- Built on top of D29's branch while #46's checks ran, then rebased onto `main` once D29 (#46, `95d366a`) and D30
  (#47, `56460ac`) had merged. Final base: `main` = `origin/main` = **`56460ac`**. The rebase was clean, nothing had
  been pushed before it, and no open PRs were left.
- Baseline: D29's self-check on the same code (unit 1992, integration 446, Vitest 1594, Playwright 226, build, format,
  `tsc -b`, lint 0 errors / 7 warnings), plus the CI run that merged #46 and #47.

## Checklist

| Phase | What | Commit | State |
|---|---|---|---|
| P1 | CE1 Zod jitless, CE2 crop CSS file, CE3 Google script only on `/login` | `1592ef5` | done |
| P2 | CE4: does headed Chrome deliver `report-to`? No → `report-uri` only | `7ecd23c` | done (changed) |
| P3 | PD47 (a) `style-src-elem 'self' 'unsafe-inline' https://accounts.google.com/gsi/style` | `199395f` | done |
| P4 | PD48 (a) email preview endpoint with its own policy | `8a6ac86` | **server half only**; modal unchanged (PD49) |
| P5 | CE5 enforced-CSP guard, plus the two fixes it found (D21-C1) | `f952d68`, `015646e` | done, local only |
| P6 | Enforcement checklist, Decisions Log | `4ef52fa` | done |
| Close | Prompt copy, this report | (docs commit) | done |

## What was built

- **P1.**
  - CE1: `src/app/zodConfig.ts` runs `z.config({ jitless: true })` and is the first import in `main.tsx`.
  - CE2: `ImageCropDialog` imports `react-easy-crop/react-easy-crop.css` and passes `disableAutomaticStylesInjection`.
  - CE3: the GSI `<script>` is gone from `index.html`. `GoogleSignInButton` loads it through
    `shared/utils/loadGoogleIdentity.ts`:
    - one shared promise, so two buttons append the script once;
    - an already-loaded API is reused;
    - a failed load shows the existing fallback and is forgotten, so the next mount retries.
  - Only `/login` renders the button (`<OAuthButtons` has one usage). `/register` and `/creator-register` never did, so
    the Playwright spec checks `/login` (one script request, button rendered) and `/discover` (no request to
    `accounts.google.com`).
- **P2 (CE4).** The D20 setup: a production build served by `nginxinc/nginx-unprivileged:1.27-alpine` with the committed
  template on port 18081, and `/api` proxied to the API from the run skill. Headed Chrome 158 through Playwright
  (`channel: "chrome", headless: false`), one injected `img-src` violation on `/discover`:

  | Policy | Report logged by the API |
  |---|---|
  | committed (`report-uri` + `report-to`, relative `Reporting-Endpoints`) | none in 121 s (the page saw the violation) |
  | the same with `Reporting-Endpoints: csp="http://localhost:18081/api/v1/csp-reports"` | none in 121 s |
  | control: `report-uri` only | after 2 s |

  nginx's log showed no POST from Chrome in either `report-to` case. Following CE4's rule, `report-to csp` and the
  `Reporting-Endpoints` header leave both SPA locations and `report-uri` stays. The guard test now asserts both are
  absent. The endpoint still accepts `application/reports+json`. The diagnostic template copies were never committed.
- **P3 (PD47 (a)).** The directive went into both locations. The guard test pins it, checks that `style-src` has no
  `'unsafe-inline'`, and checks that `style-src-elem` has no hash or nonce. The CSP doc explains why.
- **P4 (PD48 (a), server half).**
  - `GET /api/v1/notifications/{id}/preview` (`ListenerAndAbove`, `GetNotificationPreviewQuery` + validator) returns
    the stored HTML as `text/html`, with the decided policy, `nosniff` and `no-store`.
  - Who can read it: the list's rule moved into `NotificationReadRule.VisibleAsync`, so a preview is readable exactly
    when the row is in the caller's list:
    - an admin reads platform notices;
    - a creator reads their own Artist's rows;
    - everyone else reads none.
  - Missing rows and non-email rows return 404.
  - `NotificationDetailModal` was **not** switched (see Deviations 1).
- **P5 (CE5).** `playwright.csp.config.ts` (project `csp-enforced`, `pnpm test:csp`):
  - `e2e-csp/serve.mjs` builds into `dist-csp/` with placeholder client ids, so both sign-in buttons render. It
    rewrites the template so each SPA location sends one enforced `Content-Security-Policy` with
    `frame-ancestors 'none'` merged in, and runs the real nginx image on 18082. A global teardown removes the container.
  - An automatic fixture fails a test on any violation it didn't allow. It collects `securitypolicyviolation` events
    and console errors; the console also covers the sandboxed email frame, which runs no script.
  - 13 tests: home, Discover, creator, release, track, Top 100, sign-up, and sign-in with the Google and Apple buttons
    (scripts stubbed).
  - More of the 13: the user manual (the theme toggle proves its script ran), and a profile photo through the crop
    dialog with a PUT to the storage wildcard.
  - The rest: an audio upload PUT, admin Live Traffic (tiles and a pin), and an email preview.
  - Allowlist: one entry, the email preview's inline styles (PD49).
- **P5 fixes the guard found (D21-C1)** on its first run:
  - **Live Traffic pin:** a Leaflet `divIcon` whose HTML had a `style=""` attribute, refused under `style-src`. Now the
    `.live-visitor-pin` class in `index.css`.
  - **User manual:** a 200-line inline `<script>`, refused under `script-src`, which would have broken its theme
    toggle, role tabs and nav. It moved verbatim to `public/user-manual/manual.js` (absolute `src`).

  A mutation check (the inline script put back into the built manual) fails the manual test with the `script-src`
  violation.
- **P6.**
  - `docs/infra/content-security-policy.md` now has: the delivery result, the guard and its command, the preview
    endpoint, and an 11-step **enforcement checklist** with each step's state.
  - Decisions Log: CE1–CE5, PD47, PD48, D21-C1, D21-C2. The Notifications row of the Feature Module Map names the rule.

## Deviations (flagged)

1. **PD48: the modal still renders `srcDoc`.**
   - Why: PD48 (a) says the modal frames the preview with `src`, but the app authenticates with a Bearer header from
     JavaScript (`baseQuery.ts`), and an iframe navigation can't send one. The endpoint would answer 401 inside the modal.
   - What was built: the endpoint exactly as decided (ListenerAndAbove, 401 signed out), with its tests.
   - Rejected alternatives:
     - a token in the URL (`access_token`, as the SignalR hubs do): it would land in nginx access logs;
     - fetch + `blob:` URL: a blob document inherits the app's policy, which defeats the purpose;
     - a signed preview link: it changes the endpoint's auth from what Phi decided.
   - Under enforcement, previews lose their inline styles until this is settled. See open decision **PD49**.
2. **CE5 config shape.** It is a separate config, not a project inside `playwright.config.ts`: a `webServer` there would
   make every ordinary run build the app and need Docker. The command is `--config playwright.csp.config.ts` (or
   `pnpm test:csp`) rather than `--project=csp-enforced`, and the project inside is still named `csp-enforced`.
3. **CE5 is local only, not a CI job.** It needs Docker and the nginx image in the frontend job, which takes a build and
   an image pull. I didn't measure that cost, so I didn't add it.
4. **P5 scope:**
   - The track and chart pages ran with fixture data; the email preview ran with a mocked notification.
   - No real storage: the uploads stop at the routed PUT. The policy is applied before the route, so a refused origin
     would never reach it.
5. **D21-C1 goes beyond the prompt's file list.** These were two real violations the guard found. Fixing them was
   decision-free; allowlisting them would have hidden a broken manual.

## Open decisions (for Phi, via Desktop)

- **PD49: how the email modal loads the preview endpoint.** Options:
  - **(a) short-lived signed preview link (recommended):** an authenticated `POST /notifications/{id}/preview-link`
    returns a URL with a single-use token (about 60 s, bound to the user and the notification). The GET accepts that
    token instead of the Bearer header. This makes the GET anonymous-with-token, so it needs an AllowAnonymous
    Exceptions row and a change to PD48's "401 signed out" test.
  - **(b) cookie session for this route:** a new auth mechanism; not recommended for one screen.
  - **(c) PD48 (b), sanitised text:** no iframe, no styling.
  - **(d) leave `srcDoc`:** previews lose their inline styles under enforcement.

## Tests (self-check on `4ef52fa`, rebased on `56460ac`)

| Suite | Before (D29) | Now | New |
|---|---|---|---|
| Unit | 1992 | 1992 | none |
| Integration | 446 | **454** | 8 `NotificationPreviewTests`: owner 200 with headers; another creator, a listener and an admin 404; admin 200 for a platform notice; SMS row and missing row 404; 401; validator 422 |
| Vitest | 1594 | **1602** | the crop dialog adds no stylesheet; GSI: one script for two buttons, failed load (fallback, retry), render after load; `cspAppSources` (no GSI in `index.html`, Zod config first); `zodConfig` (jitless, no `Function()` during parsing); nginx PD47 rule ×2; the CE4 test replaces the `Reporting-Endpoints` test |
| Playwright (both projects) | 226 | **230** | `google-sign-in-loading.spec.ts` (2 tests × 2 projects) |
| csp-enforced (local) | — | **13** passed | new project |

Also: build 0 warnings; `dotnet format --verify-no-changes` clean; `tsc -b` clean; lint 0 errors (the same 7 warnings).

Mutation checks:
- `disableAutomaticStylesInjection` removed → the crop test fails;
- Zod config import removed → the `Function()` test fails;
- inline manual script restored → the guard fails.

## Help surfaces

No Help change in any phase: nothing looks or behaves differently. The user manual file changed only by moving its
script into `manual.js`; its content is untouched.

## §3 "Do not touch": checked

- The committed policy's disposition stays Report-Only.
- `CSP_IMAGE_ORIGINS` is unchanged everywhere.
- The embed and crawler-shell policies are untouched.
- Auth flows: only where GSI loads changed.
- Email templates are untouched.
- No push to `main`; `c2508a9` is not in history; CD stays off; dormant modules stay dormant.
- No new packages.

## Known gaps

- PD49 (above).
- The CSP guard is not in CI.
- Enforcement still waits on `CSP_IMAGE_ORIGINS` (image-domain decision) and a staging soak (checklist steps 6–7).
- The Reporting API is unverified over HTTPS on a real host.

## Local verify

```bash
git checkout main && git pull          # after the merge
cd frontend && corepack pnpm install --frozen-lockfile
node node_modules/vitest/vitest.mjs run scripts/__tests__/nginxCsp.test.ts scripts/__tests__/cspAppSources.test.ts src/app src/shared/components/__tests__/GoogleSignInButton.test.tsx src/shared/components/__tests__/ImageCropDialog.test.tsx
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/google-sign-in-loading.spec.ts
node node_modules/@playwright/test/cli.js test --config playwright.csp.config.ts     # Docker running; port 18082
cd .. && dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~NotificationPreviewTests"
```
