#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ ${1:-} != --synthetic ]]; then
  printf 'Usage: bash scripts/prepare-bnpl-demo.sh --synthetic\n' >&2
  exit 2
fi

# Do not seed the default development database, even if it is running locally.
if [[ ${COMPOSE_PROJECT_NAME:-} != ry-bnpl-demo ]]; then
  printf 'Use the separate ry-bnpl-demo Compose project (see docs/demo/RY-BNPL-owner-walkthrough.md).\n' >&2
  exit 2
fi
for key in API_PORT CUSTOMER_PORT MERCHANT_PORT GATEWAY_PORT BACKOFFICE_PORT; do
  case ${!key:-} in
    ''|*[!0-9]*) printf 'Set %s to the dedicated demo port.\n' "$key" >&2; exit 2 ;;
  esac
done
if [[ $API_PORT == 8080 || $CUSTOMER_PORT == 5173 || $MERCHANT_PORT == 5174 || $GATEWAY_PORT == 5175 || $BACKOFFICE_PORT == 5176 ]]; then
  printf 'The demo requires alternate host ports.\n' >&2
  exit 2
fi
export VITE_API_URL="http://localhost:$API_PORT"
expected=$(docker compose port api 8080)
[[ $expected == "127.0.0.1:$API_PORT" ]] || { printf 'The API port does not belong to the demo project.\n' >&2; exit 2; }
docker compose exec -T api bash -c 'test "$ASPNETCORE_ENVIRONMENT" = Development && test "$DevelopmentAuth__Enabled" = true'
umask 077
mkdir -p artifacts
if [[ -f artifacts/bnpl-demo/access.json ]]; then
  printf 'Synthetic prerequisites already prepared. Private access file: artifacts/bnpl-demo/access.json.\n'
  exit 0
fi
if ! mkdir artifacts/bnpl-demo; then
  printf 'A preparation is running or did not finish. Inspect its records before retrying; no data was removed.\n' >&2
  exit 1
fi
RY_BNPL_DEMO=prepare-local pnpm exec playwright test -c frontend/playwright.demo.config.ts
printf 'Private access file: artifacts/bnpl-demo/access.json. Rotate the merchant password at first login.\n'
