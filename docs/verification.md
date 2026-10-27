# Sprint 1 verification · 27 October 2026

## Actual results

| Check | Result |
| --- | --- |
| Existing solution / project references reviewed | Four original .NET 10 projects preserved; reference direction already correct |
| Backend Release build | Passed as part of `dotnet test --configuration Release`; no compiler warnings/errors |
| Backend automated tests | **37 passed, 0 failed, 0 skipped**, including 11 real PostgreSQL HTTP integration tests |
| Frontend TypeScript / Vite production build | Passed; publication form split into its own chunk |
| Frontend automated tests | **7 passed**, including trip form submission/failure and Kyiv DST behavior |
| PostgreSQL migration | Applied successfully to isolated local `podorozi_dev` |
| Migration snapshot drift | `has-pending-model-changes`: none |
| npm production dependency audit | 0 vulnerabilities reported |
| .NET dependency vulnerability audit | No vulnerable packages reported, including transitive dependencies |
| Browser preview | Frontend returned HTTP 200; real proxied `/api/v1/trips` returned an empty paginated result |
| Responsive browser checks | Desktop 1366×900, mobile 360×740 and 430×600; no horizontal overflow on the two mobile sizes |
| Browser interactions | Real location options, route swapping, search query, guest authentication gate and Requests page verified |
| Git whitespace check | Passed |

Vite reports two harmless annotation warnings from the installed Zod package. The build completes. No application-generated fake trips, users, ratings or request successes were added.

## Verification environment

Docker Desktop's engine was stopped. Installed PostgreSQL **16** binaries were used to initialize a new isolated development cluster at `.local/postgres`, bound to **127.0.0.1:55432**, with user `podorozi`. This disposable verification cluster uses loopback trust authentication, contains no real user accounts or published trips, and is ignored by Git. It is separate from any existing PostgreSQL service/data directory. Use the password-based setup in README for continued development with real users.

Integration tests created their own unique `podorozi_test_<uuid>` databases on that cluster and removed them after each suite. Their Telegram identities and signing key are synthetic test fixtures; the API's production authentication handler, identity service and EF repositories were used without replacement or an authentication bypass. The app database retains only the 17 curated location rows.

The local review preview uses:

```text
Frontend: http://127.0.0.1:5173/
API:      http://localhost:5106/
Database: podorozi_dev on 127.0.0.1:55432
```

To restart that existing verification cluster if needed (no recreation):

```powershell
Set-Location E:\Sites\podorozi\podorozi
& 'C:\Program Files\PostgreSQL\16\bin\pg_ctl.exe' -D "$PWD\.local\postgres" -l "$PWD\.local\postgres.log" -o '-h 127.0.0.1 -p 55432 -c max_connections=40 -c shared_buffers=32MB' -w start
$env:ConnectionStrings__DefaultConnection = 'Host=127.0.0.1;Port=55432;Database=podorozi_dev;Username=podorozi'
dotnet run --project .\PoDorozi\PoDorozi.Api --launch-profile http
# In another terminal: Set-Location E:\Sites\podorozi\podorozi\frontend; npm run dev
```

Only run `pg_ctl start` when the cluster is stopped. After stopping the API/frontend with Ctrl+C, stop this owned cluster with:

```powershell
& 'C:\Program Files\PostgreSQL\16\bin\pg_ctl.exe' -D 'E:\Sites\podorozi\podorozi\.local\postgres' -m fast -w stop
```

## Requires your configuration / live validation

- Supply your real BotFather token on the server, database credentials and actual `VITE_TELEGRAM_APP_URL`.
- Register the HTTPS frontend URL in BotFather. Configure its exact Vite hostname and API allowed origin for tunnel development, or use a same-origin production reverse proxy.
- Open the actual Mini App inside Telegram, then confirm real profile data, publish a trip and verify it in public search and My Trips.
- Native Telegram client safe areas, keyboard behavior, back navigation and Telegram Web partitioned cookies need final device testing with your real bot. Code and browser breakpoints were checked; no device/client test is claimed.

There was no real bot token supplied in this task. A real Telegram-account end-to-end login was therefore **not performed**. The HMAC algorithm, freshness, session lifecycle, authorization and database persistence were tested independently using signed fixtures and a real PostgreSQL database.

## Source files added

- Root: `.config/dotnet-tools.json`, `.env.example`, `compose.yaml`, `README.md`.
- Domain: `Entities.cs`.
- Application: `Contracts.cs`.
- Infrastructure: `DependencyInjection.cs`; `Auth/{TelegramIdentityValidator,IdentityService,SessionService}.cs`; `Persistence/{AppDbContext,Configurations,TripRepository}.cs`; the initial migration, its designer and model snapshot.
- API: `ApiSupport.cs`; existing `Program.cs`, API HTTP examples, package references and Development settings updated; unused weather starter controller removed.
- Tests: `PoDorozi.Tests.csproj`, `TelegramTests.cs`, `TripRulesTests.cs`, `PostgresApiTests.cs`, `CookieTests.cs`.
- Frontend setup: `package.json`, lockfile, `index.html`, `tsconfig.json`, `vite.config.ts`, `.env.example`, `public/favicon.svg`, `src/main.tsx`.
- Frontend app/UI: `app/App.tsx`, `components/layout/AppLayout.tsx`, `components/ui/Primitives.tsx`, `styles/index.css`.
- Frontend features: `auth/AuthProvider.tsx`, `locations/LocationSelect.tsx`, `trips/{TripCard,TripList,CreateTripForm}.tsx`, `profile/ProfilePanel.tsx`, `requests/RequestsPanel.tsx`.
- Frontend pages: `HomePage`, `MyTripsPage`, `RequestsPage`, `ProfilePage`, `CreateTripPage`, `TripDetailsPage`.
- Platform/services/shared: platform interface, browser adapter, Telegram adapter, selection entrypoint; typed `services/api.ts`; shared types and Kyiv date utilities.
- Frontend tests: `shared/dates.test.ts`, `features/trips/CreateTripForm.test.tsx`.
- Documentation: `docs/architecture.md`, this verification record.

The original solution was extended, not replaced. No external deployment, paid service, bot messaging, credentials commit or real user-data import was performed.
