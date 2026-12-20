#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export PATH="$PWD/.dotnet:$PATH"
name=${1:-}
if [[ $# != 1 || ! $name =~ ^[A-Z][A-Za-z0-9]{1,48}$ ]]; then
  printf 'Usage: %s PascalCaseModuleName\n' "$0" >&2
  exit 2
fi
schema=$(printf '%s' "$name" | tr '[:upper:]' '[:lower:]')
modules=backend/src/Modules
source_dir=scripts/module-template
dest=$modules/$name/RY.$name
for dir in "$modules"/*; do
  if [[ $(basename "$dir" | tr '[:upper:]' '[:lower:]') == "$schema" ]]; then
    printf 'Module already exists: %s\n' "$dir" >&2
    exit 1
  fi
done
dotnet --version
mkdir "$modules/$name"
mkdir -p "$dest"/{Domain,Application,Infrastructure}
for path in RY.Sample.csproj Domain/SampleId.cs Application/ISampleStore.cs \
  Infrastructure/SampleDbContext.cs SampleModule.cs; do
  sed -e "s/Sample/$name/g" -e "s/sample/$schema/g" "$source_dir/$path.in" > "$dest/${path//Sample/$name}"
done
dotnet sln backend/RY.slnx add "$dest/RY.$name.csproj"
printf '%s\n' \
  "Register ${name}Module.Register and ${name}Module.MigrateAsync in RY.Api/ModuleRegistry.cs." \
  "Move $name from Planned to All with schema '$schema' and status Foundation." \
  "Then, using development settings, run:" \
  "dotnet ef migrations add InitialSchema -p $dest -s backend/src/Host/RY.Api -c ${name}DbContext -o Infrastructure/Migrations" \
  'Make the generated migration class internal, ensure the schema in Up, review SQL and run dotnet test backend/RY.slnx.'
