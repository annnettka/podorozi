# Real Telegram Mini App testing on Windows

For the latest passenger request/comment/map features, auth improvements and current QA results, see [product-iteration.md](product-iteration.md). The original verification below records the tunnel-preparation stage; the new migration is additive and has now also been applied.

The UI is unchanged. The connection path is:

```text
Telegram -> HTTPS https://<random>.trycloudflare.com
         -> cloudflared -> http://127.0.0.1:5173 (Vite)
         -> /api/* -> http://localhost:5000 (ASP.NET Core Development)
         -> the PostgreSQL database configured for the API
```

## Current verification

- `Telegram:BotToken` exists in the API's User Secrets; its value was not displayed or changed.
- `ConnectionStrings:DefaultConnection` exists. The existing initial migration was pending and the target public schema had no tables. Its additive `Up` operations were reviewed, then applied: no database drop, reset or deletion of existing data. `/api/v1/locations` now returns HTTP 200 and 17 locations.
- EF commands now load the API's actual Development configuration, including User Secrets. The initial migration is applied and the model has no pending changes.
- Backend solution build and **42 tests passed**, with **0 skipped**, including 14 PostgreSQL integration tests. Frontend build and **12 tests passed**.
- Temporary loopback Vite/API servers verified: a Quick Tunnel Host gets 200; unrelated/lookalike hosts get 403; proxied locations get 200; HTTPS forwarding produces Secure/HttpOnly/SameSite=None/Partitioned `__Host-` cookies; another tunnel Origin gets 403. Local HTTP continues to use a separate Lax cookie.
- Login, verified name/username loading, refresh, revocation and missing/demo authentication were exercised through the real API pipeline with signed test fixtures and isolated test databases. No test identity was inserted into the application database.
- `cloudflared` was not available on PATH during this check. No public tunnel or real Telegram-account login was started. Complete the manual steps below for that final device test. Browser support for third-party/partitioned cookies varies by Telegram client.

## 1. Restart the backend

Stop the currently running backend with Ctrl+C in its terminal (or stop debugging in Visual Studio) before rebuilding. This also releases Windows DLL locks and frees port 5000. Keep your PostgreSQL server running.

Terminal 1:

```powershell
Set-Location E:\Sites\podorozi\podorozi
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet tool restore
# Read-only migration status, using the existing Development User Secrets:
dotnet ef migrations list --project .\PoDorozi\PoDorozi.Infrastructure --startup-project .\PoDorozi\PoDorozi.Api
dotnet run --project .\PoDorozi\PoDorozi.Api --launch-profile http -- --urls http://localhost:5000
```

The token is already configured. Do not run `dotnet user-secrets list`, paste the token into a frontend environment file or include it in a tunnel command. Environment variables override User Secrets; remove only a stale override you deliberately set if you want User Secrets to be used.

For a different checkout/database with pending migrations, review them and run `dotnet ef database update --project .\PoDorozi\PoDorozi.Infrastructure --startup-project .\PoDorozi\PoDorozi.Api` while the same Development environment is set. Do not use `EnsureCreated`, `database drop` or recreate the database.

## 2. Restart the frontend

Stop the existing Vite terminal with Ctrl+C before restarting it.

Terminal 2:

```powershell
Set-Location E:\Sites\podorozi\podorozi\frontend
$env:API_PROXY_TARGET = 'http://localhost:5000'
npm run dev
```

Dependencies are already installed; a fresh checkout needs `npm ci` first. The explicit proxy variable also overrides an older `.env.local` setting. Vite reads server-only `API_PROXY_TARGET` from `.env`/`.env.local` as well. All browser API calls use relative `/api/v1/...` URLs with same-origin cookies.

`server.allowedHosts` uses the Vite suffix `.trycloudflare.com` only for Development serving. It is never `true`; production/preview configurations do not allow this suffix. Both local servers stay bound to loopback. No `0.0.0.0`, wildcard CORS or disabled host checking is required.

Optional local checks from another terminal:

```powershell
Invoke-RestMethod http://localhost:5000/health/live
Invoke-RestMethod http://127.0.0.1:5173/api/v1/locations
```

## 3. Start Cloudflare Quick Tunnel

If `cloudflared` is not installed, install the official package using Windows Package Manager and open a new terminal afterward:

```powershell
winget install --id Cloudflare.cloudflared --exact --source winget
```

Alternatively use the [official Windows download](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/downloads/#windows). [Quick Tunnels](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/) require no Cloudflare account, domain or paid plan.

Terminal 3:

```powershell
cloudflared --version
cloudflared tunnel --url http://127.0.0.1:5173
```

Keep this terminal open and copy the printed **HTTPS** URL, such as `https://<random>.trycloudflare.com`. Use your actual generated URL, not this example. Do not use `--http-host-header localhost`: the app needs the preserved public Host for its same-origin check. A separate tunnel to port 5000 is unnecessary.

You do not need to edit allowed hosts or API allowed origins each time the Quick Tunnel hostname changes. Vite preserves the public Host and forwards Cloudflare's normalized HTTPS scheme; the backend trusts only the immediate known local proxy and validates Origin against the request's own origin.

The URL exposes the development frontend while this process runs. Stop the tunnel with Ctrl+C when finished. If QUIC is blocked on your network, retry with `cloudflared tunnel --protocol http2 --url http://127.0.0.1:5173`. If cloudflared reports an existing configuration file prevents Quick Tunnels, follow its documented instructions to temporarily set aside that configuration; do not delete named-tunnel credentials.

## 4. Configure BotFather manually

These are **Telegram chat commands, not PowerShell commands**. Open [@BotFather](https://t.me/BotFather), ensure you select the **same bot whose token is in User Secrets**, then:

1. Send `/setmenubutton` and select your bot.
2. When asked for the URL, paste the generated `https://<random>.trycloudflare.com` URL.
3. When asked for the button text, enter `Відкрити ПоДорозі`.
4. Open the bot's chat and tap that menu button. If this is your first visit, press Start first.

You can instead configure the bot's **Main Mini App** through `/mybots` to get a Launch app button on its profile. Telegram documents both [menu button and Main Mini App launch methods](https://core.telegram.org/bots/webapps#launching-mini-apps-from-the-menu-button). `/setdomain` for a Telegram Login Widget is not required for this Mini App initData flow.

An optional `VITE_TELEGRAM_APP_URL` may point to your real Main Mini App link (`https://t.me/your_bot?startapp`) or registered named Mini App (`https://t.me/your_bot/your_app`). This only controls the existing guest-page link; it is not an authentication credential and is not necessary when you launch from the bot's menu button. Restart Vite if you change it.

## 5. Confirm real authentication on the device

- Open the application **using the bot's Mini App/menu button**. Opening the tunnel URL in a normal browser is intentionally anonymous.
- The frontend submits the SDK's raw `initData` to `/api/v1/auth/telegram`. The server checks Telegram HMAC, constant-time hash equality, auth_date freshness and required identity before storing/updating the internal user. Unverified `initDataUnsafe` is never used as an API identity.
- Confirm your real Telegram name and available username/avatar on Profile. Photos may be absent due to Telegram privacy settings.
- Publish a future trip, confirm it under My Trips and in public search, then check that Profile still works after navigation/refresh.
- Logout revokes the server session. To authenticate again after logout or after a 30-minute idle expiry, close and reopen the Mini App to obtain fresh signed initData. Login data older than five minutes is rejected.
- When Quick Tunnel restarts with a new hostname, update BotFather's URL, close the old Mini App and open the new one. Cookies are host-scoped and are not shared between tunnel hostnames or with localhost.

If inspecting network traffic, successful auth is 200; `/users/me` is 200 after login and 401 without a session. HTTPS cookies must show `__Host-podorozi_session`, Secure, HttpOnly, SameSite=None, Partitioned and path `/`, with no Domain. Never share the cookie, raw initData or bot token in screenshots/logs.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Cloudflare 502 | Both local servers are running; tunnel targets 127.0.0.1:5173; Vite proxies to localhost:5000. |
| Vite blocked host | Restart Vite with the updated Development config. Do not set `allowedHosts: true`. |
| API 503 / database errors | PostgreSQL is running; the configured connection is correct; migration status shows InitialCreate applied. |
| Login 401 | Same bot token and launch button; fresh Mini App initData; Windows date/time correct. Do not loosen validation. |
| Login succeeds but profile 401 | Restart backend with updated cookies; check Secure cookie and HTTPS forwarding; test native Telegram if the web client's third-party cookie policy blocks storage. |
| POST 403 | Preserve public Host/HTTPS scheme, use relative URLs and the existing `X-PoDorozi` header. Do not weaken CSRF or enable broad CORS. |
| Port or DLL in use | Stop the previously running API/Vite instance in its own terminal before restarting. |

The visual preview flag changes a guest greeting only; there is no demo login route, authenticated fixture user or real-authentication bypass in Development.
