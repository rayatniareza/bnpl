#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
./scripts/setup.sh
command -v curl >/dev/null
trap 'docker compose ps -a >&2' ERR
docker compose up --build -d
check() {
  local url attempt
  url="http://localhost:$(docker compose port "$1" "$2" | cut -d: -f2)${3:-/}"
  for ((attempt=1; attempt<=45; attempt++)); do
    if curl --max-time 5 -fsL "$url" -o /dev/null; then
      printf '%-14s %s\n' "$1" "$url"
      return 0
    fi
    sleep 2
  done
  printf 'Readiness failed: %s\n' "$url" >&2
  return 1
}
check api 8080 /health/ready
check api 8080 /api/v1/system/info
for app in customer merchant gateway backoffice; do check "$app" 5173; done
