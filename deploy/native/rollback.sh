#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"
require_root
[[ $# == 2 && $2 == --schema-compatible ]] || die 'Usage: sudo bash rollback.sh PREVIOUS_RELEASE_DIRECTORY --schema-compatible (review current schema compatibility first)'
lock_deployment
check_release "$1"
check_api_environment
check_service_identity
[[ -L /opt/podorozi/api && -L /var/www/podorozi ]] || die 'Expected the documented release symlinks.'
# Earlier applications assume every conversation has a trip. They cannot safely
# read or erase request threads after this schema has been enabled.
active_release=$(dirname "$(readlink -f /opt/podorozi/api)")
if grep -q '_RequestOfferConversations$' "$active_release/MIGRATIONS.txt" && ! grep -q '_RequestOfferConversations$' "$release/MIGRATIONS.txt"; then
    die 'Rollback requires a release supporting request conversations. Do not run EF Down or delete messages; see docs/driver-offer-sprint.md.'
fi
# Keep the database and persistent key ring intact. Never run EF Down/restore here.
install_assets "$release/web/assets"
systemctl stop podorozi.service
switch_link "$release/api" /opt/podorozi/api
switch_link "$release/web" /var/www/podorozi
systemctl start podorozi.service
check_api
printf '%s\n' 'Code rollback succeeded; current database/schema/keys were retained. Check HTTPS and Telegram.'
