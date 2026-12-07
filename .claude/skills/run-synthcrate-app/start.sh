#!/usr/bin/env bash
# Starts SynthCrate locally: compose MySQL + Redis, the API on the host (http://localhost:5078, the port Vite
# proxies /api and /hubs to) and the Vite dev server (http://localhost:$WEB_PORT, default 5099). Idempotent: anything
# already up is reused. Run from the repo root. Never prints .env values.
#
# Local dev auto sign-in (2026-11-29), on by default: the API runs with Seeding:Enabled (demo accounts) and
# DevAuth:Enabled (POST /api/v1/dev/sign-in, Development only), and Vite with VITE_DEV_AUTO_SIGNIN=true, so the app
# opens signed in as the demo creator, with a switcher bottom left. DEV_AUTO_SIGNIN=false turns all three off.
# WEB_PORT (environment or .env) picks Vite's port; the default is 5099 because Windows reserves 5174-5273 on this
# machine since 2026-11-29.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
SKILL_DIR=.claude/skills/run-synthcrate-app
RUN_DIR="$SKILL_DIR/.run"          # gitignored: logs
mkdir -p "$RUN_DIR"
API_URL=http://localhost:5078
DEV_AUTO_SIGNIN="${DEV_AUTO_SIGNIN:-true}"

# 1. .env: create from .env.example with random local secrets when missing (values are never echoed).
if [ ! -f .env ]; then
  python - <<'PY'
import base64, re, secrets
src = open(".env.example", encoding="utf-8").read()
# Standard base64 (the API uses Convert.FromBase64String), drawn again while it starts with "/" (PD60).
preview_key = base64.b64encode(secrets.token_bytes(32)).decode()
while preview_key.startswith("/"):
    preview_key = base64.b64encode(secrets.token_bytes(32)).decode()
action_link_key = base64.b64encode(secrets.token_bytes(32)).decode()
while action_link_key.startswith("/"):
    action_link_key = base64.b64encode(secrets.token_bytes(32)).decode()
vals = {
    "MYSQL_HOST_PORT": "13306", "REDIS_HOST_PORT": "6380",
    "JWT_SECRET_KEY": secrets.token_urlsafe(48),
    "NOTIFICATION_PREVIEW_LINK_KEY": preview_key,
    "ACCOUNT_ACTION_LINK_KEY": action_link_key,
    "HANGFIRE_DASHBOARD_USERNAME": "sc-dev-" + secrets.token_hex(3),
    "HANGFIRE_DASHBOARD_PASSWORD": secrets.token_urlsafe(24),
    "GRAFANA_ADMIN_PASSWORD": secrets.token_urlsafe(24),
}
out = []
for line in src.splitlines():
    m = re.match(r"^([A-Z0-9_]+)=", line)
    if m and m.group(1) in vals:
        line = f"{m.group(1)}={vals.pop(m.group(1))}"
    out.append(line)
open(".env", "w", encoding="utf-8", newline="\n").write("\n".join(out) + "\n")
print(".env created with generated local secrets")
PY
fi
set -a; . ./.env; set +a
: "${MYSQL_HOST_PORT:=3306}" "${REDIS_HOST_PORT:=6379}"
WEB_PORT="${WEB_PORT:-5099}"
WEB_URL="http://localhost:$WEB_PORT"

# 2. MySQL + Redis only (never `docker compose up` everything, never `down -v`).
docker compose up -d mysql redis >/dev/null
for i in $(seq 1 40); do
  docker exec synthcrate_mysql mysql -uroot -proot -e "select 1" >/dev/null 2>&1 && break
  sleep 3
done
docker exec synthcrate_redis redis-cli ping >/dev/null

# 3. API on the host. It applies migrations on startup (Migrations:ApplyOnStartup), creating synthcrate_dev.
if [ "$(curl -s -o /dev/null -w '%{http_code}' "$API_URL/health/ready" || true)" != 200 ]; then
  (
    export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="$API_URL"
    export ConnectionStrings__Default="Server=127.0.0.1;Port=${MYSQL_HOST_PORT};Database=synthcrate_dev;User=root;Password=root;AllowPublicKeyRetrieval=true;"
    export Redis__ConnectionString="127.0.0.1:${REDIS_HOST_PORT},connectTimeout=500,syncTimeout=500,abortConnect=false"
    export Jwt__SecretKey="$JWT_SECRET_KEY" Jwt__Issuer="${JWT_ISSUER:-synthcrate-dev}" Jwt__Audience="${JWT_AUDIENCE:-synthcrate-dev}"
    export Hangfire__DashboardUsername="$HANGFIRE_DASHBOARD_USERNAME" Hangfire__DashboardPassword="$HANGFIRE_DASHBOARD_PASSWORD"
    # Uploads and AI detection (AI detection P1.6): a dev R2 bucket and an SH Labs key from .env. Never echoed.
    export CloudflareR2__AccountId="${R2_ACCOUNT_ID:-}" CloudflareR2__AccessKeyId="${R2_ACCESS_KEY_ID:-}"
    export CloudflareR2__SecretAccessKey="${R2_SECRET_ACCESS_KEY:-}" CloudflareR2__BucketName="${R2_BUCKET_NAME:-}"
    export CloudflareR2__PublicUrl="${R2_PUBLIC_URL:-}"
    # Private audio bucket (PD4); blank falls back to the public dev bucket with one Warning.
    export CloudflareR2__AudioBucketName="${R2_AUDIO_BUCKET_NAME:-}" CloudflareR2__AudioAccessKeyId="${R2_AUDIO_ACCESS_KEY_ID:-}"
    export CloudflareR2__AudioSecretAccessKey="${R2_AUDIO_SECRET_ACCESS_KEY:-}"
    export AiDetection__ShLabs__ApiKey="${SHLABS_API_KEY:-}"
    # Email preview links (D32); empty in an older .env, which keeps the simplified preview.
    export NotificationPreview__LinkKey="${NOTIFICATION_PREVIEW_LINK_KEY:-}"
    # Account confirmation links (D51); empty in an older .env, and the API then generates a key for this run.
    export AccountActionLink__Key="${ACCOUNT_ACTION_LINK_KEY:-}"
    # Dev auto sign-in: demo accounts (Password123, local only) and the dev sign-in endpoint (Development only).
    export Seeding__Enabled="$DEV_AUTO_SIGNIN" DevAuth__Enabled="$DEV_AUTO_SIGNIN"
    # SignalR connects from the page straight to the API with credentials (hubBaseUrl.ts), which CORS's
    # any-origin fallback refuses; name the dev origin so signed-in pages get live updates.
    export Cors__AllowedOrigins__0="$WEB_URL"
    # Git Bash rewrites values that start with "/" into Windows paths; keys and secrets must reach dotnet unchanged (PD60).
    export MSYS_NO_PATHCONV=1
    nohup dotnet run --project SynthCrate.API --no-launch-profile > "$RUN_DIR/api.log" 2>&1 &
  )
  for i in $(seq 1 80); do
    [ "$(curl -s -o /dev/null -w '%{http_code}' "$API_URL/health/ready" || true)" = 200 ] && break
    sleep 3
  done
fi
[ "$(curl -s -o /dev/null -w '%{http_code}' "$API_URL/health/ready")" = 200 ] || { echo "API not ready; see $RUN_DIR/api.log"; exit 1; }
echo "API ready: $API_URL"

# 4. Vite on $WEB_PORT (5173 belongs to another app on this machine).
if [ "$(curl -s -o /dev/null -w '%{http_code}' "$WEB_URL/" || true)" != 200 ]; then
  (cd frontend && VITE_DEV_AUTO_SIGNIN="$DEV_AUTO_SIGNIN" nohup corepack pnpm exec vite --port "$WEB_PORT" --strictPort > "../$RUN_DIR/vite.log" 2>&1 &)
  for i in $(seq 1 40); do
    [ "$(curl -s -o /dev/null -w '%{http_code}' "$WEB_URL/" || true)" = 200 ] && break
    sleep 2
  done
fi
[ "$(curl -s -o /dev/null -w '%{http_code}' "$WEB_URL/api/v1/charts/top-100")" = 200 ] || { echo "Vite proxy to the API failed; see $RUN_DIR/vite.log"; exit 1; }
echo "Web ready: $WEB_URL (proxying /api to $API_URL)"
[ "$DEV_AUTO_SIGNIN" = true ] && echo "Dev auto sign-in on: opens as the demo creator; switch role bottom left (DEV_AUTO_SIGNIN=false to turn off)"
