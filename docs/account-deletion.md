# Account deletion: policy and operations

Policy version: 2026-10-27. Applies to the data currently stored by PoDorozi, not to Telegram's own records or copies made by other participants.

## User workflow

Profile → Settings → Request account deletion loads current active-plan counts. A separate unchecked confirmation explains the consequences; the server requires `confirmed: true` and the current policy version. A submitted request is immediately saved in PostgreSQL and returned as **Pending, not deleted**. Repeated submission is idempotent. Old queue-only requests migrate to **AwaitingConfirmation**, never to automatic erasure.

The public profile/contact/avatar and discovery listings are hidden while pending. New trips, requests, bookings, accepted offers, vehicle/profile edits are blocked; existing participants can still communicate and cancel plans. The subject can cancel a pending request until the processing transaction wins the account lock. Cancellation restores visibility, erases the reason and leaves the account intact. Re-submission starts a new grace period/deadline on the same private request row.

## Processing deadline

- Ordinary processing begins after a **24-hour cancellation window**, then as soon as eligible. The background worker checks each minute, in batches of 25. This is a product recovery window, not a statutory delay entitlement.
- A published trip departed within the last 24 hours, including a confirmed passenger booking, protects the account until departure + 24 hours. No future-trip date can postpone deletion indefinitely: future plans are cancelled at processing. New commitments are blocked while pending.
- **Internal maximum: 28 days from confirmation**, chosen to fit within a calendar month. This is a service deadline, not a claim that Ukrainian law universally gives 28 days. No automatic extension. Worker errors retry after five minutes; failed/overdue requests remain visibly unfinished and raise server errors for operators. The operator must investigate before the deadline, monitor service uptime and communicate any lawful limitation promptly.
- Administrator processing uses exactly the same eligibility and transaction, including consent, grace and started-trip checks. There is no force-delete bypass.

## What the transaction does

1. Locks the subject against all account writers, then affected trips. Cancels the subject's future driver trips, pending/confirmed future passenger bookings, open requests and related pending/future accepted offers. Other participants receive generic system notifications without the reason or deletion-request status. Their own trips are not cancelled when a passenger leaves.
2. Erases the Telegram external login (including numeric Telegram ID), all sessions, profile fields/preferences, owned vehicles/license plates, own notifications/outbox, blocks, private booking/offer text, driver notes and precise custom pickup points. Shared private conversations lose **both sides' message text**, since either side can repeat the subject's personal data. This consequence is shown before confirmation.
3. Deletes unshared trips/requests. Preserves shared trip, booking, offer and conversation primary keys and foreign keys needed by the remaining participants. Replaces the original user with a fresh **per-context** `Видалений користувач` structural placeholder: no login, username, avatar, contact, original UUID mapping or cross-trip user identifier. Two deleted passengers on one trip remain distinct, avoiding unique-key collisions. Request coordinates become public named-location centroids. Shared route/time/seats/price/status remain accessible to authorized surviving participants. A deleted participant cannot receive new messages.
4. Physically deletes the original `Users` row. Detaches the receipt from that user, clears its reason, and commits **Completed** with a completion timestamp in the same transaction. Any failure rolls everything back. No response claims erasure before commit; a retry of a completed request is a no-op.

The retained shared route/time facts are also the surviving participant's own records. They are not a blanket legal archive of the deleted person's profile. Context known to another participant can still identify who travelled; placeholders must **not** be advertised as mathematical/irreversible anonymity. Once the last identifiable participant leaves, that transaction removes unowned shared records and unused placeholders. There is no reason to retain identity-bearing copies for analytics, speculative disputes or marketing. PoDorozi currently has no payment ledger or statutory financial-record feature. No arbitrary multi-year identity retention is introduced. If the operator has a concrete legal preservation obligation, it must establish its basis/scope/expiry and provide an accurate response; this release does not implement legal holds or silently preserve a copy of erased data.

## Retention schedule

| Data | Retention |
| --- | --- |
| Personal operational data of eligible subject | Erased in processing transaction; normally after 24 hours, internal maximum 28 days |
| Optional request reason | Only until cancellation or successful processing; never returned to administrators/public receipts |
| Completed/cancelled request receipt | 30 days from completion/cancellation, then automatic purge; opaque request ID, status/timestamps, policy version and sanitized technical outcome. Completed requests have no subject ID; cancelled requests retain their private ownership link only until expiry. |
| Unconfirmed legacy queue-only request | At most 90 days from creation, then purge of the request only; no account erasure without new confirmation |
| Shared structural history | Only to preserve remaining participants' records; no login, original subject UUID, personal text, precise pickup coordinates or profile |
| Backup copies/WAL/snapshots/replicas | Operator-enforced maximum 30-day rotation, encrypted/restricted and beyond ordinary application use; erasure from a live DB does not instantly erase old backup bytes |
| Logs | Do not log initData, cookies, bot tokens, deletion reasons or profile/SQL parameter values. Infrastructure logs containing identifiers must have operator-enforced retention of at most 30 days. |

The repository does not operate a backup service or log collector, so it cannot enforce external backup/log expiry. Configure those systems before public rollout. After a restore, keep the app/notification/deletion workers offline, reconcile all confirmed deletions since the restored snapshot from a restricted recovery ledger, reapply erasure, then reopen traffic. Keep the minimum recovery ledger only through the last affected backup's expiry (maximum 30 days after completion); restrict it to recovery operators and purge it. A dump must never silently resurrect erased accounts. Ordinary admin queue/receipts deliberately omit subject identifiers after completion and cannot replace this recovery procedure. Any new personal-data sink requires an update to the erasure transaction, policy and tests before deployment.

The result is available after session revocation via a random 256-bit **read-only receipt**, stored as a SHA-256 hash server-side and an HttpOnly cookie client-side. HTTPS cookies use the same Secure/SameSite/Partitioned settings as sessions; receipt status includes no profile/reason/counts. The receipt cannot cancel, authenticate, or process accounts. The app checks it before Telegram login to avoid silently recreating a just-deleted account; creating a new account is an explicit action. Losing this cookie means losing this anonymous completion receipt. No identifying Telegram record is retained merely to recognize a future re-registration.

## Administrator setup on Windows

The default allowlist is empty: every ordinary user is denied by the server. A hidden UI link is not the authorization boundary. Sign in as the intended administrator through verified Telegram, obtain **your own** `id` from the authenticated `/api/v1/users/me` response (internal UUID, not `telegramUserId`), then configure that UUID server-side:

```powershell
Set-Location E:\Sites\podorozi\podorozi
dotnet user-secrets set 'AccountDeletion:AdministratorUserIds:0' '<VERIFIED-ADMIN-INTERNAL-USER-GUID>' --project .\PoDorozi\PoDorozi.Api
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project .\PoDorozi\PoDorozi.Api --launch-profile http
```

For production, use deployment configuration `AccountDeletion__AdministratorUserIds__0`; never a Vite variable, claimed Telegram payload field, query parameter or a public role-edit endpoint. Restart the backend after changing configuration. Do not make a developer/demo identity an administrator.

In the signed-in administrator's Profile → Settings open **Адміністрування видалення**. It shows up to 100 rows, pending first and oldest deadlines first, technical request IDs, due dates, failures and completion states. Choose **Обробити заявку** then **Підтвердити обробку**. Successful processing refreshes the queue; eligibility rejection or processing failure stays visible. Ordinary users get 403, guests 401. API equivalents:

- `GET /api/v1/admin/account-deletions/access`
- `GET /api/v1/admin/account-deletions`
- `POST /api/v1/admin/account-deletions/{requestId}/process` using the normal authenticated cookie and `X-PoDorozi: 1` / same-origin protection.

`AccountDeletion:WorkerEnabled` defaults to true. Keeping the backend running is required for automatic processing and receipt purging. Tests explicitly disable the hosted worker and exercise it independently against disposable databases. Disabling it for maintenance does not stop the processing deadline; schedule catch-up and monitor overdue requests. Do not downgrade the lifecycle migration after completed requests: erased identities cannot be restored by a reverse schema migration.

Apply the additive migration before restarting an older running backend:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project .\PoDorozi\PoDorozi.Infrastructure --startup-project .\PoDorozi\PoDorozi.Api
```

## Privacy basis and deployment responsibilities

Ukrainian Law No. 2297-VI, particularly Articles 6, 8, 15 and 21, governs purpose limitation, subject rights, erasure and required notices. See the [official law](https://zakon.rada.gov.ua/go/2297-17). Where GDPR's territorial scope applies, erasure and exceptions must be assessed under Articles 5, 12, 17 and 19; the Commission describes [erasure and response within one month](https://commission.europa.eu/law/law-topic/data-protection/information-individuals_en). Neither a product timer nor a blanket retention period establishes compliance by itself.

The operator must publish its controller identity and a working privacy contact, assess actual jurisdiction and any concrete retention obligations, handle escalations/complaints, enforce external backup/log retention, and issue any required notices to recipients/processors. Existing private system updates and the completion receipt support the product workflow; they do not replace legal notices to external processors. The code does not promise erasure from Telegram, another user's screenshots or external systems it does not control.

## Verification on 2026-10-27

- Backend: 100 tests passed, including 14 dedicated lifecycle tests with real disposable PostgreSQL databases. Coverage includes consent, ownership/idempotency, cancellation, processing and revocation, anonymous receipts, administrator authorization, active-trip protection, failure rollback, cancellation/processing concurrency, automatic worker processing, receipt expiry, per-context uniqueness, preserved past/shared records and removal after the last participant leaves.
- Frontend: 71 tests passed, including confirmation/cancellation/error flows, authorized administrator controls and prevention of silent account recreation after a verified completion receipt.
- Backend and frontend builds passed. EF reports no pending model changes.
- Additive migration `20261027183038_AccountDeletionLifecycle` was applied to the configured Development database. Existing application rows were not reset or deleted; legacy requests remain AwaitingConfirmation. Actual erasure tests used disposable databases only. The temporary test PostgreSQL cluster was stopped afterward.
- Restart the old backend process to load the new endpoints and worker. Verify the workflow in a real Telegram client with a dedicated test account; automated DOM tests do not replace native Telegram UI testing. Configure the administrator allowlist, controller/privacy contact and external backup/log policy before public rollout.

## Road/location data added by the next iteration

The erasure transaction also deletes owned route plans (including private drafts, geometry, labels, waypoints and spatial segments), the driver's latest fix and precise agreed pickup/drop-off coordinates. An InProgress trip adds a bounded protection window of 12 hours from start; after the cancellation grace, remaining abandoned active plans can be cancelled during erasure rather than postponed indefinitely. See [road mobility retention](road-mobility.md) for short-lived GPS, precise-stop cleanup and terminal route-geometry expiry. These additions do not retain raw GPS traces or weaken shared-history integrity.
