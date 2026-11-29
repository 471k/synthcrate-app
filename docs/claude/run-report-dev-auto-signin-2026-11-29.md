# Run report: local dev auto sign-in (2026-11-29)

Branch `feat/dev-auto-signin`, from local `main` at `ddd121d`. Asked by Phi in chat: make sign-in dormant for local
testing, choosing "no sign-in at all (local)".

## What was built

- **API:** `POST /api/v1/dev/sign-in` (`DevAuthEndpoints`, `DevSignInCommand` and validator, `DevSignInRequest`).
  - It signs in as the seeded demo account of a role (`listener`, `creator`, `admin`; `DevAccounts`) and returns the
    normal access and refresh tokens.
  - It is mapped only when `DevAuthEndpoints.IsAllowed`: the Development environment **and** `DevAuth:Enabled=true`.
  - If the switch is set in any other environment, the endpoint is not mapped and a warning is logged.
- **Seed:** `DataSeeder` (still behind `Seeding:Enabled`) uses the `DevAccounts` constants. The demo creator now also
  gets a creator profile (`Artist`, slug `cato-demo`), as real creator sign-up does; without it every creator page
  finds no profile.
- **Frontend:** `src/dev/devAutoSignIn.ts` and `src/dev/DevRoleSwitcher.tsx`, loaded from `main.tsx` only when
  `import.meta.env.DEV && VITE_DEV_AUTO_SIGNIN === "true"`.
  - Before the first render, with no stored session, it signs in as the remembered role (default: creator).
  - A "Dev sign-in" control at the bottom left switches between Listener, Creator, Admin and Signed out, then reloads.
  - An existing session (for example a sign-in made by hand) is never replaced.
- **Run skill:**
  - `start.sh` turns everything on by default (`Seeding__Enabled`, `DevAuth__Enabled`, `VITE_DEV_AUTO_SIGNIN`);
    `DEV_AUTO_SIGNIN=false` turns it off.
  - It names the dev origin in CORS (`Cors__AllowedOrigins__0`).
  - It takes `WEB_PORT` (default 5199); `stop.sh` takes it too.

## Deviations

- **Not "auth switched off".** The option Phi picked described skipping auth and touching route guards and endpoint
  authorization. I got the same result (the local app opens signed in, and any role is one click away) with real
  tokens for seeded accounts. RBAC, the ownership guards and the route guards stay exactly as in production, and no
  guard or endpoint was edited, so nothing auth-related can differ between a local and a real build.
- **CORS origin in `start.sh`:** with no `Cors:AllowedOrigins`, the API's local fallback is `AllowAnyOrigin`. The
  browser refuses that for SignalR's credentialed negotiate request, so every signed-in local page logged CORS errors.
  This was not new, but it was invisible while nobody was signed in locally. `start.sh` now passes the web origin. No
  code change.
- **`WEB_PORT`:** since 2026-11-29, Windows has reserved 5174–5273 on this machine, so `start.sh` could not start Vite
  on 5199. The port is now a variable.

## Safety checks

- `corepack pnpm build` **with `VITE_DEV_AUTO_SIGNIN=true` set** produced a `dist` with no match for `dev/sign-in`,
  `dev-sign-in-mode`, `Dev sign-in` or `dev-role-switcher`. Vite replaces `import.meta.env.DEV` with `false` and drops
  both dynamic imports.
- `IsAllowed` is unit-tested: true only for Development with the switch on; false for Production, Staging and Testing
  even with it on.
- The demo accounts exist only where `Seeding:Enabled` ran. `DataSeeder` already warns it must never run against a
  real database, and the endpoint answers "account does not exist" anywhere else.
- No PII is logged: the two new log lines carry only the config key name.

## Open decisions

None. If a shared staging environment ever wants this, that is a new decision: the endpoint refuses every environment
but Development by design.

## Tests

| Suite | Before (`ddd121d`) | Now | Change |
|---|---|---|---|
| Release build | 0 warnings | 0 warnings | |
| `dotnet format --verify-no-changes` | clean | clean | |
| Unit | 1,805 | 1,822 | +17 `DevSignInTests` (handler per role, missing account, validator, the `IsAllowed` gate) |
| Integration | 334 | 337 | +3 `DevAuthEndpointTests` (anonymous 200 with tokens, unknown role 422, seeder idempotent with one creator profile) |
| `tsc -b` | clean | clean | |
| Lint | 0 errors, 7 warnings | 0 errors, 7 warnings | |
| Vitest | 1,417 in 139 files | 1,425 in 140 files | +8 `src/dev/__tests__/devAutoSignIn.test.ts` |
| Playwright | 172 | 172 passed (9.6 min) | run against a Vite without the flag (the specs start signed out) |

Manual check (Playwright script against `start.sh`, `WEB_PORT=5099`):
- `/` and `/artists/me` open as the demo creator ("Cato Demo").
- The switcher to Admin reloads into `/platform` ("Platform Overview").
- Signed out sends `/artists/me` to `/login`.
- No CORS or SignalR errors after the origin fix. The only console errors left are Google Sign-In's missing local
  client ID, on `/login` only, which predates this run.

## Help surfaces

No Help change: the feature exists only on a local dev server and is never in a production build.

## Known gaps

- Playwright e2e must not use the auto-signed-in server. The run skill doc says to start a second Vite without the
  flag.
- `stop.sh` doesn't read `.env`: pass the same `WEB_PORT` you started with.

## Local verify commands

```bash
WEB_PORT=5099 bash .claude/skills/run-synthcrate-app/start.sh     # opens signed in as the demo creator
curl -s -X POST http://localhost:5099/api/v1/dev/sign-in -H 'Content-Type: application/json' -d '{"role":"admin"}'
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~DevSignIn"
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~DevAuthEndpointTests"
cd frontend && corepack pnpm exec vitest run src/dev
VITE_DEV_AUTO_SIGNIN=true corepack pnpm build && grep -rl "dev/sign-in" dist   # no output expected
```
