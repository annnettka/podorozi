# Road routes, active trips and foreground location

Implementation and acceptance status, 2026-10-27.

## Implemented vertical slices

1. **Custom road plans.** Drivers select endpoints, add/edit/remove/reorder up to eight intermediate named map points, calculate road alternatives and explicitly select one before publishing. A private quote expires after 30 minutes; a new calculation replaces that account's previous unattached quote batch. Published plans retain ordered waypoints and the provider's GeoJSON geometry. The UI never converts a straight connector into a claimed road route. If routing is absent, an explicit checkbox permits the existing direction-only publication flow. Those legacy/direction-only trips keep ordinary booking/cancellation and need a calculated route before starting the new active mode.
2. **Route-aware discovery.** The optional «По дорозі» tab keeps district discovery as fallback. It accepts pickup/drop-off, desired pickup time, optional arrival deadline, seat count and detour limit. Native PostgreSQL GiST box indexes provide a coarse 2 km candidate corridor. Projection on the selected route checks pickup-before-drop-off; OSRM then calculates the remaining anchored baseline and the route through the actual requested road stops, including already confirmed remaining stops. Only returned road durations produce detour/pickup/drop-off estimates. Driver and passenger detour limits, pickup time tolerance, arrival deadline, capacity, blocks and availability are checked. No road response means no successful match.
3. **Trip lifecycle.** Published → InProgress → Completed, or Published/InProgress → Cancelled. Only the driver can transition. Start requires a selected road plan, reviewed pre-start pending bookings, and a window from departure minus 30 minutes to departure plus six hours. Repeated successful transitions do not duplicate notifications. A forgotten in-progress trip is cancelled after 12 hours by maintenance; this is expiry, not a claim that the trip was completed.
4. **Active pickup requests.** «Хочу з вами» requires the driver's per-trip permission, explicit safe-pickup confirmation, a current position on the route no older than 20 seconds, a forward safety buffer, road feasibility and available seats. Requests stay Pending until accepted. Acceptance rechecks the current progress and road budget, under the existing account/trip transaction locks. A pickup already passed cannot be confirmed. The driver records boarding and drop-off; only recorded drop-off frees an occupied seat. Up to 20 pending requests per trip bounds review and resource use.
5. **Opt-in foreground GPS.** Sharing starts only after an explicit action for that trip, browser permission and a secure context. Updates are throttled to ten seconds on the client and at least five seconds on the server. The server validates driver ownership, trip state, consent, coordinates, accuracy, timestamps and implausible jumps. Hidden/offline/unmounted clients stop watching and attempt to pause sharing; they do not automatically resume. If the network cannot deliver the pause, the last point expires. There is no background/locked-device tracking guarantee.
6. **External navigation and active UI.** A map with the selected road and a compact information sheet shows status, seats, agreed pickup points, requests and navigation. Only the driver and confirmed passengers who have not dropped off see precise current position. Other viewers receive a rounded five-percent progress value; never the point. Google Maps/Waze preference persists in Settings. Universal HTTPS links provide app/browser fallback. Waze navigates only the next stop. Google mobile links use at most three intermediate waypoints; when more stops remain, the app explicitly navigates the next leg rather than silently omitting agreed stops. External apps can choose a different road.

The adapter is deliberately **self-hosted OSRM**, selected by the user for a 2 vCPU / 4 GB RAM / 50 GB SSD VPS. Infrastructure, data preparation, resource caps and off-box transfer are in [OSRM operations](osrm-operations.md).

## Storage and architecture

Additive migration: `20261027191037_RoadRoutesAndActiveTrips`.

- Trip adds optional selected plan, active-joining permission, explicit location-sharing flag and start/end timestamps. Existing Published/Completed/Cancelled enum values retain their original values.
- RoutePlans contain owner, provider response geometry as WGS84 GeoJSON/jsonb, real distance/duration, detour budget and expiry. RouteWaypoints use `(RoutePlanId, Order)` and preserve labels and coordinates. RouteSegments use the same ordered key plus generated native PostgreSQL `box` bounds and a GiST index.
- PostgreSQL native spatial boxes are a justified small-VPS alternative to PostGIS here: no extension, extra server package or graph import into PostgreSQL. They are only an initial spatial filter. They are not spherical distance proof, road accessibility proof or a replacement for OSRM.
- TripPositions contain **one latest fix per trip**, not a trajectory. Bookings add agreed pickup/drop-off, route progress, boarding state and optional approach alerts. Notification dedup keys have a unique `(UserId, DedupKey)` index; normal existing events with NULL keys remain unaffected.
- `IRoutingProvider` is in Application; OSRM HTTP and persistence adapters are Infrastructure. Domain geometry helpers perform distance/projection, not fictional driving-time calculations. Public API clients cannot submit trusted geometry or route-provider responses.
- Existing account locks precede trip/vehicle/request locks. Route replacement is allowed only before departure and before any booking, offer or conversation exists. Other changes require a separately agreed new trip. Selected route ownership, endpoint consistency, quote expiry and single-trip attachment are enforced server-side.

## New endpoints

All paths below are relative to `/api/v1`; every mutation retains existing same-origin/header protection.

| Endpoint | Access and behavior |
| --- | --- |
| `GET /routing/capabilities` | Public; `configured` describes configuration, not a successful health probe. No internal service URL is returned. |
| `POST /routing/plans` | Authenticated; ordered named points + maxDetourMinutes → real alternatives/draft IDs. |
| `GET /trips/{id}/route` | Selected geometry; deletion privacy and existing-participant visibility respected. |
| `PUT /trips/{id}/route` | Driver; explicit new plan selection, controlled pre-interaction replacement. |
| `POST /route-matches` | Authenticated; coordinates in a JSON body, not in logged browser query strings. |
| `GET /trips/{id}/active` | Authenticated; ownership/booking-based precision, no other passengers' private details. |
| `POST /trips/{id}/state/{start,complete,cancel}` | Driver; valid lifecycle transitions. |
| `PUT /trips/{id}/location-sharing` | Driver; enabling requires `confirmed: true`; disabling clears the latest point. |
| `PUT /trips/{id}/position` | Driver, active consent, fresh valid GPS; 204 only after persistence. |
| `POST /trips/{id}/join` | Active-only checked pickup request; returns Pending booking. |
| `POST /trips/{id}/route-bookings` | Same checked road pickup flow before start or during an eligible active trip. |
| `POST /trips/{id}/pickups/{booking}/{picked-up,dropped-off}` | Driver; valid boarding transitions. |
| `GET /health/routing` | Independent routing health. Failure does not make `/health/live` fail or stop ordinary app functions. |

Existing preferences accept optional `preferredNavigation` (`GoogleMaps` / `Waze`); older clients leave it unchanged. Booking DTOs optionally include agreed pickup/drop-off and boarding state. Journeys, actionable inbox items and seat calculations understand InProgress and recorded drop-off.

## Privacy and retention

- Raw current position: visible for at most 90 seconds, physically purged on the next minute sweep (normally no more than 150 seconds total). Pickup decisions require a fix <=20 seconds old and a further age/accuracy/latency buffer. Pause, stop, completion, cancellation and account erasure delete it immediately when the server receives the action.
- Rejected/cancelled bookings, completed trips and recorded drop-offs clear precise agreed pickup/drop-off fields. Shared booking/trip IDs and coarse history remain intact.
- Abandoned private quote batches are replaced by the latest calculation and expire after 30 minutes. Selected route geometry is retained for an active/planned trip and at most 30 days after its recorded terminal time, then detached and purged without deleting shared history.
- Account erasure now includes road drafts, selected geometry, agreed pickup coordinates and the current fix. Existing deletion grace/processing rules continue; a currently moving trip has a bounded 12-hour protection window, never indefinite postponement.
- GPS is not put into localStorage, URLs, an analytics stream or a trace table. API request bodies are not logged; OSRM HTTP loggers are removed and the runtime uses `--verbosity NONE`. Container metrics and health status do not require private route logs. Restrict and expire infrastructure logs/backups as documented in the existing deletion policy.
- Navigation sends selected stops to the external navigator only on a user-selected link. Map tiles still come from the configured tile service; its provider sees the requested map area. OSM attribution remains visible. Production tile usage must meet the [OSMF tile policy](https://operations.osmfoundation.org/policies/tiles/); standard tiles have no SLA and are not an unlimited hosting promise.

## Notifications

Existing notification/outbox and inbox links carry: trip started, active pickup request, existing accept/reject/cancel, sharing paused and completion/cancellation. These use booking targets, so authorized conversation/inbox grouping remains intact. Started/completed/pause events and approach notices are deduplicated. Approach alerts require per-booking opt-in, a current on-route fix and a successful road response with <=1,500 m / <=300 s remaining; an unavailable provider produces no approach alert. Drivers receive a safe-review message encouraging them to stop, never an unsolicited review modal while moving.

## Deliberately incomplete / disabled

- **Real container/data acceptance is not complete.** Docker Engine was unavailable; no regional PBF was supplied/prepared, no OSRM container was started and no real graph memory, preprocessing disk peak or production query latency was measured. Registry digest resolution, Compose syntax and setup-script parsing were checked. Unit/integration tests use an explicitly test-only road gateway and protocol fixtures. They do not certify a real road graph or the VPS resource budget.
- **Telegram community ingestion is not deployed or enabled.** No approved groups, group-owner consent, bot membership/read access, webhook secret, moderator assignments or source-deletion process were supplied/verified. There is no scraping, MTProto user-account automation, silent webhook registration, imported fake offer or native-booking claim. The next slice must add verified group approval, deterministic uncertainty-preserving parsing, author opt-out, moderation/reporting/removal, source TTL and explicit import labels before ingestion is switched on. Bot API cannot be assumed to deliver ordinary source-message deletion events; that requires explicit removal workflows. Follow the [official Bot API](https://core.telegram.org/bots/api) and [group message-access rules](https://core.telegram.org/bots/faq).
- Saved-route/background matching alerts and community-offer alerts are not implemented. The current match search is explicit and bounded; it does not spam users.
- OSRM does not expose arbitrary avoid polygons in this adapter. Manual waypoints are supported. Live closure feeds, traffic-aware ETA, automatic closure avoidance, background GPS, custom turn-by-turn navigation and time-sliced seat optimization are not implemented. No closure or guaranteed arrival is claimed.
- Matching is conservative on loops/parallel roads and limits candidates to three by default. A truncated result is labelled; it is not an exhaustive list. Capacity reserves a confirmed seat until recorded drop-off. GPS error, road snapping and OSM access tags cannot certify that a legal safe stopping place exists; passengers and drivers must agree one.

## Manual acceptance

After the OSRM data/runtime gates pass, restart the API and frontend with the matching version. In a real Telegram client:

1. Create a direction-only legacy-compatible trip with routing disabled; verify ordinary search, booking, messages and profile remain usable.
2. With OSRM available, add two vias, reorder/edit/remove them, calculate alternatives, inspect the actual road line and select one before publishing. Check foreign/expired plans cannot be attached. Verify published replacement is denied after a booking exists.
3. Search from a different district using an ahead-of-route pickup and later drop-off; reverse them and try an impossible road detour, late arrival deadline and full trip. Offline OSRM must show unavailable, with district fallback still usable.
4. Confirm pre-start requests, start the trip within its window, and explicitly enable sharing. Test permission denial, poor accuracy, network loss, minimize/lock, pause, stop and reopen. Reopening must not silently restart a browser watch.
5. As confirmed passenger inspect the current fix; as outsider/pending passenger verify no precise point is returned. Wait over 90 seconds without updates; no fresh position or fabricated ETA may remain.
6. Request an ahead pickup. Driver reviews after stopping; status remains Pending until confirmed. Test two last-seat confirmations concurrently; one succeeds. Move beyond a pending pickup and verify acceptance is rejected. Record boarding/drop-off and verify seat release.
7. Test Google Maps and Waze installed/uninstalled, multiple stops and mobile waypoint overflow. Check safe areas and small screens in Telegram Android/iOS/Web; automated DOM tests do not replace this native check.
8. Finish/cancel, verify GPS is removed, unused bookings are honestly cancelled, other participants' history survives and no duplicate notices are sent. Verify updated account erasure also removes the new road/location data.

## Final repository verification

- Full backend suite: 121 passed. Related inbox/journey and off-route privacy checks were rerun after the final status refinements and passed.
- Full frontend suite: 83 passed, including active-screen consent and unknown-progress rendering. Backend/frontend builds passed; frontend retains the existing nonblocking chunk-size warning.
- EF model has no pending changes. Migration `20261027191037_RoadRoutesAndActiveTrips` was applied to the configured Development database without resetting existing records. Erasure and lifecycle tests used unique disposable PostgreSQL databases.
- Compose syntax, PowerShell parsing and registry digest were verified. Real image execution, regional input/source acceptance, measured graph resource usage, target VPS mixed load and Telegram device QA remain pending. No production/VPS deployment, group ingestion or paid API activation occurred.
