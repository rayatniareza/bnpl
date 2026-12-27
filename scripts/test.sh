#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -x .dotnet/dotnet ]]; then export DOTNET_ROOT="$PWD/.dotnet" PATH="$PWD/.dotnet:$PATH"; fi
dotnet restore backend/RY.slnx --locked-mode
bash scripts/test-generator.sh
dotnet build backend/RY.slnx --no-restore -c Release
# Testcontainers defaults may exceed older Docker Desktop servers.
server_api=$(docker version --format '{{.Server.APIVersion}}')
export DOCKER_API_VERSION=${DOCKER_API_VERSION:-$server_api}
dotnet test backend/RY.slnx --no-build -c Release --logger trx -m:1
pnpm install --frozen-lockfile
pnpm typecheck
pnpm lint
pnpm test
pnpm build
for key in API_PORT CUSTOMER_PORT MERCHANT_PORT GATEWAY_PORT BACKOFFICE_PORT VITE_API_URL; do
  if [[ -z ${!key:-} && -r .env ]]; then
    value=$(cut -d '#' -f1 .env | grep "^$key=" | cut -d= -f2-)
    if [[ -n $value ]]; then export "$key=$value"; fi
  fi
done
export VITE_API_URL=${VITE_API_URL:-http://localhost:${API_PORT:-8080}}
pnpm e2e
