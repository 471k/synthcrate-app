#!/usr/bin/env bash
# Stops the host API (5078) and Vite ($WEB_PORT, default 5199) that start.sh launched. Leaves the MySQL and Redis containers running
# (stop them with `docker compose stop mysql redis`; never `down -v`, it deletes the data volumes).
set -uo pipefail
WEB_PORT="${WEB_PORT:-5199}"
for port in 5078 "$WEB_PORT"; do
  powershell.exe -NoProfile -Command "\$c = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1; if (\$c) { Stop-Process -Id \$c.OwningProcess -Force; 'stopped port $port' } else { 'nothing on port $port' }"
done
