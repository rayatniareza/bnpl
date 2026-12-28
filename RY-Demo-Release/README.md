# RY Demo Release

For restricted synthetic demonstrations only. No target deployment has been performed. The Linux x86-64 (`linux/amd64`) appliance uses `ry-demo-web:1.0.0` (Nginx 1.28.2 and four production frontend builds), `ry-demo-api:1.0.0` (ASP.NET Core 10), and `ry-demo-db:17.10` (PostgreSQL 17.10). The target needs Docker Engine **28 or later** (for isolation of loopback-published ports), Docker Compose v2 with `up --wait`, and existing host Nginx and TLS certificates. No registry, source tree, Node.js or .NET SDK is required on the server. Replace the documentation-only domain names and CIDRs. Use four distinct names under one demo domain at standard HTTPS port 443.

The existing API requires Development mode for its synthetic OTP, KYC, simulation, and migration paths. Diagnostics and Swagger are disabled. The API and database have no published ports and are on an internal network; no real providers or external credentials are configured. Never expose the development API separately or grant access from the general internet. Do not use shared Docker access as an access-control boundary: Docker administrators can reach demo data and development OTPs.

## First installation

Extract `RY-Demo-Release.tar.gz` into a new directory and run the following from the extracted `RY-Demo-Release/`. On a fresh install, first verify that `docker compose ls -a` does not show another project called `ry-demo`. Use a free loopback port other than 80 or 443. Do not use another application's database or existing volumes.

```console
uname -m
sha256sum -c SHA256SUMS
docker image load -i ry-demo-images.tar.gz
umask 077
cp -n .env.example .env
chmod 600 .env
openssl rand -hex 32
${EDITOR:-vi} .env
docker compose -p ry-demo --env-file .env config --quiet
docker compose -p ry-demo --env-file .env config --images
```

Put the generated hex value in `RY_DB_PASSWORD`; do not store it in shell history or version control. Use letters, digits and underscores for the database name/user, and use hex for the password to avoid connection-string and Compose escaping. Set the four bare DNS names and the port, and leave the image versions as supplied. Keep `.env` private; full output from `docker compose config` would contain the database password. Changing the password in `.env` does not change it in an initialized PostgreSQL volume.

Start the database, apply the existing migrations, then start the application. Review each result before proceeding. API readiness checks PostgreSQL connectivity, not whether all migrations have been applied.

```console
docker compose -p ry-demo --env-file .env up -d --wait --no-build --pull never db
docker compose -p ry-demo --env-file .env run --rm --no-deps api --migrate
docker compose -p ry-demo --env-file .env up -d --wait --no-build --pull never
docker compose -p ry-demo --env-file .env ps
docker compose -p ry-demo --env-file .env logs --tail 100 web api db
docker compose -p ry-demo --env-file .env exec -T api curl --fail http://127.0.0.1:8080/health/ready
docker stats --no-stream ry-demo-web-1 ry-demo-api-1 ry-demo-db-1
```

## Existing Nginx

Review `nginx/ry-demo.conf` against the server's currently active HTTPS and include configuration. In a separate RY-only copy, replace all four placeholder names (including both gateway header values), certificate/key paths, guest and Backoffice IP allowlists, and both loopback upstream ports if changed. The certificate must cover all four names. Add DNS records for the names using the server's public IP; add IPv6 DNS only if that path is configured and filtered. Use `nginx -T` locally on the server to confirm the `http` include path and check for naming conflicts; do not share its output. Example for an existing `/etc/nginx/conf.d/*.conf` include:

```console
${EDITOR:-vi} nginx/ry-demo.conf
sudo install -m 0644 nginx/ry-demo.conf /etc/nginx/conf.d/ry-demo.conf
sudo nginx -t
```

Do not overwrite an existing file without reviewing it. Only after a successful test, the owner can apply the change:

```console
sudo nginx -s reload
curl --fail https://customer.demo.example.invalid/health/ready
```

Use the real hostname in the check. Check each landing page from an authorized address and confirm `403` from an address outside its allowlist, including that a guest-only address cannot load Backoffice. Use the existing host's certificate management. These vhosts assume host Nginx directly sees the client IP; if it is behind a trusted proxy, review the existing `real_ip` configuration before relying on IP rules. Permit the web port only on loopback; do not forward it at the router or relax this binding. No HTTP Basic Auth is used. Browser sessions use cookies and CSRF tokens, and merchant integration retains its Bearer header. Keep the four origins distinct: the local web proxy sends private endpoints only through the corresponding application route. API and checkout origins are set by the HTTPS vhost, so hostname changes do not require rebuilding.

## Demo provisioning

Follow [DEMO-ACCOUNTS.md](DEMO-ACCOUNTS.md). It uses the existing developer commands and application workflows, not direct writes to the database. Provision only after enabling the TLS allowlists. No pre-seeded people, accounts, credentials or transactional history are in the archive.

## Stop and update

Stop only this project; `stop` does not remove volumes. Review a new release's compatibility notes and take a backup before updating. During an update keep the demo inaccessible via its four vhosts, then stage the new release separately, verify its checksums and load its archive. Copy only the reviewed environment values to the new `.env`, update the version values to match the verified images, and use the same project name and database settings. For a compatible release using PostgreSQL major 17:

```console
docker compose -p ry-demo --env-file .env stop web api
```

From the new release directory:

```console
sha256sum -c SHA256SUMS
docker image load -i ry-demo-images.tar.gz
docker compose -p ry-demo --env-file .env config --quiet
docker compose -p ry-demo --env-file .env up -d --wait --no-build --pull never db
docker compose -p ry-demo --env-file .env run --rm --no-deps api --migrate
docker compose -p ry-demo --env-file .env up -d --wait --no-build --pull never
docker compose -p ry-demo --env-file .env ps
```

Review Nginx changes if any. Do not roll back an API across incompatible migrations without restoring its matching database backup. A PostgreSQL major upgrade needs a separate reviewed migration, not merely a new image tag. To stop the entire stack without removing data:

```console
docker compose -p ry-demo --env-file .env stop
```

## Backup and restore

Use the names in your `.env` instead of `ry_demo` if changed. Run from the release directory, use new private filenames for each backup, and keep the artifacts outside the release. Block new guest traffic first. The backup covers the single database (including Ledger and development document storage) and the separate ASP.NET Core key ring. Treat both as sensitive. Do not mix them with a production backup.

```console
umask 077
docker compose -p ry-demo --env-file .env stop web api
docker compose -p ry-demo --env-file .env exec -T db pg_dump -U ry_demo -d ry_demo -Fc > ../ry-demo-db.backup
docker compose -p ry-demo --env-file .env run --rm -T --no-deps --entrypoint tar api -C /app/keys -czf - . > ../ry-demo-keys.tar.gz
docker compose -p ry-demo --env-file .env exec -T db pg_restore -l < ../ry-demo-db.backup
tar -tzf ../ry-demo-keys.tar.gz
docker compose -p ry-demo --env-file .env up -d --wait --no-build --pull never
```

For a restore, confirm the database name, image versions and Compose project. Take a separate current backup before replacing anything. Keep web and API stopped. Prefer an empty, freshly initialized RY demo database with matching versions; on the matching original database, the `--clean --if-exists` restore below replaces objects present in the dump in one transaction. Do not use it to reverse a schema upgrade if extra objects remain. Restore only trusted key archives produced by the backup command. If restoring over an existing key ring, keys not in the archive are not removed; ask users to sign in again and handle key revocation separately if credentials were compromised.

```console
docker compose -p ry-demo --env-file .env stop web api
docker compose -p ry-demo --env-file .env up -d --wait --no-build --pull never db
docker compose -p ry-demo --env-file .env exec -T db pg_restore -U ry_demo -d ry_demo --clean --if-exists --exit-on-error --single-transaction --no-owner --no-acl < ../ry-demo-db.backup
docker compose -p ry-demo --env-file .env run --rm -T --no-deps --entrypoint tar api -C /app/keys -xzf - < ../ry-demo-keys.tar.gz
docker compose -p ry-demo --env-file .env up -d --wait --no-build --pull never
docker compose -p ry-demo --env-file .env ps
```

Before allowing access, check readiness, sign in, verify restored records and run the Ledger integrity check in Backoffice. Do not repair discrepancies by editing financial records in SQL.
