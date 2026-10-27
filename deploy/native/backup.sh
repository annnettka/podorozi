#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"
require_root
[[ $# == 1 ]] || die 'Usage: sudo bash backup.sh EXISTING_DATABASE'
lock_deployment
validate_database "$1"
backup_state "$1" manual
printf '%s\n' 'Copy this backup to encrypted off-server storage; verify a restore on an isolated database. See the retention/recovery policy.'
