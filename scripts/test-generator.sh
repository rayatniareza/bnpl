#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export PATH="$PWD/.dotnet:$PATH"
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT
mkdir -p "$scratch/scripts" "$scratch/backend/src/Modules" "$scratch/backend/src/BuildingBlocks/RY.SharedKernel"
cp -R scripts/create-module.sh scripts/module-template "$scratch/scripts/"
cp Directory.*.props global.json "$scratch/"
cp backend/src/BuildingBlocks/RY.SharedKernel/*.{cs,csproj} "$scratch/backend/src/BuildingBlocks/RY.SharedKernel/"
cd "$scratch"
dotnet new sln -n RY -o backend
./scripts/create-module.sh Inventory
project=backend/src/Modules/Inventory/RY.Inventory
test ! -d "$project/Infrastructure/Migrations"
if grep -ERi 'identity|customers|authentication|sample' "$project"; then exit 1; fi
grep -q 'namespace RY.Inventory.Domain;' "$project/Domain/InventoryId.cs"
grep -q 'Schema = "inventory"' "$project/InventoryModule.cs"
grep -q 'RY.SharedKernel.csproj' "$project/RY.Inventory.csproj"
dotnet build backend/RY.slnx -c Release
