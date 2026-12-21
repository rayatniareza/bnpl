#!/usr/bin/env bash
# Local hot reload alternative to the Compose API. Do not source arbitrary .env code.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -x .dotnet/dotnet ]]; then export DOTNET_ROOT="$PWD/.dotnet" PATH="$PWD/.dotnet:$PATH"; fi
while IFS='=' read -r key value; do
  case "$key" in
    POSTGRES_*|API_PORT|CUSTOMER_PORT|MERCHANT_PORT|GATEWAY_PORT|BACKOFFICE_PORT|CORS_ORIGINS|LOG_LEVEL|BUSINESS_TIME_ZONE|DIAGNOSTICS_ENABLED|DEVELOPMENT_AUTH_ENABLED|OTP_MAX_PER_IP|DOCUMENT_MAX_BYTES) export "$key=$value";;
  esac
done < .env
export ASPNETCORE_ENVIRONMENT=Development
export DevelopmentAuth__Enabled="${DEVELOPMENT_AUTH_ENABLED:-true}" Identity__Otp__MaxPerIp="${OTP_MAX_PER_IP:-60}"
export Browser__CustomerOrigin="http://localhost:$CUSTOMER_PORT" Browser__AdminOrigin="http://localhost:$BACKOFFICE_PORT"
export Browser__MerchantOrigin="http://localhost:$MERCHANT_PORT"
export Browser__GatewayOrigin="http://localhost:$GATEWAY_PORT"
export Documents__MaxBytes="${DOCUMENT_MAX_BYTES:-5242880}"
export ASPNETCORE_URLS="http://localhost:$API_PORT"
export ConnectionStrings__Postgres="Host=$POSTGRES_HOST;Port=$POSTGRES_PORT;Database=$POSTGRES_DB;Username=$POSTGRES_USER;Password=${POSTGRES_PASSWORD:?Run setup first}"
export Cors__Origins="${CORS_ORIGINS:-http://localhost:$CUSTOMER_PORT,http://localhost:$MERCHANT_PORT,http://localhost:$GATEWAY_PORT,http://localhost:$BACKOFFICE_PORT}"
export Diagnostics__Enabled="$DIAGNOSTICS_ENABLED" BusinessTimeZone="$BUSINESS_TIME_ZONE" Logging__LogLevel__Default="$LOG_LEVEL"
case "${1:-run}" in
  --create-dev-admin|--dev-otp) exec dotnet run --project backend/src/Host/RY.Api --no-launch-profile --no-build -- "$@" ;;
  run) exec dotnet run --project backend/src/Host/RY.Api --no-launch-profile --no-restore ;;
  watch) exec dotnet watch --project backend/src/Host/RY.Api run --no-launch-profile ;;
  migrate) exec dotnet run --project backend/src/Host/RY.Api --no-launch-profile --no-restore -- --migrate ;;
  ef) shift; exec dotnet ef "$@" ;;
  *) exit 2 ;;
esac
