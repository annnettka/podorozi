# Telegram-вхід у production: аудит і перевірка

Застосунок: `https://podorozi.online/`, бот **@PoDoroziLviv_bot**. Production-вхід залишається непідтвердженим до успішного справжнього запуску в Telegram. Під час цього аудиту агент не підключався до VPS, не отримував реального `initData` чи production-секретів і не змінював дані користувачів/поїздок.

## Що доведено, а що ще потрібно з'ясувати

Власниця повідомила: Mini App відкривається через бота, Профіль показує «Повернімося до ваших планів» і «Не вдалося підтвердити дані Telegram. Відкрийте застосунок знову», а `/health/live` та `/api/v1/locations` працюють. Warning-журнал старої версії був порожнім.

У поточному коді цей текст визначено в `PoDorozi/PoDorozi.Application/Contracts.cs`, у `IdentityRejectedException`. `PoDorozi/PoDorozi.Infrastructure/Auth/IdentityService.cs`, метод `SignIn`, спочатку викликає `validator.Validate(initData)` і лише потім відкриває транзакцію та створює/оновлює користувача. Endpoint `POST /api/v1/auth/telegram` у `PoDorozi/PoDorozi.Api/Program.cs` видає сесію лише після успішного `SignIn`.

Отже, **якщо на VPS працює ця реалізація**, повідомлення вказує на відхилення даних Telegram до створення користувача/сесії, а не на первинну помилку cookie чи аватара. Сам текст не розрізняє HMAC, формат, некоректний/майбутній `auth_date` та обов'язкові поля `user`. Статус і поточну версію бінарного файлу ще потрібно підтвердити. Наявність Telegram-заголовка в UI означає, що в цьому запуску початковий SDK/initData вже були розпізнані; дефект пізнього SDK, описаний нижче, не доводить причину цього production-відхилення.

Порожній журнал пояснюється старим `ApiExceptionHandler`: він логував лише помилки 500+, тоді як відхилене `initData` давало 401. HTTP 200 на locations доводить доступ до довідника, але не правильність Telegram-токена чи успішність авторизації.

**Точну production-причину поки не доведено.** Потрібні результат безпечного bot-check, синхронізація часу, статус POST і відповідний новий запис `PoDoroziAuth` з correlation ID. Не потрібно надсилати сам `initData`, ім'я, Telegram ID, токен або cookie.

## Повний шлях автентифікації

| Етап | Код і перевірка |
| --- | --- |
| Завантаження SDK | `frontend/index.html`: офіційний SDK у head перед React, з рекомендованим Telegram параметром `?64`. |
| Платформа / ready / viewport | `frontend/src/platform/index.ts`, `platform/telegram/index.ts`, `platform/telegram/launch.ts`: SDK і raw initData читаються при кожній спробі; ready/expand, viewport та BackButton збережено; обмежене повторне завантаження після недоступного SDK. |
| Передавання даних | `frontend/src/services/api.ts`: raw `WebApp.initData` передається незміненим рядком усередині JSON на відносний `/api/v1/auth/telegram`. `initDataUnsafe` не використовується. |
| HMAC | `TelegramIdentityValidator.cs`: UTF-8, вкладений HMAC-SHA256 з ключем `WebAppData`, сортування полів без hash, constant-time порівняння. Поле signature, якщо присутнє, включається у bot-token HMAC; Ed25519 third-party алгоритм тут не використовується. Алгоритм не послаблено. |
| Строк дії | Підпис перевіряється раніше, ніж `auth_date`. Типово 300 секунд, незмінний допуск часу з майбутнього 30 секунд. Підроблений старий payload не може ввімкнути відновлення сесії. |
| Користувач | `IdentityService.cs`: незмінний ключ `(telegram, Telegram ID)`, унікальне обмеження та обробка конкурентної реєстрації. З перевірених даних оновлюються displayName, username, photoUrl; район, контактні дозволи, сповіщення та навігація не перезаписуються. |
| Сесія | `SessionService.cs`: випадковий 256-бітний токен, у PostgreSQL лише SHA256-хеш, 30 хвилин до refresh, абсолютний максимум 7 днів, відкликання й атомарна ротація. |
| Cookie / Nginx | HTTPS, `__Host-podorozi_session`, Secure, HttpOnly, SameSite=None, Partitioned, Path=/, без Domain. Nginx зберігає `/api`, задає правильні Host/proto; API довіряє локальному проксі. Frontend використовує same-origin credentials і CSRF-header. |
| Профіль і React | `features/auth/bootstrap.ts`, `AuthProvider.tsx`: після login обов'язковий `/users/me` і збіг внутрішнього ID. До цього protected UI не відкривається. Повторні StrictMode-ефекти об'єднуються; старі приватні кеші очищуються. |
| Повторне відкриття | Свіжий Telegram-запуск повторно валідується. Для валідно підписаних, але старих launch-даних допускається лише вже автентифікована серверна сесія того самого Telegram ID. Чужа/підроблена launch-ідентичність не приймається. |
| Фото й ім'я | `ProfilePanel.tsx` показує серверний displayName із перевірених first_name + необов'язкового last_name, необов'язковий username і Avatar. Відсутність username/photo не заважає входу; Avatar показує ініціали та повторює завантаження при зміні перевіреного URL. |

Cookie-політика та HMAC відповідали архітектурі вже до цього оновлення. Synthetic-тести не доводять збереження cookie конкретним реальним Telegram WebView чи належність production-токена боту.

## Підтверджені виправлення коду

1. Раніше `frontend/src/platform/index.ts:3` обчислював `telegramPlatform() ?? browserPlatform` один раз при імпорті. Після пізнього SDK/initData кнопка Retry залишалася зі старою платформою. Тепер використано динамічні getters і bounded SDK recovery; це відтворено окремим тестом.
2. Раніше всі 401-відмови губилися в warning-діагностиці. Тепер `AuthenticationDiagnostics.cs` і `ApiExceptionHandler` записують лише фіксовані code/stage, status і correlationId. Внутрішні причини не повертаються звичайним користувачам; докладний код у ProblemDetails є лише у Development.
3. Уніфіковано `X-Correlation-ID` і `ProblemDetails.traceId`, зокрема після очищення response exception middleware. Приймаються лише 32 hex-символи, решта замінюється серверним ID. Немає логування payload, заголовків, токенів, cookie, SQL-параметрів чи профілів у новому auth-логері. Очікуваний анонімний `/users/me` 401 не засмічує warning-журнал.
4. SDK-, HTTP-, profile- і session-confirmation помилки розрізняються. HTTP-спроба входу має таймаут 10 секунд; SDK recovery — 3 секунди. Production UI показує зрозуміле повідомлення й код звернення, Development — також код етапу. Помилки мережі не стають успішним гостьовим входом.
5. Avatar раніше назавжди залишався в fallback після одного невдалого фото, навіть після зміни URL. Стан помилки тепер прив'язаний до конкретного URL.
6. Додано одноразовий `--CheckTelegramBot true` у deployment preflight. Він через захищену конфігурацію читає token, виконує HTTPS getMe і звіряє bot username. Вивід містить лише фіксовані code/stage. 401/невірний бот відрізняються від мережевого/Telegram 5xx збою. Ні URL із токеном, ні відповідь Telegram не виводяться. Звичайний API-startup не робить цю додаткову зовнішню перевірку.

Нових EF-міграцій чи змін бізнес-даних немає. Існуюча процедура deployment backup і forward-only міграцій залишається чинною.

## Коди діагностики

| Код | Джерело / наступна перевірка |
| --- | --- |
| TELEGRAM_SDK_UNAVAILABLE | Клієнт: офіційний SDK не завантажився в очікуваному Telegram-контексті; перевірити доступ до telegram.org. Серверного POST може не бути. |
| TELEGRAM_INIT_DATA_MISSING | Клієнт або сервер: немає raw launch-даних; перевірити Main App/Menu Button, не звичайне URL-посилання. |
| TELEGRAM_SIGNATURE_INVALID | Серверний stage=signature: HMAC не збігся або hash некоректний; перевірити bot-check і відповідність запущеного бота. Сам HMAC не відрізняє неправильний секрет від змінених даних. stage=format означає некоректне кодування/структуру; stage=user_payload — відсутні/некоректні обов'язкові поля вже після успішного HMAC. |
| TELEGRAM_AUTH_EXPIRED | stage=auth_date_expired: закрити й заново відкрити Mini App; stage=auth_date_future/invalid: перевірити UTC/NTP, тип даних. Не збільшувати допуски як обхід. |
| TELEGRAM_BOT_CONFIGURATION_INVALID | Порожня конфігурація або operator bot-check не підтвердив token/очікуваного бота. Відсутній token не тотожний невірному HMAC. |
| AUTH_REQUEST_FAILED | HTTP/мережа/сервер/429; status і correlationId зв'язують клієнт та сервер. Для bot-check недоступність Telegram не доводить хибний token. |
| SESSION_COOKIE_REJECTED | Login пройшов, але cookie-backed profile/refresh не підтверджує сесію. Це може бути cookie rejection, відкликання або гонка — код не є доказом конкретної браузерної політики. Перевірити 200 login → 401 me, attrs cookie, домен і HTTPS. |
| PROFILE_LOAD_FAILED | Сесію/профіль не вдалося прочитати через outage, помилку API/response. Для винятків на сервері використовується stage=server. |

Клієнтський код для серверної відмови може бути узагальненим. Авторитетна точна стадія — приватний `PoDoroziAuth` запис з тим самим correlation ID.

## Новий versioned release: PowerShell

Використовуйте PowerShell 7. Для повних PostgreSQL тестів `PODOROZI_TEST_POSTGRES` має вказувати на ізольований тестовий PostgreSQL із правом створення fixture-баз, а не на production. Без цієї змінної інтеграційні тести пропускаються; це не повна перевірка.

```powershell
Set-Location E:\Sites\podorozi\podorozi
$ReleaseId = 'telegram-auth-' + (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
.\scripts\deployment\Publish-Production.ps1 `
  -Runtime linux-x64 -ReleaseId $ReleaseId `
  -TelegramAppUrl 'https://t.me/PoDoroziLviv_bot?startapp' -RunTests

$VpsUser = Read-Host 'Ваш SSH login на VPS'
$Bundle = Join-Path (Get-Location) ".local\production\$ReleaseId.tar.gz"
scp $Bundle "$Bundle.sha256" "${VpsUser}@podorozi.online:~/"
if ($LASTEXITCODE) { throw 'SCP failed' }
ssh "${VpsUser}@podorozi.online"
```

Скрипт створює framework-dependent Linux x64 API та production React у власному build-каталозі, не чіпаючи залежності запущеного dev Vite. Development settings, User Secrets, база, фото/профілі користувачів і реальні `.env` не копіюються. Цей документ включено в архів. Перед upload перевірте очікуваний SSH host key.

## Ubuntu: stage і безпечна діагностика перед перемиканням

Ці команди виконує власниця на VPS. Уже наявні PostgreSQL, systemd, TLS і production paths зберігаються; повне перше налаштування описано в [основному runbook](production-ubuntu.md).

```bash
read -r -p 'Release ID з PowerShell: ' RELEASE_ID
[[ "$RELEASE_ID" =~ ^[a-zA-Z0-9][a-zA-Z0-9_-]{0,70}$ ]] || exit 1
cd "$HOME"
sha256sum -c "$RELEASE_ID.tar.gz.sha256" || exit 1
umask 077
STAGING=$(mktemp -d "$HOME/podorozi-auth-upload.XXXXXX")
tar -xzf "$RELEASE_ID.tar.gz" -C "$STAGING"
RELEASE="/opt/podorozi/releases/$RELEASE_ID"
sudo test ! -e "$RELEASE" || { echo 'Existing release: choose a new ID'; exit 1; }
sudo install -d -o root -g root -m 0755 "$RELEASE"
sudo cp -a "$STAGING/." "$RELEASE/"
sudo chown -R root:root "$RELEASE"
sudo find "$RELEASE" -type d -exec chmod 0755 {} +
sudo find "$RELEASE" -type f -exec chmod 0644 {} +
(cd "$RELEASE" && sha256sum -c SHA256SUMS) || exit 1

readlink -f /opt/podorozi/api
sha256sum /opt/podorozi/api/PoDorozi.Api.dll
date -u '+%Y-%m-%dT%H:%M:%SZ'
timedatectl show -p NTPSynchronized -p TimeUSec -p Timezone
sudo systemctl is-active podorozi.service
```

Перевірте в `/etc/podorozi/api.env` **локально у редакторі**, не через cat/printenv:

```bash
sudoedit /etc/podorozi/api.env
sudo chown root:root /etc/podorozi/api.env
sudo chmod 0600 /etc/podorozi/api.env
```

Публічна змінна має бути `Telegram__BotUsername=PoDoroziLviv_bot`. Секрет читається з `Telegram__BotToken` (ключ .NET `Telegram:BotToken`), а не з User Secrets на Windows. Не замінюйте token навмання. Лише якщо наступна перевірка доведе невідповідність, скопіюйте правильний production-token від цього бота у захищений файл. Всі секрети залишаються на сервері. Не змінюйте чинні connection string, allowed origins, proxy trust, secure-cookie або вік підпису заради обходу входу.

```bash
read -r -p 'Чинна production PostgreSQL database: ' DB
RUNTIME_ROLE=podorozi_app
# Якщо ваш реальний restricted runtime role має інше ім'я, задайте його тут.
sudo systemd-run --quiet --wait --collect --pipe \
  --property=User=podorozi-api --property=Group=podorozi-api \
  --property=EnvironmentFile=/etc/podorozi/api.env \
  --property="WorkingDirectory=$RELEASE/api" \
  --property=PrivateTmp=true --property=NoNewPrivileges=true --property=UMask=0077 \
  --setenv=ASPNETCORE_ENVIRONMENT=Production --setenv=DOTNET_ENVIRONMENT=Production \
  --setenv=DOTNET_EnableDiagnostics=0 \
  /usr/bin/dotnet "$RELEASE/api/PoDorozi.Api.dll" \
  --DeploymentCheck true --DeploymentDatabase "$DB" --DeploymentRole "$RUNTIME_ROLE" --CheckTelegramBot true
```

Успіх: `Deployment configuration and database identity verified` та `code=BOT_IDENTITY_VERIFIED stage=bot_identity`. Це не HMAC-перевірка реального Telegram launch: вона підтверджує, що налаштований token є валідним і належить очікуваному боту. `bot_identity_mismatch`, `bot_token_rejected`, `configuration` або `bot_api_unavailable` — різні результати, які можна безпечно надіслати без секретів. Сам transient unit не запускає API listener, worker, міграції та не змінює дані. Не вмикайте verbose HTTP tracing.

## Ubuntu: deployment на чинну інсталяцію

```bash
less "$RELEASE/migrations.sql"
# Після review: backup → forward-only SQL → grants → API/web switch → local health/auth rejection checks.
sudo bash "$RELEASE/ops/deploy.sh" "$RELEASE" "$DB" "$RUNTIME_ROLE" --reviewed-migrations
curl --fail --show-error https://podorozi.online/health/live
curl --fail --show-error https://podorozi.online/api/v1/locations
```

Нової міграції немає; generated SQL залишається ідемпотентним. Скрипт не скидає БД і не створює demo users. Він зберігає keys, робить захищений backup і не виконує автоматичний database rollback. Якщо чинні API/web paths ще є реальними каталогами, а не release symlinks, не обходьте відмову скрипта: використайте reviewed first-adoption крок основного runbook із backup.

Для кореляції в access log є необов'язкове оновлення Nginx. Авторизація і API correlation header не залежать від нього. Якщо це єдина конфігурація домену і вона не має власних змін, після review diff зробіть backup і застосуйте:

```bash
sudo install -d -o root -g root -m 0700 /var/backups/podorozi
sudo cp -a /etc/nginx/sites-available/podorozi "/var/backups/podorozi/nginx-before-auth-$(date -u +%Y%m%dT%H%M%S).conf"
sudo install -o root -g root -m 0644 "$RELEASE/ops/nginx.conf" /etc/nginx/sites-available/podorozi
sudo nginx -t && sudo systemctl reload nginx
```

Не перезаписуйте власні TLS/vhost зміни без порівняння. Для warning-діагностики API жодної нової logging-змінної не потрібно. За потреби короткого вікна успішних session-issued подій можна додати `Logging__LogLevel__PoDoroziAuth=Information` у захищений env і перезапустити сервіс; після перевірки повернути Warning. Це category без крапок у назві env, сумісна з systemd.

## Реальний Telegram-запуск і потрібні докази

1. У @BotFather виберіть **@PoDoroziLviv_bot**. Перевірте URL Main Mini App та Menu Button: `https://podorozi.online/`. Для меню — `/setmenubutton`; для Main App — налаштування Mini App цього бота. Звичайне URL-посилання/браузер не є авторизованим запуском.
2. Повністю закрийте Mini App і відкрийте знову з Main App. Повторіть окремо через Menu Button, щоб отримати свіжі дані. Не використовуйте стару вкладку/старий launch URL для першої перевірки.
3. Очікуваний ланцюжок Network: deletion-status 200 → auth/telegram 200 → users/me 200; Профіль показує ім'я/прізвище й доступне фото або ініціали. Username може бути відсутній. Перевірте закриття/повторне відкриття та стабільний власний профіль; не створюйте production-поїздки/бронювання лише для діагностики.
4. При помилці скопіюйте лише видимий **Код звернення**, UTC час спроби, HTTP-статуси auth/telegram і users/me. Якщо auth/telegram не викликаний, так і вкажіть. SDK-помилка може не мати відповідного серверного запису.
5. У Telegram Desktop Windows/Linux використайте версію з WebView inspection: Settings → Advanced → Experimental settings → Enable webview inspection, далі right click усередині Mini App → Inspect. Якщо цієї опції немає, офіційна інструкція Telegram рекомендує Desktop Beta. У DevTools → Network відфільтруйте `/api/v1/`, відкрийте Headers запиту й перепишіть **лише Status Code та response X-Correlation-ID**. Не експортуйте HAR, Copy as cURL, request payload, cookie/authorization headers або повний launch URL; вони можуть містити секретні дані.
6. На VPS використайте абсолютний шлях до journalctl, щоб уникнути попередньої помилки вставлення:

```bash
sudo /usr/bin/journalctl -u podorozi.service --since '10 minutes ago' --no-pager -o cat \
  | /usr/bin/grep -F 'Authentication code='

# Для однієї спроби:
read -r -p '32-символьний код звернення: ' CID
[[ "$CID" =~ ^[a-fA-F0-9]{32}$ ]] || exit 1
sudo /usr/bin/journalctl -u podorozi.service --since '15 minutes ago' --no-pager -o cat \
  | /usr/bin/grep -F 'Authentication code=' | /usr/bin/grep -F "$CID"
```

Надішліть лише ці фіксовані code/stage/correlation/status рядки, результати `bot-check` і `NTPSynchronized`, UTC час та HTTP-статуси. Якщо записів знову немає, перевірте, що справді активний новий release, спроба була свіжою і POST дійшов до API. Не робіть висновок, що token правильний лише з `/health/live`.

Вхід можна вважати виправленим у production тільки після справжніх 200 login + 200 me і правильного власного профілю в Telegram. До цього release-blocking перевірка залишається відкритою. Code-only rollback до сумісного release описано в основному runbook; database restore для цього оновлення не потрібен.

Першоджерело: [офіційні правила Telegram для SDK, підпису, Main App/Menu Button і WebView debugging](https://core.telegram.org/bots/webapps). Налаштування HMAC узгоджене з bot-token режимом; third-party Ed25519 режим має інший data-check-string і тут не підміняє серверну авторизацію.
