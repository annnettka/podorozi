# Sprint 1 architecture

The current implementation is documented in [Sprint 3](sprint-3.md): districts, vehicles, bookings, offers and communication. The preceding request/map iteration is retained in [product-iteration.md](product-iteration.md) as historical context.

## Dependency direction

```text
Domain              (no project dependencies)
Application         → Domain
Infrastructure      → Application, Domain
Api                 → Application, Infrastructure
Tests               → Api (existing solution)
```

Domain contains provider-neutral users, external logins, vehicles, named locations and trips. `Trip.Create` enforces future departure within 90 days, different endpoints, 1–8 passenger seats, 0–5000 UAH per seat, two decimal places, and notes up to 1000 characters. All persisted timestamps use UTC `timestamp with time zone`. Domain knows nothing about Telegram or EF.

Application defines DTOs and repository/identity/session interfaces. `TripService` obtains the driver ID from the API's authenticated principal, invokes domain validation and checks location existence and optional vehicle ownership. Request DTOs do not accept a driver ID; unknown JSON properties are rejected.

Infrastructure implements EF Core repositories, `AppDbContext`, individual `IEntityTypeConfiguration` mappings, migrations, Telegram verification and session storage. The unique `(Provider, ProviderUserId)` index keeps Telegram identity linked to one permanent internal UUID. Concurrent first login conflicts reload the winning account. The provider abstraction can support other login methods without modifying Domain.

Api is an ASP.NET Core minimal API with authentication, authorization, DI, per-login-IP rate limits, cancellation tokens, Ukrainian ProblemDetails, bounded request bodies, development OpenAPI and Swagger UI. It never applies schema changes on startup.

## Authentication and session lifecycle

1. The platform adapter reads the official Telegram SDK's **raw** `initData`. Unsafe profile data is only a visual greeting until authenticated.
2. Backend parses bounded data, rejects duplicates and malformed encodings, excludes only `hash`, sorts ordinally and checks Telegram's bot-token HMAC using constant-time comparison. It includes `signature` when present in this HMAC flow; the separate third-party Ed25519 flow is not used.
3. `auth_date` must be no more than 300 seconds old (configurable within 30–600) with at most 30 seconds future skew. Required numeric user identity and name are validated **after** signature verification. HTTPS avatar URLs only. Bot token stays server-side.
4. Verified identity creates/updates the account. A cryptographically random 256-bit opaque token is issued in an HttpOnly cookie. PostgreSQL holds only its SHA-256 hash, expiry, absolute expiry and revocation time.
5. Sessions last 30 minutes idle, with a seven-day absolute maximum. Authenticated frontend refreshes every ten minutes while visible and on return to the foreground. Refresh atomically rotates the token with a compare-and-swap update. Old tokens immediately fail. Idle-expired sessions require reopening the Mini App to receive fresh signed data.
6. Logout revokes the database session and deletes its cookie. Every authenticated request checks current server state, so a copied cookie is unusable after revocation. There are no JWTs or session credentials in localStorage/sessionStorage.

HTTPS cookies are Secure and host-only (`__Host-`, path `/`, no domain), including Development behind a trusted HTTPS proxy. SameSite=None plus Partitioned allows supported browsers to isolate cookies in the Telegram Web iframe. Mandatory `X-PoDorozi: 1` on unsafe requests and an exact same-origin/configured-origin check prevent CSRF. The API does not enable cross-origin CORS; deploy the frontend and `/api` under the same origin. Plain-HTTP Development uses a separate non-Secure Lax cookie for localhost. Vite proxies `/api` to port 5000, preserves the external Host and normalizes Cloudflare HTTPS headers only for Quick Tunnel hosts. The API accepts forwarded schemes only from known proxies, including loopback in Development. `initData` can be replayed within its short validation window if stolen: keep it in memory, use HTTPS, avoid logging it and retain the freshness limit.

## Data and search

- `Users`: permanent UUID, verified display data, creation/update timestamps.
- `ExternalLogins`: provider identity, unique provider/user key, cascading user FK.
- `Vehicles`: owner FK; optional public make/model/color. Editing is deferred.
- `Locations`: 17 named Lviv areas and nearby towns, unique name/area. No guessed GPS data.
- `Trips`: restricted FKs to driver, endpoints and optional vehicle; decimal precision; seats/price/route check constraints; indexes on status/departure, route/departure, driver/departure.
- `Sessions`: unique token hash, user FK, expiry index, revocation metadata. Operational retention can periodically remove expired sessions after the desired audit period.

Public listing returns only future Published trips, ordered by departure then UUID. End-to-end filters use location UUIDs, inclusive UTC departure start, exclusive UTC end, minimum seats and free-only. Page size is 1–50, default 12; page is bounded at 10,000. My Trips is always restricted to the session user and has active/past sections. Past includes elapsed or non-Published trips. Since Sprint 3 the returned available seat count is offered capacity minus confirmed bookings. Fully booked trips remain visible to their owner with includeFull=true; public search excludes them.

## Frontend

Features are grouped under `auth`, `trips`, `profile`, `locations`, `requests`; shared UI/layout and pages stay separate. The typed fetch client uses same-origin cookies and structured errors. TanStack Query owns remote state, cache invalidation and pagination. React Hook Form/Zod validates publication inputs; the server remains authoritative. The publication page is loaded separately to keep form dependencies out of initial navigation.

`platform` selects a browser or Telegram adapter. Only the Telegram adapter references `window.Telegram`. It owns initialization, safe areas, theme/chrome behavior, viewport events and the native BackButton. The app uses a light editorial identity in both host themes. Browser preview contains no mock API or authenticated identity.

Date inputs always mean **Europe/Kyiv**, regardless of the device's timezone. Temporal converts wall time to UTC and rejects ambiguous/nonexistent DST times. A search day uses Kyiv midnight to the next Kyiv midnight, including 23/25-hour days. Display formatting also explicitly uses that timezone.

## API surface

| Method | Route | Access |
| --- | --- | --- |
| POST | `/api/v1/auth/telegram` | Signed initData, CSRF header, login rate limit |
| POST | `/api/v1/auth/refresh` | Current live session, CSRF header |
| POST | `/api/v1/auth/logout` | Revoke current cookie if present, CSRF header |
| GET | `/api/v1/users/me` | Current session |
| GET | `/api/v1/locations` | Public |
| GET | `/api/v1/trips` | Public filters/pagination |
| GET | `/api/v1/trips/{id}` | Public details |
| POST | `/api/v1/trips` | Current session, CSRF header |
| GET | `/api/v1/users/me/trips` | Current session, filters/pagination |

Sprint 3 adds booking and vehicle-management APIs. Document identity verification, payments and GPS matching remain outside this MVP. Passenger search requests use `RideRequestService`/`IRideRequestRepository`, snapshots of route points, member-only details, and owner-only closure. See the current iteration document for endpoints and data changes.


## Sprint 3

See [Sprint 3](sprint-3.md) for district classification, vehicle ownership, booking row-lock protocol, offers, participant-only conversations and persistent Telegram notification outbox. Booking confirmations and offer acceptance lock the same Trip row before checking confirmed seat sums. Notifications commit with business events; Telegram delivery runs independently. No new project or solution was introduced.


## Navigation and Inbox

[Current navigation/inbox implementation](navigation-inbox.md) adds user-owned SQL projections over existing bookings, offers, conversations and notifications. Summary is one aggregate query; a paged inbox needs two queries without per-item entity loading. ReadAt persists in the existing Notifications table, bounded by a detail response timestamp. Unread events and pending decisions are counted independently. Journeys unify owned driver trips and passenger bookings without changing their business transitions. No schema migration is needed.


## Focused UX simplification

The [UX iteration](ux-simplification.md) folds resolved trip updates into authorized conversations while retaining unresolved decisions. Human message previews are participant-only and have their own timestamp. Upcoming journeys now include pending passenger bookings; direct message links require an existing conversation. Conversation metadata exposes permission/status separately from human messages.

The subsequent [account deletion lifecycle](account-deletion.md) adds explicit consent, cancellation, background processing and server-authorized administration, transactional erasure and per-context structural history placeholders. Account advisory locks precede trip/request locks across account writers. Legacy queue-only rows require renewed confirmation. Shared records are pruned once no identifiable participant remains; completed/cancelled receipts expire after 30 days.

## Road mobility and bounded routing infrastructure

[Road mobility](road-mobility.md) adds private expiring route plans, ordered waypoints, GeoJSON geometry and native PostgreSQL box/GiST candidate indexes. Final road feasibility goes through an OSRM adapter with bounded concurrency, deadlines and response sizes. Trip lifecycle/foreground location use existing account/trip locks, booking capacity, notification outbox and privacy controls. Only a latest short-lived position is stored; shared history survives erasure. See [OSRM operations](osrm-operations.md) for the small-VPS resource envelope, off-box MLD preparation and the unverified real-container/data gates. Community ingestion and live closure feeds remain disabled/unimplemented pending verified prerequisites.
