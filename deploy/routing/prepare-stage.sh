#!/bin/sh
set -u
stage="$1"
mkdir -p /data/metrics
case "$stage" in
  inspect)
    osmium fileinfo -e -g data.timestamp.last /data/lviv.osm.pbf > /data/metrics/osm-data-timestamp.txt || exit $?
    osmium fileinfo -e -g data.bbox /data/lviv.osm.pbf
    exit $? ;;
  refs) set -- osmium check-refs /data/lviv.osm.pbf ;;
  extract) set -- osrm-extract --threads 2 -p /opt/car.lua /data/lviv.osm.pbf ;;
  partition) set -- osrm-partition --threads 2 /data/lviv.osrm ;;
  customize) set -- osrm-customize --threads 2 /data/lviv.osrm ;;
  *) echo 'Unknown preparation stage' >&2; exit 2 ;;
esac
/usr/bin/time -v -o "/data/metrics/$stage-time.txt" "$@" &
worker=$!
# Sample total staging usage, including transient/intermediate files. A small PBF
# is not proof of its expanded graph size. Stop ONLY this preparation container.
(
  peak=0
  while kill -0 "$worker" 2>/dev/null; do
    size=$(du -sb /data | cut -f1)
    free=$(df --output=avail -B1 /data | tail -1 | tr -d ' ')
    [ "$size" -le "$peak" ] || peak="$size"
    printf '%s\n' "$peak" > "/data/metrics/$stage-disk-peak-bytes.txt"
    if [ "$size" -gt 4294967296 ] || [ "$free" -lt 2147483648 ]; then
      echo 'Preparation disk budget exceeded' > /data/metrics/disk-budget-failed.txt
      kill "$worker" 2>/dev/null || true
      exit 6
    fi
    sleep 1
  done
  final=$(du -sb /data | cut -f1)
  [ "$final" -le "$peak" ] || peak="$final"
  printf '%s\n' "$peak" > "/data/metrics/$stage-disk-peak-bytes.txt"
) &
monitor=$!
wait "$worker"
result=$?
wait "$monitor" || result=6
if [ -r /sys/fs/cgroup/memory.peak ]; then
  cat /sys/fs/cgroup/memory.peak > "/data/metrics/$stage-cgroup-peak-bytes.txt"
elif [ -r /sys/fs/cgroup/memory/memory.max_usage_in_bytes ]; then
  cat /sys/fs/cgroup/memory/memory.max_usage_in_bytes > "/data/metrics/$stage-cgroup-peak-bytes.txt"
else
  echo 'Cgroup peak measurement unavailable; dataset is not approved.' >&2
  exit 3
fi
chmod a+rwX /data/metrics /data/metrics/*
exit "$result"
