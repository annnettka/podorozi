# Self-hosted OSRM on the 2 vCPU / 4 GB / 50 GB PoDorozi VPS

2026-10-27. The deployment below is prepared configuration, not a claim that Docker, a graph or this VPS has been run successfully. See the explicit acceptance gates.

## Decision and actual verification

Use the **MLD** pipeline: `osrm-extract` → `osrm-partition` → `osrm-customize`, then `osrm-routed --algorithm mld`. The [OSRM project recommends MLD for ordinary routing](https://github.com/Project-OSRM/osrm-backend). The app adapter requires real driving responses and never uses a public demo as a production fallback.

The registry's `v26.10.0` tag returned `manifest unknown`. Instead, the published multi-platform index was actually resolved with `docker buildx imagetools inspect ghcr.io/project-osrm/osrm-backend:latest` and pinned in `deploy/routing/Dockerfile`:

```
sha256:55dbfd47d984c2cacd64e32901b4321c86b5ec761438e69aa053dc78698a786f
```

Linux amd64 and arm64 manifests exist. The runtime binary version is deliberately **not guessed** from a GitHub release: preparation must record `osrm-routed --version` and transfer the exact matching image. Verify the VPS architecture before preparing; do not mix architecture/image/graph versions.

Verified here: image registry metadata, both Compose configurations, PowerShell parsing, 121 backend tests (including real PostgreSQL integration) and 83 frontend tests. **Not verified here:** image build, real OSRM process, a regional graph, preprocessing peak RAM/disk, real routing latency, native Telegram tracking behavior or mixed-load operation on the target VPS. Docker Engine returned an unavailable-pipe error, and the preflight stopped without processing data.

## Data source: regional only, with a buffer

Do not download or preprocess the full Ukraine PBF. The application accepts planning points within approximately longitude 23.55–24.40 / latitude 49.55–50.15. Roads may cross the service boundary, so obtain a custom **all-OSM-data PBF** from [BBBike's regional extractor](https://extract.bbbike.org/) covering this larger request box:

```
west=23.30, south=49.35, east=24.65, north=50.35
```

This provides roughly a 10–20 km boundary buffer. It is a proposed bounded coverage envelope, not an assertion that any arbitrary city file covers it. The reviewed minimum actual data bounds are `[23.35,49.40,24.60,50.30]`. The provider's [city-extract index](https://download.bbbike.org/osm/bbbike/) does not list Lviv; no fictional direct Lviv PBF URL is supplied. The operator must request/download the custom extract, retain its trusted HTTPS source URL, and provide the local file. Do not substitute a whole-country file and rename it.

The preparation script refuses inputs above **64 MiB**, oversized geographic coverage, incomplete way-node references, missing/recentness-unverified OSM timestamps, or missing coverage. It scans actual data bounds with `osmium fileinfo -e`, checks way references, records SHA-256, source date and bounding box, and requires a source snapshot no older than 45 days. Request an extract preserving complete ways and relevant turn restrictions, including boundary data. The regional road smoke tests are mandatory; a bounding box alone cannot certify network connectivity or correct restrictions. Map data can still be wrong or outdated; this is not a live closures source.

## Resource envelope: caps are not measurements

| Component | Hard RAM limit | CPU limit | Notes |
| --- | --- | --- | --- |
| OSRM runtime | 640 MiB | 0.75 | One routing thread, mmap, no route-step dataset, one alternative, bounded queries |
| ASP.NET Core plus notification/deletion/retention workers | 768 MiB | 0.60 | Existing workers stay in the API process |
| PostgreSQL 16 | 1,024 MiB | 0.60 | Sample: shared_buffers 256 MB, work_mem 4 MB, 30 connections; API pool at most 20 |
| Static React through nginx | 64 MiB | 0.05 | Build frontend elsewhere; no Vite/Node build on the production VPS |
| Host/Docker/headroom | About 1–1.5 GiB remaining | Shared | Must be measured under representative mixed load |

All OSRM caps apply with ordinary Docker Compose, not only Swarm. `memswap_limit` equals `mem_limit`, so OSRM cannot consume unbounded swap. Read-only root/data mounts, dropped capabilities, no-new-privileges, process limits and bounded logs are configured. There is **no published OSRM port**. mmap does not make memory free: mapped pages/page cache still count toward the cgroup limit. An OSRM OOM must stop only that bounded service; the API has no dependency on OSRM health and falls back gracefully.

These allocations are a starting envelope, **not a proven throughput/OOM guarantee**. Do not raise the 640 MiB runtime cap on this shared VPS just to fit a larger graph. Reduce the supported region or put OSRM on a separate host if acceptance fails.

Preparation is heavier. The script conservatively estimates RAM as 512 MiB + 24 × PBF bytes and temporary data as 1 GiB + 40 × PBF bytes. At the 64 MiB input ceiling those are **2 GiB estimated RAM and 3.5 GiB estimated staging**, not measured claims. Actual graph shape/profile/version can differ significantly. It enforces:

- Off-box preparation: Docker VM at least 6 GiB, two CPUs, at least 3.5 GiB estimated/measured available headroom and 8 GiB free staging. On Windows require at least 4 GiB free host physical memory too. The shared 4 GB production host is refused.
- Three-GiB/2-CPU no-swap preprocessing containers, network disabled, writable staging only; temporary root writes are bounded in tmpfs.
- Per-stage cgroup memory peaks and `/usr/bin/time -v` statistics. Sampled staging-disk peaks include intermediate files; a monitor aborts preparation above 4 GiB staging or below 2 GiB free disk. Final OSRM files must fit within 2 GiB.
- Smoke queries in the **exact runtime image** at 640 MiB / 0.75 CPU, with no published port. Recorded peaks, OOM/exit status and hashes go into `manifest.json`. A failed or unmeasured stage never produces an accepted manifest. A one-second disk sampler is a sampled peak, not an exact filesystem high-water mark.

## Windows/off-box preparation

Use PowerShell 7 with Docker Linux Engine running on the preparation machine. No dataset preparation is done automatically by app startup.

```powershell
Set-Location E:\Sites\podorozi\podorozi
.\scripts\routing\Prepare-RegionalRouting.ps1 -PreflightOnly
# Supply YOUR downloaded regional file and its actual trusted source URL:
.\scripts\routing\Prepare-RegionalRouting.ps1 `
  -PbfPath 'E:\Routing\lviv-buffer.osm.pbf' `
  -SourceUrl 'https://download.bbbike.org/REPLACE-WITH-YOUR-REGIONAL-EXTRACT-PATH.osm.pbf'
```

The script outputs an accepted `.local/routing/build-<id>` directory only after all checks. Do not choose a failed staging directory. The script never prunes Docker volumes, removes PostgreSQL data or overwrites a live dataset.

```powershell
$dataset = 'E:\Sites\podorozi\podorozi\.local\routing\build-REPLACE-WITH-SUCCESSFUL-ID'
.\scripts\routing\Test-RoutingArtifact.ps1 -DatasetDirectory $dataset -CheckLoadedImage
# Inspect manifest.json: measured peaks, source timestamp, coverage and smoke results.
docker save -o .local/routing/osrm-runtime-image.tar podorozi-osrm:pinned-20261027
tar -cf .local/routing/lviv-routing-data.tar -C $dataset .
```

Transfer both archives over authenticated SSH to a versioned directory on the VPS. Verify archive hashes across transfer, load the matching image, unpack without overwriting the current graph, and run the artifact checker on a workstation/PowerShell-enabled host. Keep raw source/diagnostics outside Git. Keep at least 8 GiB free before transfer/unpack, including space for old/new datasets and archives.

## Private networking and configuration

`deploy/routing/compose.yaml` creates `podorozi-routing`, an internal network. OSRM has no host port mapping. The API must be a container joined to that network and an appropriate app/egress network. Configure server-side:

```
Routing__Osrm__BaseUrl=http://osrm:5000
Routing__Osrm__AllowPrivateHttp=true
Routing__MatchingCandidateLimit=3
```

Only trusted private HTTP is opted in; otherwise the adapter permits HTTPS or loopback. No routing URL/key enters Vite. Known public demo hosts are rejected. A missing URL keeps existing direction/district functionality available.

The adapter has a three-second HTTP timeout, a shared two-call budget with a 100 ms queue wait, a 15-second overall matching budget and bounded response size/geometry. Route calculation/matching endpoints allow six calls per minute per authenticated user. A candidate cap is explicitly reported as truncated; never interpreted as an exhaustive empty result. `/health/routing` probes real road routing with a 30-second cache. `/health/live` remains independent. Runtime container health probes use an internal nearest-road call. A health probe is not a mixed-load capacity test.

### Existing Windows backend/frontend

A native `dotnet run` process cannot resolve an internal-only Docker service. Do not solve that by exposing OSRM. `deploy/windows/compose.yaml` runs the API with a **loopback-only nginx relay on port 5000**, preserving native Vite's existing `/api` proxy and trusted HTTPS-forwarding behavior. It connects to your **existing native PostgreSQL** via a privately configured `host.docker.internal` connection; it does not create a database/container/volume.

Copy the example env values into a private ignored file and supply your existing DB credentials/token yourself; do not print them in issue reports. Stop the old native API before binding its port. Verify native PostgreSQL permits only the required Docker-host connection with password authentication, never broad trust.

```powershell
# Edit deploy/.env privately. Set OSRM_DATA_DIR to the accepted directory.
# Connection uses the EXISTING database, host.docker.internal, Maximum Pool Size=20.
docker compose --env-file deploy/.env -f deploy/routing/compose.yaml -f deploy/windows/compose.yaml up -d --build
npm --prefix frontend run dev
cloudflared tunnel --url http://127.0.0.1:5173
```

The relay's explicit trusted proxy IP and private subnet are examples: check for network overlap and update the subnet/IP plus `ReverseProxy:KnownProxies` together if needed. Do not disable proxy/host checks globally. Restart Vite/API versions together. Set the resulting HTTPS app URL through the existing BotFather workflow. Native Telegram/device tracking acceptance is still required.

### Planned VPS

`deploy/compose.vps.yaml` is an optional merge for API, static frontend and PostgreSQL. It requires the **actual existing PostgreSQL volume/name/user/password**; the volume is external so a guessed fresh database is not silently created. PostgreSQL major version must match existing data. Review and back up before using it; this stack has not been deployed here.

Build API/web images on the workstation too, then transfer/load the reviewed images rather than compiling on the small VPS. Configure the private env file from `deploy/.env.example`, including admin allowlists and the correct bot configuration. Keep the web listener loopback-only behind a trusted HTTPS tunnel/proxy; verify forwarded scheme and client-IP handling for that edge. The loopback-only examples forward the Cloudflare CF-Connecting-IP header when present to preserve authentication rate limits per visitor; do not expose these trusting listeners directly to the Internet. Subnet and proxy IPs are deployment-specific and must not overlap an existing network.

```powershell
# Syntax validation does not require a running engine; never print expanded secrets:
docker compose --env-file deploy/.env -f deploy/routing/compose.yaml -f deploy/compose.vps.yaml config --quiet
# Only on the configured target after DB backup/migration and graph acceptance:
docker compose --env-file deploy/.env -f deploy/routing/compose.yaml -f deploy/compose.vps.yaml up -d --no-build
```

Do not run `down -v`, volume prune, a database reset or a full-country import. Do not point this stack at an unreviewed volume. Existing data migration to a new VPS is a separate backup/restore operation, not implemented by these files.

## Acceptance, monitoring, updates and rollback

Before public use, record actual graph bytes, preprocessing RSS/cgroup/disk peaks, runtime peak and p95 latency. On the target 4 GB VPS, test representative API/PostgreSQL/notification load while routing is active, including cold cache, alternative routes, multiple pickup proposals and OSRM restart/failure. Require no PostgreSQL/API OOM, no container OOM, adequate available host RAM (target >=512 MiB reserve), free disk >=8 GiB and acceptable latency within the configured timeouts. If this fails, keep routing unavailable and use district search; do not fabricate estimates or increase caps without a new budget review.

Monitor `docker stats`, container OOM/restart counts, `/health/routing`, `/health/live`, PostgreSQL connections, disk free and source snapshot age. Refresh the regional source approximately monthly. Rebuild/recheck the graph and image off-box for every version; never update mounted OSRM files in place. Switch `OSRM_DATA_DIR` to the new accepted version and recreate **only OSRM**. Keep the previous accepted directory/image for rollback. During the change, routing can be unavailable while bookings/auth/messages stay operational.

## Providers, licensing and costs

| Option | Decision / operating model |
| --- | --- |
| OSRM | Selected. [Two-clause BSD licence](https://github.com/Project-OSRM/osrm-backend/blob/master/LICENSE.TXT); no per-request vendor fee, but VPS, storage, data updates and operations cost money. MLD/static car routing; no live traffic/closure entitlement. |
| Valhalla | [Open-source MIT routing](https://valhalla.github.io/valhalla/api/), more configurable costing and documented exclusions, but additional deployment/validation work. Not deployed here. |
| GraphHopper | [Apache 2.0 open-source engine](https://github.com/graphhopper/graphhopper) or managed API. The [managed price page](https://www.graphhopper.com/pricing/) showed Basic €69/month, 5,000 credits/day and 30 route locations on review; credits are not necessarily requests, VAT/terms apply and must be rechecked before purchase. No paid account/key is configured. |

OSM data is [ODbL with attribution requirements](https://www.openstreetmap.org/copyright). Retain the OSRM licence/disclaimer with distributed binaries and OSM attribution on maps. Routing-engine licensing does not grant unlimited public tile hosting. No live official closure feed, community-group ingestion or paid routing service was enabled.
