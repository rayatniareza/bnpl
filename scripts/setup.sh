#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
docker compose version
docker info >/dev/null
if [[ ! -e .env ]]; then
  umask 077
  set -C
  secret=$(openssl rand -hex 32)
  while IFS= read -r line; do
    if [[ $line == POSTGRES_PASSWORD= ]]; then line="POSTGRES_PASSWORD=$secret"; fi
    printf '%s\n' "$line"
  done < .env.example > .env
fi
docker compose config -q
