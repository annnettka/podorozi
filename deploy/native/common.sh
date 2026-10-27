#!/usr/bin/env bash
# Shared functions; invoked by the operator scripts, never by application startup.
set -euo pipefail
umask 077
export PATH=/usr/sbin:/usr/bin:/sbin:/bin
export PGHOST=/var/run/postgresql PGPORT=5432
unset PGSERVICE PGSERVICEFILE PGUSER PGDATABASE PGPASSWORD PGOPTIONS
die() { printf '%s\n' "$*" >&2; exit 1; }
require_root() { [[ $EUID == 0 ]] || die 'Run with sudo.'; }
check_service_identity() {
    local entry service_uid service_gid service_home login_shell groups
    entry=$(getent passwd podorozi-api) || die 'Create the dedicated podorozi-api service account first.'
    IFS=: read -r _ _ service_uid service_gid _ service_home login_shell <<< "$entry"
    groups=$(id -nG podorozi-api)
    [[ $service_uid -gt 0 && $service_gid -gt 0 && $service_home == /var/lib/podorozi && $groups == podorozi-api ]] || die 'Service account must be separate, unprivileged and have only its own group.'
    [[ $login_shell == /usr/sbin/nologin || $login_shell == /bin/false ]] || die 'Service account must have interactive login disabled.'
    [[ $(systemctl show podorozi.service --property=User --value) == podorozi-api ]] || die 'Install the reviewed service definition and daemon-reload first.'
    [[ -z $(systemctl show podorozi.service --property=DropInPaths --value) ]] || die 'Review/remove existing service drop-ins before deployment; they may override bind/security settings.'
}
lock_deployment() { exec 9>/run/lock/podorozi-deployment.lock; flock -n 9 || die 'Another deployment/backup is running.'; }
validate_database() {
    [[ $1 =~ ^[a-zA-Z_][a-zA-Z0-9_]{0,62}$ ]] || die 'Use the existing PostgreSQL database name (plain identifier).';
    [[ $(runuser -u postgres -- psql -XAt --dbname="$1" -c 'SHOW server_version_num') == 16* ]] || die 'Expected PostgreSQL 16.'
}
check_release() {
    release=$(realpath -e -- "$1")
    [[ $release =~ ^/opt/podorozi/releases/[a-zA-Z0-9][a-zA-Z0-9_-]{0,70}$ ]] || die 'Expected /opt/podorozi/releases/RELEASE_ID.'
    [[ -z $(find "$release" -type l -print -quit) ]] || die 'Release must not contain symlinks.'
    [[ -z $(find "$release" \( ! -user root -o -perm /022 \) -print -quit) ]] || die 'Release must be root-owned and not group/world writable.'
    python3 - "$release" <<'PY'
import hashlib, json, pathlib, platform, re, sys
r = pathlib.Path(sys.argv[1])
m = json.loads((r / 'release.json').read_text())
expected = {'x86_64':'linux-x64', 'aarch64':'linux-arm64'}.get(platform.machine())
assert m['releaseId'] == r.name and m['runtime'] == expected and m['frameworkDependent'] is True, 'Wrong release ID/CPU/runtime'
files = {p.relative_to(r).as_posix() for p in r.rglob('*') if p.is_file() and p.name != 'SHA256SUMS'}
declared = set()
for line in (r / 'SHA256SUMS').read_text().splitlines():
    digest, name = line.split('  ', 1)
    p = pathlib.PurePosixPath(name)
    assert re.fullmatch('[0-9a-f]{64}', digest) and not p.is_absolute() and '..' not in p.parts and '\\' not in name
    assert name not in declared, 'Duplicate manifest entry'
    declared.add(name)
    assert hashlib.sha256((r / name).read_bytes()).hexdigest() == digest, 'Artifact checksum mismatch: ' + name
assert files == declared, 'Manifest file set mismatch'
ids = (r / 'MIGRATIONS.txt').read_text().splitlines()
assert ids and ids == sorted(set(ids)) and ids[-1] == m['targetMigration'], 'Invalid migration list'
assert (r / 'api/PoDorozi.Api.dll').is_file() and (r / 'web/index.html').is_file()
assert not (r / 'api/appsettings.Development.json').exists()
PY
    /usr/bin/dotnet --list-runtimes | grep -q '^Microsoft.AspNetCore.App 10\.' || die 'Install/update ASP.NET Core Runtime 10.'
}
backup_state() {
    local database=$1 label=$2
    backup="/var/backups/podorozi/$(date -u +%Y%m%dT%H%M%S)-$label"
    install -d -o root -g root -m 0700 "$backup"
    # The root shell opens the protected output; postgres writes through stdout.
    runuser -u postgres -- pg_dump --format=custom --dbname="$database" > "$backup/database.dump"
    pg_restore --list "$backup/database.dump" > /dev/null
    tar -czf "$backup/config.tar.gz" -C /etc podorozi
    if [[ -d /var/lib/podorozi/keys ]]; then tar -czf "$backup/keys.tar.gz" -C /var/lib/podorozi keys; fi
    for name in api web; do
        local current=/opt/podorozi/api
        [[ $name == web ]] && current=/var/www/podorozi
        if [[ -e $current ]]; then
            readlink -f -- "$current" > "$backup/previous-$name.txt"
            tar -czf "$backup/$name.tar.gz" -C "$(readlink -f -- "$current")" .
        fi
    done
    printf '%s\n' "$database" > "$backup/database-name.txt"
    (cd "$backup" && sha256sum ./*.dump ./*.tar.gz > SHA256SUMS)
    printf 'Protected backup: %s\n' "$backup"
}
check_api_environment() {
    [[ $(stat -c '%u:%a' /etc/podorozi/api.env) == 0:600 ]] || die '/etc/podorozi/api.env must be root-owned mode 0600.'
    python3 - <<'PY'
import pathlib, re
names = set()
for line in pathlib.Path('/etc/podorozi/api.env').read_text().splitlines():
    line = line.strip()
    if not line or line.startswith('#'): continue
    name, sep, value = line.partition('=')
    assert sep and re.fullmatch(r'(ConnectionStrings__DefaultConnection|Telegram__[A-Za-z]+|AccountDeletion__[A-Za-z0-9_]+|Routing__[A-Za-z0-9_]+|Logging__LogLevel__[A-Za-z_]+)', name), 'Unsupported environment setting (deployment invariants belong in the unit)'
    assert name not in names, 'Duplicate setting'
    assert 'REPLACE_' not in value, 'Replace all active configuration placeholders before deployment'
    names.add(name)
    if name in ('ConnectionStrings__DefaultConnection','Telegram__BotToken'):
        assert value.strip("'\" "), 'Missing required server secret'
assert {'ConnectionStrings__DefaultConnection','Telegram__BotToken'} <= names, 'Missing database/bot configuration'
PY
}
switch_link() {
    local target=$1 link=$2
    [[ $link == /opt/podorozi/api || $link == /var/www/podorozi ]] || die 'Unexpected deployment link.'
    [[ ! -e $link || -L $link ]] || die 'Existing directory needs explicit adoption.'
    local temporary="$link.next-$$"
    ln -s -- "$target" "$temporary"
    mv -Tf -- "$temporary" "$link"
}
install_assets() {
    local source=$1
    [[ -d $source ]] || die 'Static asset source directory is missing.'
    install -d -o root -g root -m 0755 /var/www/podorozi-shared/assets
    while IFS= read -r -d '' file; do
        local relative=${file#"$source/"} destination
        destination="/var/www/podorozi-shared/assets/$relative"
        if [[ -e $destination ]]; then
            cmp -s -- "$file" "$destination" || die 'Static asset filename collision; refusing to replace an existing hashed asset.'
        else
            install -D -o root -g root -m 0644 -- "$file" "$destination"
        fi
    done < <(find "$source" -type f -print0)
}
check_api() {
    local ready=false
    for ((attempt=0; attempt<20; attempt++)); do
        if curl --fail --silent --show-error --max-time 3 -H 'Host: podorozi.online' -H 'X-Forwarded-Proto: https' http://127.0.0.1:5000/health/live > /dev/null 2>&1; then ready=true; break; fi
        sleep 1
    done
    [[ $ready == true ]] || die 'API failed liveness check; inspect journalctl -u podorozi. No database rollback was attempted.'
    curl --fail --silent --show-error --max-time 10 -H 'Host: podorozi.online' -H 'X-Forwarded-Proto: https' http://127.0.0.1:5000/api/v1/locations > /dev/null || die 'Database/reference-data check failed.'
    local status
    status=$(curl --silent --show-error --max-time 5 -o /dev/null -w '%{http_code}' -X POST -H 'Host: podorozi.online' -H 'X-Forwarded-Proto: https' -H 'Origin: https://podorozi.online' -H 'X-PoDorozi: 1' -H 'Content-Type: application/json' --data '{"initData":"invalid"}' http://127.0.0.1:5000/api/v1/auth/telegram)
    [[ $status == 401 ]] || die 'Invalid Telegram data was not rejected with 401; inspect authentication configuration.'
}
