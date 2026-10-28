# ПоДорозі · Sprint 3

Telegram production login: [authentication audit, safe diagnostics, release and verification](docs/telegram-auth-audit.md). Production sign-in is not considered verified until a real Telegram launch succeeds; no authentication bypass is provided.

Production on Ubuntu 24.04: [native systemd/Nginx deployment for podorozi.online](docs/production-ubuntu.md), including Windows publish/upload commands, protected configuration, reviewed PostgreSQL migrations, backup and code rollback. Existing Docker/tunnel recipes remain alternatives, not prerequisites for this deployment.

Спільні поїздки Львовом і поруч. React + TypeScript + Vite, ASP.NET Core **.NET 10**, EF Core 10 / Npgsql, PostgreSQL. The existing solution and all four original project names are preserved; the test project is added to that solution.

Latest iteration: [road routes, active trips and foreground location](docs/road-mobility.md), with [resource-limited OSRM setup and verification status](docs/osrm-operations.md). Real container/graph acceptance is still pending. Previous iteration: [functional account deletion](docs/account-deletion.md). Confirmed, cancellable requests are processed transactionally by a worker or an authorized administrator. Previous iteration: [focused UX simplification](docs/ux-simplification.md); earlier [navigation and Inbox](docs/navigation-inbox.md).

## Implemented

- Search / Trips / Inbox / Profile navigation, persisted unread notifications and independent actionable decisions.
- Unified upcoming/pending/history journeys, next-trip access and search prefill into an explicitly published passenger request.

- Six persistent district preferences and role-aware server-side discovery/search.
- Owned vehicle management, atomic bookings and driver-to-passenger offers.
- Safe public contact, persisted conversations, block support and notification outbox.

- Original ivory/navy/terracotta Ukrainian interface: home, search, trip details, create trip, my trips, requests, profile.
- Public real-data search with route, Kyiv date/time, seats, free-only filtering and pagination.
- Verified Telegram login; permanent internal user UUID; unique provider identity; profile ownership.
- Real PostgreSQL trip writes, driver identity from the authenticated session, server and form validation.
- Server-side revocable sessions, refresh rotation and logout. No browser localStorage credentials.
- Additive EF migrations and 18 named locations, without invented coordinates or seeded people/trips.
- Responsive layouts, Telegram safe areas/back navigation, reduced motion, self-hosted Cyrillic fonts.
- Passenger search requests with comments, private member details, two route points, driver-facing feed and owner-only closure/history.
- Lazy Leaflet/OSM maps in route setup and details; 18 source-linked area points, without live GPS or invented routing/ETA.

Bookings, driver offers, vehicle editing, public profiles and persisted trip conversations are implemented. Telegram delivery uses an opt-in persistent outbox. Passenger search requests reserve seats only after offer acceptance or booking confirmation. Payments, live location and ratings remain unavailable. Browser guests can view trips; publishing requires a real Telegram login.

## Windows prerequisites

- .NET SDK 10, Node.js 22.12+ (Node 24 works), npm.
- PostgreSQL 16+ locally **or** Docker Desktop with its engine running.
- A Telegram bot token from BotFather for real Mini App authentication. Public browsing needs no token.

All following commands use PowerShell from `E:\Sites\podorozi\podorozi` unless noted.

```powershell
Set-Location E:\Sites\podorozi\podorozi
dotnet tool restore
dotnet restore .\PoDorozi\PoDorozi.slnx
Push-Location frontend
npm ci
Pop-Location
```

## Database

### Docker option

```powershell
Copy-Item .env.example .env
notepad .env
# Replace POSTGRES_PASSWORD before starting the database.
docker compose up -d postgres
```

The database is `podorozi_dev`. Compose binds only to loopback and keeps a persistent named volume. `docker compose stop` preserves it; there is no automatic drop/recreate operation.

### Installed PostgreSQL option

Use pgAdmin to create a login role `podorozi` with a password and an owned database `podorozi_dev`, or use these PostgreSQL 16 CLI commands against your existing server:

```powershell
& 'C:\Program Files\PostgreSQL\16\bin\createuser.exe' -h localhost -p 5432 -U postgres --pwprompt podorozi
& 'C:\Program Files\PostgreSQL\16\bin\createdb.exe' -h localhost -p 5432 -U postgres --owner=podorozi podorozi_dev
```

Set the API connection string in the current terminal. `Read-Host` keeps it out of command history; the password is still part of this process's environment.

```powershell
$env:ConnectionStrings__DefaultConnection = Read-Host 'PostgreSQL connection string (Host=localhost;Port=5432;Database=podorozi_dev;Username=podorozi;Password=...)'
dotnet ef database update --project .\PoDorozi\PoDorozi.Infrastructure --startup-project .\PoDorozi\PoDorozi.Api
```

The initial migration includes schema, foreign keys, check constraints, indexes and named locations. The API does not apply migrations automatically. `EnsureCreated` is never used.

To save API configuration outside the repository, use User Secrets. This stdin variant avoids putting secret values in command arguments:

```powershell
$botTokenForSetup = Read-Host 'BotFather token' -MaskInput
@{ ConnectionStrings = @{ DefaultConnection = $env:ConnectionStrings__DefaultConnection }; Telegram = @{ BotToken = $botTokenForSetup } } |
    ConvertTo-Json -Depth 4 |
    dotnet user-secrets set --project .\PoDorozi\PoDorozi.Api
Remove-Variable botTokenForSetup
```

Alternatively set `$env:Telegram__BotToken = Read-Host 'BotFather token' -MaskInput` before starting the API. No token is supplied with this repository. Never put it in a `VITE_` variable. User Secrets load automatically in Development. The API's EF design-time factory now uses the same appsettings, Development User Secrets and environment overrides as the API; set `$env:ASPNETCORE_ENVIRONMENT = 'Development'` before EF commands. Production uses environment configuration or an external secret store.

## Start the API and frontend

Terminal 1, with the connection string environment variable or User Secrets configured:

```powershell
Set-Location E:\Sites\podorozi\podorozi
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project .\PoDorozi\PoDorozi.Api --launch-profile http
```

Terminal 2:

```powershell
Set-Location E:\Sites\podorozi\podorozi\frontend
if (-not (Test-Path .env.local)) { Copy-Item .env.example .env.local }
# Set your real t.me bot/app link in .env.local when available.
$env:API_PROXY_TARGET = 'http://localhost:5000'
npm run dev
```

Open [the app](http://127.0.0.1:5173), [Swagger UI](http://localhost:5000/swagger) or [OpenAPI JSON](http://localhost:5000/openapi/v1.json). Vite forwards `/api` to port 5000, so browser requests and cookies remain on one origin. Empty search results are expected until someone publishes a real trip. Stop the API before rebuilding its loaded DLLs on Windows.

`VITE_DEV_PREVIEW=1` adds a guest greeting and a development label only. It creates no identity or session, supplies no fake trips, and cannot authorize API calls.

## HTTPS and Telegram

For local desktop HTTPS, run `dotnet dev-certs https --trust`, then `dotnet run --project .\PoDorozi\PoDorozi.Api --launch-profile https`. The Vite proxy may continue to use the loopback HTTP listener on 5000.

For testing on a phone, expose the **frontend and proxied API through one HTTPS origin**. A free [Cloudflare Quick Tunnel](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/) works without an account or a paid service. Install `cloudflared` from its official distribution, then in a third terminal:

```powershell
cloudflared tunnel --url http://127.0.0.1:5173
```

Copy the generated **HTTPS** URL. Development Vite permits the scoped `.trycloudflare.com` hostname suffix while keeping host checking enabled. It preserves the public Host and normalizes Cloudflare's HTTPS scheme for the trusted loopback proxy. The backend therefore checks the actual same origin and issues Secure, HttpOnly, SameSite=None, Partitioned cookies with a `__Host-` name, including in Development. No per-tunnel host/origin restart or wildcard CORS is needed. Unrelated hosts and cross-origin unsafe requests are still rejected.

See [the complete Windows Telegram testing guide](docs/telegram-testing-windows.md) for exact commands, BotFather setup, expected responses and troubleshooting.

The tunnel is a temporary development endpoint and changes when restarted. It exposes your local app; stop it when finished. No tunnel is created automatically by the application.

In [BotFather](https://t.me/BotFather), select your bot with `/mybots`, configure its **Main Mini App** or **Bot Settings → Menu Button**, and set that HTTPS URL. Optionally register a named Mini App with `/newapp` for a `t.me/bot/app` link. Set `VITE_TELEGRAM_APP_URL` to your real link. Open it from Telegram so the official SDK supplies `initData`; opening the HTTPS URL in an ordinary browser remains a guest session. Details: [Telegram Mini Apps](https://core.telegram.org/bots/webapps#validating-data-received-via-the-mini-app).

Production: serve built `frontend/dist` with SPA fallback and proxy `/api` to Kestrel on the **same HTTPS origin**. Set `ASPNETCORE_ENVIRONMENT=Production`, `Security__AllowedOrigins__0` to that origin, and `ReverseProxy__KnownProxies__0` to the actual proxy IP if TLS terminates there. Do not trust arbitrary forwarded headers. Swagger is development-only. HTTPS cookies use Secure, HttpOnly, `__Host-`, SameSite=None and Partitioned for Telegram Web embedding; browser support for embedded cookies varies, so verify your target Telegram clients. Local Development over plain HTTP retains its separate non-Secure Lax cookie.

## Tests and builds

```powershell
dotnet build .\PoDorozi\PoDorozi.slnx
dotnet test .\PoDorozi\PoDorozi.slnx
Push-Location frontend
npm test
npm run build
Pop-Location
```

PostgreSQL integration tests require a PostgreSQL role with **CREATEDB**. They create a unique `podorozi_test_<uuid>` database, apply the real migration, exercise the real HTTP authentication and persistence paths, then drop only their own database. Existing databases are not reset. Without this variable, those tests are explicitly skipped; unit tests still run.

```powershell
$env:PODOROZI_TEST_POSTGRES = Read-Host 'PostgreSQL admin/test connection string (Database=postgres;...)'
dotnet test .\PoDorozi\PoDorozi.slnx
Remove-Item Env:PODOROZI_TEST_POSTGRES
```

Tests cover valid/tampered/expired/malformed Telegram data, unauthorized writes, business rules, persistence, filters/pagination, profile ownership, refresh rotation, expired/revoked sessions and CSRF. Frontend tests cover Kyiv summer/winter/DST conversion, form validation, submitted payload ownership and failure handling. Synthetic Telegram keys and identities exist **only in tests**, never in application startup or seed data.

## API smoke tests

```powershell
Invoke-RestMethod http://localhost:5000/health/live
Invoke-RestMethod http://localhost:5000/api/v1/locations
Invoke-RestMethod 'http://localhost:5000/api/v1/trips?page=1&pageSize=12&minSeats=1'
# Without a session: 401. Without X-PoDorozi: 1 on an unsafe request: 403.
Invoke-WebRequest http://localhost:5000/api/v1/users/me -SkipHttpErrorCheck
```

For an authenticated manual test, open the actual Mini App in Telegram, publish a trip, verify the detail page and My Trips, then reopen public search to see it. The browser sends validated login data and a required custom header; it never submits a driver ID. API examples are also in `PoDorozi/PoDorozi.Api/PoDorozi.Api.http`. Do not paste production `initData` into issue reports.

See [architecture](docs/architecture.md) and [verification record](docs/verification.md) for design decisions and the actual checks performed.
