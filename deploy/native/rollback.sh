#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"
require_root
[[ $# == 2 && $2 == --schema-compatible ]] || die 'Usage: sudo bash rollback.sh PREVIOUS_RELEASE_DIRECTORY --schema-compatible (review current schema compatibility first)'
lock_deployment
check_release "$1"
check_api_environment
check_service_identity
[[ -L /opt/podorozi/api && -L /var/www/podorozi ]] || die 'Expected the documented release symlinks.'
# Keep the database and persistent key ring intact. Never run EF Down/restore here.
install_assets "$release/web/assets"
systemctl stop podorozi.service
switch_link "$release/api" /opt/podorozi/api
switch_link "$release/web" /var/www/podorozi
systemctl start podorozi.service
check_api
printf '%s\n' 'Code rollback succeeded; current database/schema/keys were retained. Check HTTPS and Telegram.'
