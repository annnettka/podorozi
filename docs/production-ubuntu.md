# PoDorozi: native Ubuntu 24.04 deployment

For the request conversation migration and its rollback compatibility boundary, read [the driver offer sprint runbook](driver-offer-sprint.md) before deploying or rolling back that version.

This runbook deploys the existing API and React application at **https://podorozi.online**. It uses the existing PostgreSQL 16 installation, `/opt/podorozi/api`, and `/var/www/podorozi`. Nothing in the publish script connects to the VPS, uploads data, starts Docker, or deploys remotely. Run the server commands yourself after review.

The API publish is framework-dependent .NET 10 for Linux, without a bundled runtime or Windows apphost. The server needs ASP.NET Core Runtime **10**, kept on the current security patch. Node/npm and the .NET SDK are needed on the build computer only. The examples target `linux-x64`; use `linux-arm64` only if the VPS reports `aarch64` rather than `x86_64` from `uname -m`.

## Windows: tests, publish and transfer

Use PowerShell 7. The repository-local EF tool is pinned in `.config/dotnet-tools.json`. Builds do not apply migrations. The release script explicitly sets Production and a deliberately unusable design-time connection, so SQL generation cannot accidentally use Development User Secrets or change a database.

```powershell
Set-Location E:\Sites\podorozi\podorozi
dotnet tool restore

$ReleaseId = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$TelegramAppUrl = Read-Host 'Public https://t.me/<bot>/<app> URL (empty if no direct app link)'
.\scripts\deployment\Publish-Production.ps1 -Runtime linux-x64 -ReleaseId $ReleaseId -TelegramAppUrl $TelegramAppUrl -RunTests
# Optional public parameters: -SupportUrl https://t.me/<support> -MapTileUrl https://<provider>/{z}/{x}/{y}.png
```

The backend test step skips PostgreSQL integration cases unless `PODOROZI_TEST_POSTGRES` names an **isolated test PostgreSQL server** whose login can create fixture databases. Set it securely in your test environment and rerun for the full suite. Do not point test tooling at production. Fixture databases have unique `podorozi_test_*` names; application databases are not reset. `-RunTests` runs backend tests and frontend tests; without it publishing does not certify tests have run. Frontend dependencies and builds run in `.local/production-build/<ReleaseId>/frontend`, keeping the active development Vite process and its native modules untouched.

Output: `.local/production/<ReleaseId>.tar.gz` plus `.sha256`, and an unpacked release for inspection. It contains `api/`, `web/`, `migrations.sql`, `MIGRATIONS.txt`, `release.json`, `SHA256SUMS`, `ops/`, and this runbook. It contains **no database dump**, users, bookings, User Secrets, `.env` files, Development settings, or Data Protection keys. EF migrations contain only required public location reference seeds; they do not seed people/trips/bookings. No frontend change is required for API URLs: the existing client uses `/api/v1/...`, same-origin cookies and `X-PoDorozi: 1` for mutations.

Release builds ignore local frontend dotenv files. Only the explicit public build parameters are supplied; unexpected process `VITE_*` variables are rejected. Never supply a bot token, database password or other secret as a `VITE_*` variable. Existing development workflows and UI remain unchanged.

Review the generated `migrations.sql`, particularly changes after the production database's current migration. The script is idempotent and goes **forward from 0 to the current migration only**. It does not contain `Down` migrations. `release.json` records the Git revision and whether local changes existed. Commit/review intended source changes before the final production build; checksums establish integrity, not a signed release identity.

Transfer with your actual SSH login; confirm the VPS SSH host key through your provider before accepting it:

```powershell
$VpsUser = Read-Host 'Existing VPS SSH login'
$Bundle = Join-Path (Get-Location) ".local\production\$ReleaseId.tar.gz"
scp $Bundle "$Bundle.sha256" "${VpsUser}@podorozi.online:~/"
if ($LASTEXITCODE) { throw 'Transfer failed' }
ssh "${VpsUser}@podorozi.online"
```

The remaining commands run in that Ubuntu SSH session. Do not paste database credentials or bot tokens into shell commands or send them to this chat.

## Ubuntu: inspect and stage the release

```bash
uname -m
/usr/bin/dotnet --list-runtimes
psql --version
nginx -v
pg_lsclusters
sudo ss -ltnp
sudo ufw status verbose
ls -ld /opt/podorozi/api /var/www/podorozi
sudo systemctl list-units --type=service --all 'podorozi*'

read -r -p 'Release ID printed on Windows: ' RELEASE_ID
[[ "$RELEASE_ID" =~ ^[a-zA-Z0-9][a-zA-Z0-9_-]{0,70}$ ]] || exit 1
cd "$HOME"
sha256sum -c "$RELEASE_ID.tar.gz.sha256" || exit 1
umask 077
STAGING=$(mktemp -d "$HOME/podorozi-upload.XXXXXX")
tar -xzf "$RELEASE_ID.tar.gz" -C "$STAGING"
RELEASE="/opt/podorozi/releases/$RELEASE_ID"
sudo test ! -e "$RELEASE" || { echo 'Release already exists; use a new ID'; exit 1; }
sudo install -d -o root -g root -m 0755 "$RELEASE"
sudo cp -a "$STAGING/." "$RELEASE/"
sudo chown -R root:root "$RELEASE"
sudo find "$RELEASE" -type d -exec chmod 0755 {} +
sudo find "$RELEASE" -type f -exec chmod 0644 {} +
(cd "$RELEASE" && sha256sum -c SHA256SUMS) || exit 1
less "$RELEASE/migrations.sql"
```

Ensure `curl`, `python3`, `certbot`, the PostgreSQL 16 client and Nginx are installed. The scripts use Bash, coreutils, `flock`, `runuser`, `systemd-run` and `ss`, available on standard Ubuntu 24.04. If needed: `sudo apt-get update` then `sudo apt-get install curl python3 certbot`. Do not reinstall PostgreSQL, initialize a cluster or create a replacement database for an existing deployment.

Confirm A/AAAA DNS records point to this VPS; remove or correct an unrelated AAAA record. Allow inbound HTTPS/443 and HTTP/80 for ACME, and retain your actual SSH port. Do not expose 5000, 5432 or OSRM. Review existing firewall rules before changing them; the scripts do not modify UFW or PostgreSQL networking.

## One-time identity, secrets and persistent state

Use a dedicated service account, separate from the SSH administrator:

If `podorozi-api` already exists, verify it has only its own group, a non-root UID/GID, `/var/lib/podorozi` as home and a disabled login shell. Do not reuse an administrator account or grant this user sudo/Docker membership. The deploy preflight rejects privileged identities and existing systemd drop-ins that could override the bind/security settings.

```bash
if ! id podorozi-api >/dev/null 2>&1; then
  sudo useradd --system --user-group --home-dir /var/lib/podorozi --no-create-home --shell /usr/sbin/nologin podorozi-api
fi
sudo install -d -o root -g root -m 0700 /etc/podorozi /var/backups/podorozi
sudo install -d -o podorozi-api -g podorozi-api -m 0700 /var/lib/podorozi /var/lib/podorozi/keys
# First setup only; never overwrite an existing api.env on subsequent deployments.
if ! sudo test -e /etc/podorozi/api.env; then
  sudo install -o root -g root -m 0600 "$RELEASE/ops/api.env.example" /etc/podorozi/api.env
fi
```

Select the **existing, dedicated PoDorozi database**, not a database shared with another application. PostgreSQL is expected at the local Unix socket `/var/run/postgresql`, port 5432; API connections use loopback port 5432. Migration and backup commands use the local `postgres` DBA through peer authentication. This privileged identity is never configured in the API. Remote databases or another cluster/port require an explicit runbook/script review; the preflight refuses them.

```bash
read -r -p 'Existing PoDorozi PostgreSQL database name: ' DB
[[ "$DB" =~ ^[a-zA-Z_][a-zA-Z0-9_]{0,62}$ ]] || exit 1
RUNTIME_ROLE=podorozi_app
sudo -u postgres psql -X --dbname="$DB" --set=ON_ERROR_STOP=1 --set=runtime_role="$RUNTIME_ROLE" <<'SQL'
SELECT format('CREATE ROLE %I LOGIN', :'runtime_role')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'runtime_role') \gexec
GRANT CONNECT ON DATABASE :"DBNAME" TO :"runtime_role";
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
SQL
# Password is prompted privately, not placed in shell history or a command argument.
sudo -u postgres psql -X --dbname="$DB" -c '\password podorozi_app'
sudoedit /etc/podorozi/api.env
sudo chown root:root /etc/podorozi/api.env
sudo chmod 0600 /etc/podorozi/api.env
```

Set `ConnectionStrings__DefaultConnection` to this database and runtime role with its actual password, and `Telegram__BotToken` to the token for the production bot. The exact .NET configuration key is **`Telegram:BotToken`**; Development User Secrets are not loaded in Production. Keep `Maximum Pool Size=20` and `Include Error Detail=false`. `Telegram__BotUsername` is public metadata. Enable `Telegram__NotificationsEnabled=true` only when this bot and notification delivery have been reviewed. Set `AccountDeletion__AdministratorUserIds__0` to the real internal account UUID after the administrator signs in; never authorize by a client-supplied Telegram ID.

`api.env` uses **systemd EnvironmentFile syntax**, not Bash. Single-quoted values preserve `$`, semicolons and spaces. A value containing a literal single quote needs correctly escaped double-quoted systemd syntax. Never `source` this file or run `set -x`, `printenv`, `systemctl show ... Environment`, or commands that display credentials. Do not copy it into a release directory. The deployment scripts reject placeholders, duplicate keys, and attempts to override the unit's environment/host/key-path settings through this file. A separate one-shot API preflight loads it via systemd, checks the configured database/role against deployment arguments, and verifies actual database authentication without printing secrets, starting workers, or changing data.

The runtime role must not own the database/tables/schema, inherit privileged roles, create schema objects, or have superuser/CREATEDB/CREATEROLE/REPLICATION/BYPASSRLS attributes. Use a fresh restricted role if an existing role is an owner; do not change ownership blindly. Deployment grants runtime CRUD on application tables and read/usage on sequences after migration, while denying migration-history writes. Reviewed SQL runs as the DBA because DDL requires ownership. All application tables live in the dedicated database's public schema; do not use this grant procedure on a shared database.

Before replacing an existing deployment, identify its Data Protection key location and back it up. If it already uses a key ring, copy those keys to `/var/lib/podorozi/keys` and verify a restore before cutover. This iteration explicitly uses application name `PoDorozi`. If an older deployment introduced other protected payloads with a different application discriminator, reconcile that before cutover: copying key files alone cannot preserve those payloads. The key directory remains outside all releases and is writable only by `podorozi-api` (0700, files created with umask 0077). Filesystem key persistence on Linux **does not encrypt keys at rest**; encrypt off-server backups and use encrypted storage according to your server policy. The current session implementation uses opaque, revocable tokens hashed in PostgreSQL; it does not rely on Data Protection for session-token encryption. Keep both the database and keys when deploying/rolling back.

Install the service definition, but do not start it before migration:

```bash
sudo install -o root -g root -m 0644 "$RELEASE/ops/podorozi.service" /etc/systemd/system/podorozi.service
sudo systemd-analyze verify /etc/systemd/system/podorozi.service
sudo systemctl daemon-reload
```

Kestrel listens only at `127.0.0.1:5000`. Production, host allowlisting, HTTPS port, trusted loopback proxy and persistent key settings are in the unit. The user has a read-only filesystem except its state directory and private temp directory. There are no Linux capabilities. .NET JIT-compatible hardening avoids `MemoryDenyWriteExecute`. Limits: 640 MiB memory high watermark, 768 MiB hard limit, no service swap, 75% of one CPU, 128 tasks, bounded restart attempts. Measure these limits under your load. On the planned 4 GB VPS, separately budget PostgreSQL, the OS and optional OSRM; this unit cannot constrain an unrelated PostgreSQL/OSRM process or guarantee whole-host memory availability.

## Nginx and TLS

Back up the existing Nginx configuration and check enabled sites for a duplicate `server_name podorozi.online`. Do not overwrite another application's site or remove unrelated defaults. If a current site for this domain has a different filename, update that existing site's activation so only one domain configuration is enabled. Bootstrap HTTP is needed **only if this domain has no valid certificate**:

```bash
NGINX_BACKUP="/var/backups/podorozi/nginx-$(date -u +%Y%m%dT%H%M%S).tar.gz"
sudo tar -czf "$NGINX_BACKUP" -C /etc nginx
sudo chmod 0600 "$NGINX_BACKUP"
ls -l /etc/nginx/sites-enabled
sudo install -d -o root -g root -m 0755 /var/www/letsencrypt

if ! sudo test -f /etc/letsencrypt/live/podorozi.online/fullchain.pem; then
  sudo install -o root -g root -m 0644 "$RELEASE/ops/nginx-bootstrap.conf" /etc/nginx/sites-available/podorozi
  sudo ln -sfn /etc/nginx/sites-available/podorozi /etc/nginx/sites-enabled/podorozi
  sudo nginx -t && sudo systemctl reload nginx
  read -r -p 'ACME account email: ' ACME_EMAIL
  sudo certbot certonly --webroot -w /var/www/letsencrypt -d podorozi.online --cert-name podorozi.online --email "$ACME_EMAIL" --agree-tos --no-eff-email
fi
sudo test -f /etc/letsencrypt/live/podorozi.online/privkey.pem || exit 1
# Import older chunks before switching an existing frontend to the shared asset root.
if sudo test -d /var/www/podorozi/assets; then
  sudo bash -c 'source "$1/common.sh"; install_assets /var/www/podorozi/assets' _ "$RELEASE/ops"
fi
sudo install -o root -g root -m 0644 "$RELEASE/ops/nginx.conf" /etc/nginx/sites-available/podorozi
sudo ln -sfn /etc/nginx/sites-available/podorozi /etc/nginx/sites-enabled/podorozi
sudo nginx -t && sudo systemctl reload nginx
sudo install -o root -g root -m 0755 "$RELEASE/ops/certbot-renew-hook.sh" /etc/letsencrypt/renewal-hooks/deploy/podorozi-nginx
sudo certbot renew --dry-run
```

The TLS site serves React, preserves `/api/v1/...` when proxying, returns upstream API errors instead of SPA HTML, and redirects HTTP to the canonical HTTPS domain. Nginx overwrites forwarded protocol/client-IP headers and supplies a fixed public Host. Kestrel trusts only the local proxy; no global forwarded-header trust or broad CORS is introduced. Preserve cookie attributes; do not add proxy cookie rewrites. Secure `__Host-`/HttpOnly/SameSite=None/Partitioned cookies support Telegram Web embeddings. CSRF requires the existing custom mutation header and same origin. Telegram signature/age checks and backend-derived identity remain intact; no demo authentication is added.

The config uses Ubuntu 24.04's Nginx 1.24-compatible `listen ... http2` syntax. It does not set frame-denying headers that would break Telegram Web. HSTS is scoped to this hostname, with no preload/subdomain commitment. Access logs omit query strings, cookies and request bodies; keep error logs out of debug mode. Review PostgreSQL/journal/proxy logging and retention on the server as well. Hashed assets are copied to `/var/www/podorozi-shared/assets` without overwriting collisions, so open tabs retain their older chunks during deployment and code rollback. HTML is never cached. Do not delete shared assets still referenced by retained releases/open clients.

## Controlled deployment and migrations

Verify the existing database migration history before approving SQL:

```bash
sudo -u postgres psql -X --dbname="$DB" -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId";'
# On a genuinely empty first production database this table does not yet exist.
cat "$RELEASE/MIGRATIONS.txt"
less "$RELEASE/migrations.sql"
```

Stop any **previous differently named API/worker services** identified during inspection; the script stops `podorozi.service` and refuses migration if another listener remains on port 5000. Ensure there are no other writers/workers running the old application. A short maintenance window is required. Existing account-deletion and routing-maintenance workers start only after migration; review queued deletion requests before first startup. No automatic migrations or demo seeding run at API startup.

After reviewing SQL, credentials, backup capacity and existing paths:

```bash
# First cutover only: explicitly preserve/adopt existing real API/frontend directories.
sudo bash "$RELEASE/ops/deploy.sh" "$RELEASE" "$DB" "$RUNTIME_ROLE" --reviewed-migrations --adopt-existing

# Subsequent release deployments use the same command without --adopt-existing:
# sudo bash "$RELEASE/ops/deploy.sh" "$RELEASE" "$DB" "$RUNTIME_ROLE" --reviewed-migrations

# Enable boot startup only after successful deployment checks.
sudo systemctl enable podorozi.service
sudo systemctl status podorozi.service --no-pager
sudo ss -ltnp 'sport = :5000'
curl --fail --show-error https://podorozi.online/health/live
curl --fail --show-error https://podorozi.online/api/v1/locations
curl --fail --show-error -I https://podorozi.online/profile
```

Deployment verifies CPU architecture, runtime, root ownership, the complete artifact checksum manifest and database identity. It rejects foreign/newer migration history and refuses a nonempty untracked database. It serializes operator commands with `flock`, checks conservative disk headroom, stops the API, makes a protected backup, then applies forward-only idempotent SQL with `ON_ERROR_STOP`, a session advisory lock, 15-second lock timeout and 5-minute statement timeout. An unknown schema or timeout is a stop condition, not permission to reset. SQL has per-migration transactions; on failure some earlier migrations may have committed. Inspect history and repair forward. The API remains stopped after a post-stop failure; no automatic restore or unsafe code rollback runs.

Successful deployment grants runtime permissions, switches `/opt/podorozi/api` and `/var/www/podorozi` to the immutable release's `api/` and `web/`, and starts the service. With explicit first adoption, entire prior real directories are moved into the protected backup as `previous-api-directory` and `previous-web-directory`; they are not deleted. Backup tarballs also preserve those contents. Do not keep secrets or writable application state in releases. The post-start checks verify liveness, real database reads and rejection of invalid Telegram data. They do not prove a genuine Telegram login or correct public DNS/TLS.

## Backup and rollback

Every deployment records a PostgreSQL custom-format dump, key ring if present, protected server configuration, prior API/frontend archives and prior resolved paths in `/var/backups/podorozi/<timestamp>-<release>`, mode 0700. Backup contents are checksummed and `pg_restore --list` is checked; this is **not a substitute for an isolated restore rehearsal**. Nginx is backed up separately before configuration changes. For an additional online transaction-consistent backup:

```bash
sudo bash "$RELEASE/ops/backup.sh" "$DB"
```

Arrange daily encrypted off-server backups, restricted access, capacity alerts and a verified restore rehearsal. Enforce a **maximum 30-day lifetime** for backups/logs containing personal data unless a documented lawful obligation requires longer retention; this is the existing [account-deletion policy](account-deletion.md), not an assertion that a legal obligation has been determined. The scripts do not provision encrypted remote storage, rotation or monitoring for you. Retain enough compatible code releases for rollback; static assets contain no user records and can be pruned when no retained release/client needs them. Never put backups in `/var/www` or an upload artifact.

For a schema-compatible **code-only** rollback to a previously deployed release:

```bash
read -r -p 'Previously deployed release ID: ' PREVIOUS_ID
[[ "$PREVIOUS_ID" =~ ^[a-zA-Z0-9][a-zA-Z0-9_-]{0,70}$ ]] || exit 1
PREVIOUS="/opt/podorozi/releases/$PREVIOUS_ID"
# Review compatibility with the CURRENT schema and account-deletion/privacy behavior.
sudo bash "$RELEASE/ops/rollback.sh" "$PREVIOUS" --schema-compatible
curl --fail --show-error https://podorozi.online/health/live
```

This preserves PostgreSQL, sessions, keys and shared history. It does not downgrade migrations. A release older than the deletion/authorization protections is not an acceptable rollback even if SQL columns appear compatible. On first adoption, a pre-existing deployment might lack a manifest; restore its protected code archives to an operator-reviewed recovery release or restore the preserved directories manually during downtime, using its original service definition. Do not point Nginx/API directly into the root-only backup directory.

Database restore is a separate disaster-recovery decision because it loses changes after the backup. Rehearse into a **new isolated database**, never over the live database:

```bash
read -r -p 'Absolute protected backup directory: ' BACKUP
sudo test -f "$BACKUP/database.dump" || exit 1
RESTORE_DB="podorozi_restore_$(date -u +%Y%m%d%H%M%S)"
sudo -u postgres createdb -- "$RESTORE_DB"
# Root opens the protected file; postgres consumes stdin without broader backup access.
sudo bash -c 'exec runuser -u postgres -- pg_restore --exit-on-error --no-owner --no-privileges --dbname="$1" < "$2/database.dump"' _ "$RESTORE_DB" "$BACKUP"
sudo -u postgres psql -X --dbname="$RESTORE_DB" -c 'SELECT count(*) AS locations FROM "Locations";'
sudo -u postgres psql -X --dbname="$RESTORE_DB" -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId";'
```

Before any restored database is exposed, reconcile deletion requests and completed erasures against the latest protected deletion/tombstone records (not merely the older backup). Otherwise a restore can resurrect personal data or expired GPS. Follow the deletion policy's recovery gate, rerun eligible erasures/retention cleanup, verify shared booking/trip integrity and runtime grants, then explicitly approve a cutover. If the current database is unrecoverable, obtain the most recent independent deletion ledger/backup; **the repository does not provide an off-server erasure ledger**. Without that evidence, do not claim recovery preserves all prior erasures. No command here drops, resets, cleans or overwrites the live database.

## Manual go-live checks and remaining dependencies

1. Verify public HTTPS without `curl -k`, certificate renewal, domain DNS, firewall and Nginx/systemd validation on Ubuntu. Check `/profile` SPA fallback and an unknown `/api/v1/...` returns an API 404 rather than HTML.
2. In **@BotFather**, use `/setmenubutton`, select the production bot, set its button label and URL to **`https://podorozi.online/`**. If using a named/direct Mini App, update that app's URL via `/myapps` as well. Use the same bot whose token is in protected configuration. Close and reopen the Mini App from its bot menu to obtain fresh `initData`.
3. Sign in inside Telegram, check your real profile, create/cancel a test transaction intentionally in production only if approved, then verify logout/session refresh and rejection of unauthenticated actions. Ordinary browser visits cannot manufacture Telegram authentication. Never paste/capture raw `initData`, tokens, session cookies or full secret configuration in logs/screenshots.
4. Check deletion status/admin access and worker monitoring against [the policy](account-deletion.md). Set the actual internal admin UUID privately; the default authorizes nobody. Confirm off-server backup retention and the erasure recovery gate before accepting real personal data.
5. **Routing dependency:** the prior OSRM recipe keeps its HTTP port unpublished on an internal Docker network. A native host API cannot resolve/reach that container by `http://osrm:5000`. This deployment deliberately leaves routing unconfigured until a reviewed private connectivity solution is supplied. Do not publish OSRM publicly or use the public demo router to hide this gap. Existing district/search/auth/bookings remain available; new road routes/ETA/live matching correctly report unavailable. See [OSRM operations](osrm-operations.md) for regional graph preparation and measured acceptance requirements. No graph/container has been verified for this native VPS topology.
6. Observe memory/CPU, PostgreSQL connection usage, service restart failures, notification backlog, overdue deletion requests, free disk, certificate expiry and backup/restore success. Production migrations/credentials/TLS/Telegram behavior and Linux service execution remain operator checks; preparing files on Windows does not prove VPS deployment succeeded.

The procedure follows Microsoft's [Linux/Nginx hosting guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/linux-nginx?view=aspnetcore-10.0). Explicit key persistence and directory permissions follow [Data Protection configuration](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0). Reviewed SQL with a separate migration identity follows [EF production migration guidance](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying); SQL scripts require an explicit deployment lock. The proxy preserves paths/headers according to [Nginx proxy documentation](https://nginx.org/en/docs/http/ngx_http_proxy_module.html).

## Local verification, 2026-10-28

Windows verification passed: framework-dependent `linux-x64` Release publish, production React build, **133 backend tests with PostgreSQL 16 and no skips**, and **83 frontend tests**. Production proxy tests cover trusted/untrusted forwarded HTTPS, verified Telegram identity, secure/HttpOnly/Partitioned cookies, CSRF and host filtering; key-ring tests cover reuse across service recreation. EF reports no pending model changes. Generated SQL was applied twice on an isolated PostgreSQL 16 database: all six migrations succeeded, 18 reference locations and zero users/trips/bookings were initially present, and a synthetic existing user survived reapplication. The exact deployment role/grant SQL was executed there: runtime reads succeeded and migration-history writes were denied. Only uniquely created local test databases/roles were removed.

PowerShell parsing and Bash syntax checks passed. The frontend build retains its existing large-chunk warning; no UI/business change was made to address it. Linux Nginx/systemd execution, real TLS/DNS/credentials, production migration/backup/rollback, off-server recovery, routing connectivity and a real Telegram production sign-in were **not** executed or verified. Run the server/go-live commands above yourself; no VPS was modified.
