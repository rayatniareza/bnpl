#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
challenge=${1:-}
if [[ -z $challenge ]]; then read -rp 'Challenge ID: ' challenge; fi
exec docker compose exec -T -e Logging__LogLevel__Default=Critical api dotnet RY.Api.dll --dev-otp "$challenge"
