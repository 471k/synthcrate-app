---
name: run-synthcrate-app
description: Start, run, stop, smoke-test and screenshot SynthCrate locally (ASP.NET Core API + React/Vite frontend, MySQL and Redis in Docker). Use when asked to run or start the app, bring it up locally, check a page in the browser, take a screenshot of the UI, or drive the running app.
---

SynthCrate runs as an ASP.NET Core API on the host (`http://localhost:5078`) and the Vite dev server
(`http://localhost:$WEB_PORT`, default 5099), which proxies `/api` and `/hubs` to the API. MySQL and Redis run in Docker. Start
everything with `start.sh`, drive the UI with the Playwright driver `driver.mjs`, and stop it with `stop.sh`. All
paths are relative to the repo root. Verified on Windows 10 with Git Bash, Docker Desktop, the .NET 10 SDK and Node 24.

## Prerequisites

- Docker Desktop running.
- .NET SDK (version from `global.json`).
- Node, with pnpm through corepack. pnpm is not on PATH here; use `corepack pnpm`.
- Frontend dependencies, and Playwright's Chromium for the driver:

```bash
cd frontend && corepack pnpm install --frozen-lockfile && corepack pnpm exec playwright install chromium
```

## Run (agent path)

```bash
bash .claude/skills/run-synthcrate-app/start.sh              # ~30 s warm; prints "API ready" and "Web ready"
WEB_PORT=5100 bash .claude/skills/run-synthcrate-app/start.sh   # another Vite port (default 5099; also read from .env)
node .claude/skills/run-synthcrate-app/driver.mjs smoke      # home + /charts/top-100; exit 1 on console errors
node .claude/skills/run-synthcrate-app/driver.mjs shot /charts/hype --width 360
bash .claude/skills/run-synthcrate-app/stop.sh               # stops the API and Vite; containers keep running
```

`start.sh` does the following and is idempotent (anything already up is reused):
1. Creates `.env` from `.env.example` if it's missing, with random local secrets (never printed), `MYSQL_HOST_PORT=13306` and `REDIS_HOST_PORT=6380`.
2. Runs `docker compose up -d mysql redis`.
3. Runs the API with `dotnet run --no-launch-profile`, with the environment variables set from `.env`. The API applies EF migrations on startup, which creates `synthcrate_dev` on a fresh volume.
4. Starts Vite on `$WEB_PORT` (default 5099) and checks that `/api` is proxied through it.
5. Turns on **dev auto sign-in** unless `DEV_AUTO_SIGNIN=false`: the API gets `Seeding__Enabled=true` (demo
   accounts), `DevAuth__Enabled=true` (`POST /api/v1/dev/sign-in`, mapped only in Development) and
   `Cors__AllowedOrigins__0=$WEB_URL` (so SignalR can connect from the page); Vite gets `VITE_DEV_AUTO_SIGNIN=true`.
   The app then opens already signed in as the demo creator (`creator@synthcrate.test`, profile "Cato Demo"), and a
   "Dev sign-in" switcher bottom left changes to Listener, Admin or Signed out (it reloads the page). A sign-in made
   by hand is kept until you sign out or switch. The demo password is `Password123`, for the real sign-in form.
   None of this exists in a production build.

`stop.sh` finds Vite's port the same way: `WEB_PORT` from the environment, else the `WEB_PORT=` line of `.env` (it
reads only that line), else 5099.

Logs go to `.claude/skills/run-synthcrate-app/.run/api.log` and `vite.log`.

The driver prints one line per page: HTTP status, `<title>`, first `<h1>`, and the screenshot path. Any console error is listed under its page.

| command | what it does |
|---|---|
| `driver.mjs smoke` | Screenshots `/` and `/charts/top-100` at 1280 px; fails on a console error or a non-2xx document |
| `driver.mjs shot <path> [--width N]` | Screenshots one page (full page). `<path>` may omit the leading slash |

Screenshots go to `.claude/skills/run-synthcrate-app/.run/<path>-<width>.png` (gitignored). Open them and look: a
page can return 200 and still render blank.

API-only checks with curl:

```bash
curl -s http://localhost:5078/health/ready                       # Healthy (MySQL + Redis reachable)
curl -s http://localhost:5078/health                             # Degraded is expected: retention F1 unset
curl -s -o /dev/null -w '%{http_code}\n' http://localhost:5099/api/v1/charts/top-100   # 200 through the Vite proxy
curl -s -X POST http://localhost:5099/api/v1/dev/sign-in -H 'Content-Type: application/json' -d '{"role":"admin"}'   # dev tokens
```

## Test

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build          # ~1.5 min
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # uses MySQL on 127.0.0.1:3306 (the native service here), not the 13306 container
cd frontend && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm exec vitest run
```

## Gotchas

- **Host ports on this machine:**
  - 3306 belongs to the native Windows MySQL80 service;
  - 6379 belongs to the `pena_e_arte_redis` container, from another project: never stop it or point SynthCrate at it;
  - 5173 serves an unrelated app ("TattooOS");
  - 8081 is reserved by Windows (`bind: forbidden`).

  - 5174–5273 have been in a Windows/WinNAT excluded range since 2026-11-29 (`netsh interface ipv4 show
    excludedportrange protocol=tcp`), so Vite on any of them fails with `EACCES`. That is why the default is 5099 (it was 5199).
  - 3307–3406 joined the excluded range on 2026-12-02 (MySQL on 3307 lost its host port); hence 13306.

  Hence MySQL on 13306, Redis on 6380 and Vite on 5099 (or `WEB_PORT`). For Playwright e2e, see the next item.
- **Playwright e2e must not run against the auto-signed-in dev server:** the specs expect to start signed out, and
  a bare run would reuse whatever serves 5173 (another app here). Two ways, both without `VITE_DEV_AUTO_SIGNIN`:
  - a second Vite: `cd frontend && corepack pnpm exec vite --port 5098 --strictPort`, then
    `PLAYWRIGHT_BASE_URL=http://localhost:5098 corepack pnpm exec playwright test` (no server is started);
  - or let the config start it: `PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test` (`--strictPort`, so a
    taken port fails instead of drifting). CI sets neither and gets 5173.
  The driver (`driver.mjs`) is fine against either; with auto sign-in its pages are seen signed in.
- **There is no `appsettings.Development.json` or `launchSettings.json`.** `appsettings.json` has empty connection strings and an empty JWT key, so a bare `dotnet run` fails. `start.sh` sets `ConnectionStrings__Default`, `Redis__ConnectionString`, `Jwt__*` and `Hangfire__Dashboard*` from `.env`.
- **Uploads and AI detection need a dev R2 bucket and an SH Labs key in `.env`;** without them uploads fail at presign and scans stay pending (not configured). `start.sh` maps `R2_*` to `CloudflareR2__*` and `SHLABS_API_KEY` to `AiDetection__ShLabs__ApiKey`. The dev buckets are `synthcrate-dev-public` (`R2_BUCKET_NAME`, r2.dev address in `R2_PUBLIC_URL`) and `synthcrate-dev-audio` (`R2_AUDIO_BUCKET_NAME`); one key with Object Read & Write on both, in `R2_ACCESS_KEY_ID` / `R2_SECRET_ACCESS_KEY` with `R2_ACCOUNT_ID`, is enough, and the audio key pair stays empty (PD26, PB2). Details
  (which fallback runs without each, the log lines): `docs/claude/backend.md`, "AI detection pipeline" → "Local setup".
- **The API must listen on 5078,** because Vite's proxy (`frontend/vite.config.ts`) targets it.
- **Git Bash rewrites leading-slash arguments:** `node driver.mjs shot /charts/hype` reaches Node as `C:/Program Files/Git/charts/hype`. The driver undoes the rewrite, and you can also pass `charts/hype`. Use `MSYS_NO_PATHCONV=1` for other tools.
- **Git Bash rewrites environment values that start with `/`;** `start.sh` sets `MSYS_NO_PATHCONV=1` for the API (PD60). If you run `dotnet` by hand from Git Bash with such a value, set it too.
- **`docker compose` without a filled `.env` refuses to load** (several `:?` variables are required), even for `up mysql`. `start.sh` creates the `.env` first.
- **The cookie banner covers the bottom of every page,** and buttons at 360 px. The driver pre-sets `localStorage["cookie-consent"]="accepted"`, as the e2e specs do.
- **The local database starts empty:** no tracks or plays, and no accounts but the three demo ones (dev auto sign-in). Charts show "No tracks have charted yet this week".
- **Headless Chromium renders the light theme.** A real Chrome follows the OS theme, which is dark here.
- **Never `docker compose down -v`:** it deletes the MySQL and Redis volumes. Use `docker compose stop mysql redis`.

## Troubleshooting

- **`ports are not available ... 0.0.0.0:8081 ... access permissions`**: 8081 is in a Windows reserved range. Publish on another port, e.g. `-p 18081:8080`.
- **`page.goto: Cannot navigate to invalid URL "http://localhost:5099C:/Program Files/Git/..."`**: Git Bash rewrote the path argument (see Gotchas). Pass it without the leading slash.
- **The API never becomes ready**: read `.claude/skills/run-synthcrate-app/.run/api.log`. If it failed on the database, check that `synthcrate_mysql` is up and that `.env` has `MYSQL_HOST_PORT=13306`.
