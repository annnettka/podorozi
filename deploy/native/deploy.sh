#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"
require_root
[[ $# == 4 || $# == 5 ]] || die 'Usage: sudo bash deploy.sh RELEASE_DIRECTORY DATABASE RUNTIME_ROLE --reviewed-migrations [--adopt-existing]'
[[ $4 == --reviewed-migrations ]] || die 'Review migrations.sql and the current database migration history first.'
adopt=false
if [[ $# == 5 ]]; then [[ $5 == --adopt-existing ]] || die 'Unknown argument.'; adopt=true; fi
lock_deployment
check_release "$1"
database=$2
runtime_role=$3
[[ $runtime_role =~ ^[a-zA-Z_][a-zA-Z0-9_]{0,62}$ && $runtime_role != postgres ]] || die 'Expected a separate, existing runtime role.'
validate_database "$database"
check_api_environment
check_service_identity
[[ $(runuser -u postgres -- psql -XAt --dbname="$database" -v role="$runtime_role" <<'SQL'
SELECT count(*) FROM pg_roles WHERE rolname = :'role' AND rolcanlogin AND NOT rolsuper AND NOT rolcreatedb AND NOT rolcreaterole AND NOT rolreplication AND NOT rolbypassrls;
SQL
) == 1 ]] || die 'Runtime role must exist and must not have administrative attributes.'
# Runtime credentials must not own the schema/tables or inherit a privileged role.
[[ $(runuser -u postgres -- psql -XAt --dbname="$database" -v role="$runtime_role" <<'SQL'
SELECT count(*) FROM pg_roles privileged WHERE (privileged.rolsuper OR privileged.rolcreatedb OR privileged.rolcreaterole OR privileged.rolbypassrls) AND pg_has_role(:'role', privileged.oid, 'MEMBER');
SQL
) == 0 ]] || die 'Runtime role inherits administrative privileges.'
[[ $(runuser -u postgres -- psql -XAt --dbname="$database" -v role="$runtime_role" <<'SQL'
SELECT (pg_has_role(:'role', datdba, 'MEMBER') OR has_schema_privilege(:'role', 'public', 'CREATE') OR EXISTS (
    SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
    WHERE n.nspname='public' AND pg_has_role(:'role', c.relowner, 'MEMBER')
)) FROM pg_database WHERE datname=current_database();
SQL
) == f ]] || die 'Runtime role owns/inherits database objects or can create schema objects. Use a separate restricted role; see runbook.'
# systemd reads the protected EnvironmentFile; no sourcing, echoing or secret CLI arguments.
systemd-run --quiet --wait --collect --pipe --unit="podorozi-preflight-$$" \
    --property=User=podorozi-api --property=Group=podorozi-api --property=EnvironmentFile=/etc/podorozi/api.env \
    --property="WorkingDirectory=$release/api" --property=MemoryMax=256M --property=UMask=0077 \
    --property=NoNewPrivileges=true --property=PrivateTmp=true --property=ProtectSystem=strict --property=ProtectHome=true \
    --setenv=ASPNETCORE_ENVIRONMENT=Production --setenv=DOTNET_ENVIRONMENT=Production \
    --setenv=DOTNET_EnableDiagnostics=0 \
    /usr/bin/dotnet "$release/api/PoDorozi.Api.dll" --DeploymentCheck true --DeploymentDatabase "$database" --DeploymentRole "$runtime_role"
for current in /opt/podorozi/api /var/www/podorozi; do
    if [[ -e $current && ! -L $current && $adopt != true ]]; then die 'Existing directories detected; review the runbook and pass --adopt-existing for first deployment.'; fi
done
if [[ -d /var/www/podorozi/assets ]]; then install_assets /var/www/podorozi/assets; fi
install_assets "$release/web/assets"
history=$(runuser -u postgres -- psql -XAt --dbname="$database" -c "SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NOT NULL")
if [[ $history == t ]]; then
    applied=$(runuser -u postgres -- psql -XAt --dbname="$database" -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId"')
    while IFS= read -r migration; do
        [[ -z $migration ]] && continue
        grep -Fxq -- "$migration" "$release/MIGRATIONS.txt" || die 'Database contains a migration absent from this release. Refusing an older/foreign schema.'
    done <<< "$applied"
else
    [[ $(runuser -u postgres -- psql -XAt --dbname="$database" -c "SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_type='BASE TABLE'") == 0 ]] || die 'Nonempty database has no EF history. A DBA must assess it; do not reset or baseline blindly.'
fi
size=$(runuser -u postgres -- psql -XAt --dbname="$database" -c 'SELECT pg_database_size(current_database())')
needed=$((size * 2 + $(du -sb "$release" | cut -f1) * 3 + 268435456))
install -d -o root -g root -m 0700 /var/backups/podorozi
[[ $(df -PB1 /var/backups/podorozi | awk 'NR==2 {print $4}') -gt $needed ]] || die 'Insufficient conservative backup/migration disk headroom.'
systemctl stop podorozi.service
trap 'printf "%s\n" "Deployment interrupted. Check podorozi.service and the protected backup; no database restore/rollback is automatic." >&2' ERR
[[ -z $(ss -H -ltn 'sport = :5000') ]] || die 'Another process still listens on port 5000. Stop the previous API service before migrating.'
backup_state "$database" "$(basename "$release")"
# Read-only release files contain no secrets; migration runs locally as the DBA via peer auth.
# One psql session holds an advisory lock across all script transactions. No down migrations.
runuser -u postgres -- env PGOPTIONS='-c statement_timeout=300000 -c lock_timeout=15000' psql -X --set=ON_ERROR_STOP=1 --dbname="$database" \
    -c 'SELECT pg_advisory_lock(73601924001)' -f "$release/migrations.sql" -c 'SELECT pg_advisory_unlock(73601924001)'
diff -u "$release/MIGRATIONS.txt" <(runuser -u postgres -- psql -XAt --dbname="$database" -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId"') || die 'Unexpected migration result. API remains stopped.'
# All newly-created objects are owned by the migration identity, never the API role.
runuser -u postgres -- psql -X --set=ON_ERROR_STOP=1 --dbname="$database" -v role="$runtime_role" <<'SQL'
GRANT CONNECT ON DATABASE :"DBNAME" TO :"role";
GRANT USAGE ON SCHEMA public TO :"role";
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO :"role";
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO :"role";
REVOKE INSERT, UPDATE, DELETE ON "__EFMigrationsHistory" FROM :"role";
SQL
for name in api web; do
    current=/opt/podorozi/api
    [[ $name == web ]] && current=/var/www/podorozi
    if [[ -e $current && ! -L $current ]]; then
        # Explicit adoption preserves the entire previous directory in the protected backup.
        mv -- "$current" "$backup/previous-$name-directory"
    fi
    switch_link "$release/$name" "$current"
done
systemctl start podorozi.service
check_api
printf 'Activated %s. Backup: %s\n' "$release" "$backup"
printf '%s\n' 'Now verify HTTPS and real Telegram sign-in using the runbook. The database was not reset.'
