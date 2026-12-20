#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
./scripts/setup.sh
docker compose up -d --wait postgres
docker compose run --build --no-deps --rm migrate
