#!/usr/bin/env bash
# Stops the host API (5078) and Vite ($WEB_PORT, default 5099) that start.sh launched. Leaves the MySQL and Redis containers running
# (stop them with `docker compose stop mysql redis`; never `down -v`, it deletes the data volumes).
set -uo pipefail
# Same port resolution as start.sh: the environment first, then WEB_PORT from .env, then 5099. Only that one line of
# .env is read, so this script never loads secrets it doesn't need.
if [ -z "${WEB_PORT:-}" ] && [ -f .env ]; then
  WEB_PORT="$(grep -E '^WEB_PORT=' .env | tail -1 | cut -d= -f2- | tr -d "\r\"' ")"
fi
WEB_PORT="${WEB_PORT:-5099}"
for port in 5078 "$WEB_PORT"; do
  powershell.exe -NoProfile -Command "\$c = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1; if (\$c) { Stop-Process -Id \$c.OwningProcess -Force; 'stopped port $port' } else { 'nothing on port $port' }"
done
