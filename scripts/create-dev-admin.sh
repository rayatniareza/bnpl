#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
username=${1:-ry.owner}
if [[ -t 0 ]]; then
  read -rsp 'Temporary password (12+ characters, upper/lower/digit/symbol): ' password
  printf '\n' >&2
  printf '%s\n' "$password" | docker compose exec -T api dotnet RY.Api.dll --create-dev-admin "$username"
else
  exec docker compose exec -T api dotnet RY.Api.dll --create-dev-admin "$username"
fi
