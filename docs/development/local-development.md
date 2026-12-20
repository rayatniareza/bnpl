# Local development

Use the repository root in Bash on macOS, Linux or WSL2 with Docker integration. Ensure Docker is running with Compose v2.18+ and that curl and OpenSSL are installed. Allow access to Docker Hub, Microsoft Container Registry, NuGet and npm. The system needs ports 5173 through 5176, 8080 and 5432 free on loopback.

1. Run `./scripts/setup.sh`. Keep the generated `.env` private and backed up with the local volume. Use plain unquoted key=value lines and hex passwords. If a port is busy edit that host port and rerun setup. Leave origin overrides empty for derived localhost defaults.
2. Run `./scripts/dev.sh`. PostgreSQL initializes a named volume once. The migration job must exit successfully before API startup. Startup probes readiness before serving clients. Use `docker compose ps -a` and `docker compose logs api migrate` to diagnose. Never share unredacted config output.
3. Use the [local addresses](../../README.md). Check `/health/live` for the process and `/health/ready` for PostgreSQL. Inspect `/swagger/v1/swagger.json` for OpenAPI. `DIAGNOSTICS_ENABLED=false` disables development Swagger and module diagnostics. The browser only needs `VITE_API_URL`, an origin, never secrets. Optional Redis is not used by the API.
4. Run `./scripts/migrate.sh` for pending local migrations, including after updating a branch. If history differs from the model, investigate before making changes. Do not delete the volume or edit applied migrations. Inspect tables using `docker compose exec postgres psql -U ry_dev -d ry` then `\dt identity.*` and `\dt customers.*`.
5. Run `./scripts/stop.sh` to stop without dropping data. Local Compose is not a production deployment. On Windows run these commands inside WSL, not native PowerShell.

## Native editing

For live edits instead of image rebuilds, stop the full stack first. Install the SDK from `global.json` (a local `.dotnet` install also works if you export `DOTNET_ROOT=$PWD/.dotnet` and prepend it to PATH), Node 24 and `npm install -g pnpm@10.28.2`. Use separate terminals for each long-running command:

```sh
./scripts/setup.sh
docker compose up -d --wait postgres
dotnet restore backend/RY.slnx --locked-mode
dotnet tool restore
./scripts/api.sh migrate
./scripts/api.sh watch
```

```sh
pnpm install --frozen-lockfile
pnpm --filter @ry/customer dev
pnpm --filter @ry/merchant dev
pnpm --filter @ry/gateway dev
pnpm --filter @ry/backoffice dev
```

For custom native ports pass `--port <port>` and export `VITE_API_URL` in the relevant terminal. Ctrl+C each native service before `./scripts/stop.sh`. Only use a local development database with `scripts/api.sh`. For a model change, for example:

```sh
./scripts/api.sh ef migrations add AddIdentityIndex -p backend/src/Modules/Identity/RY.Identity -s backend/src/Host/RY.Api -c IdentityDbContext -o Infrastructure/Migrations
```

Replace Identity with Customers throughout for that context. Mark generated migrations internal to preserve the module export boundary. Review Up, Down, snapshot and generated SQL before applying. Do not create a migration without a corresponding change.
