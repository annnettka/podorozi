#!/bin/sh
set -eu
# No query logs: OSRM URLs carry precise pickup/current-position coordinates.
# Data is read-only; a missing dataset fails instead of serving a substitute route.
exec osrm-routed --algorithm mld --mmap --threads 1 --verbosity NONE \
  --max-viaroute-size 80 --max-alternatives 1 --max-table-size 2 \
  --max-trip-size 2 --max-matching-size 2 --max-nearest-size 1 \
  --disable-feature-dataset ROUTE_STEPS /data/lviv.osrm
