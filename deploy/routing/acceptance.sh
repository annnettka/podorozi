#!/bin/sh
set -eu
# Runs WITHOUT a published port, including during acceptance. Public landmark
# coordinates only; these are dataset checks, not private user requests.
osrm-routed --algorithm mld --mmap --threads 1 --verbosity NONE --max-alternatives 1 \
  --max-viaroute-size 80 --disable-feature-dataset ROUTE_STEPS /data/lviv.osrm &
server=$!
trap 'kill "$server" 2>/dev/null || true; wait "$server" 2>/dev/null || true' EXIT INT TERM
ready=0
for attempt in $(seq 1 40); do
  if curl --fail --silent --max-time 2 'http://127.0.0.1:5000/nearest/v1/driving/24.03237,49.84193' >/dev/null; then ready=1; break; fi
  sleep 1
done
[ "$ready" = 1 ] || { echo 'OSRM did not become ready under the runtime cap' >&2; exit 4; }
# Centre/Sykhiv, centre/Horodok, centre/Zhovkva, centre/Briukhovychi.
for destination in '24.0586,49.7991' '23.648,49.786' '23.974,50.058' '23.958,49.906'; do
  curl --fail --silent --max-time 3 "http://127.0.0.1:5000/route/v1/driving/24.03237,49.84193;$destination?overview=false" | grep -Eq '"code"[[:space:]]*:[[:space:]]*"Ok"' || exit 5
done
if [ -r /sys/fs/cgroup/memory.peak ]; then
  cat /sys/fs/cgroup/memory.peak > /metrics/runtime-cgroup-peak-bytes.txt
else
  cat /sys/fs/cgroup/memory/memory.max_usage_in_bytes > /metrics/runtime-cgroup-peak-bytes.txt
fi
osrm-routed --version > /metrics/osrm-version.txt
printf 'passed\n' > /metrics/road-smoke-tests.txt
