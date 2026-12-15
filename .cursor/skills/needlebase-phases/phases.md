# NeedleBase slices

Status and acceptance for each implementation slice. Most slices are built. Confirm with the user before starting later work. Every slice must follow [engineering-review](../needlebase-architecture/engineering-review.md) and [code-quality-performance](../needlebase-architecture/code-quality-performance.md). Journey acceptance: [journeys.md](../needlebase-uiux/journeys.md).

| Slice | Focus | Status |
|-------|-------|--------|
| 0 | Scaffold: sln, Clean Architecture, health, README | Built |
| 1 | Auth + Business tenancy (JWT, refresh, register shop) | Built |
| 2 | Customers + measurements | Built (code gaps G1, G4, G5 closed 20 Oct 2026: [code-gaps.md](code-gaps.md)) |
| 3 | Orders + production status (mobile primary) | Built (mobile data syncs via Slice 4) |
| 4 | Offline sync push/pull + DeletedItem + SyncChip | Code done 20 Oct 2026; Journey 2 **passes on one device** (26 Nov 2026); two-device run open; G15 polish code done 26 Nov 2026 ([G15h](code-gaps.md#g15-smaller-issues-from-the-26-nov-run-p3-batch)) |
| 5 | Payments + balances + receipts (conflict-safe) | Code done 22 Oct 2026; Journey 4 **passes** on the emulator (26 Nov 2026); Journey 1 steps 6–7 device run and second-device checks open |
| 6 | Web dashboard + production board | Code done 22 Oct 2026; Journey 3 **pass** (26 Nov 2026) after the assign UI, see [G14](code-gaps.md#g14-no-way-to-assign-an-order-to-staff--done-26-nov-2026) |
| 7 | Staff invites + role-limited UI | Code done 26 Oct 2026; Journey 5 **passes** (26 Nov 2026; Tailor crash fixed, [G13](code-gaps.md) done) |
| 8 | Licensing, WhatsApp and polish | Platform licensing, the read-only lock, WhatsApp (tap-to-send + automatic sending) and pending-sync badges are built and committed. **Plans steps 1–6 built (26 Nov 2026):** PlanCatalog, server staff caps, Free, upgrade from Free, export and usage display, paid emails. **Step 7 in progress:** PDF receipts, customer email and profit/monthly reports done (26 Nov 2026: `/api/reports/monthly`, web `/Reports`, phone More → Monthly reports); expenses (step 7b-2) built 27–30 Nov 2026 (chunks 1–9; J6 PASS 30 Nov 2026; landing/legal wording awaits sign-off) — [expenses-plan.md](../needlebase-plans/expenses-plan.md), Journey J6; then photos (step 7c) via Cloudflare R2 (see [needlebase-plans](../needlebase-plans/SKILL.md)). |

---

## Slice 0 acceptance — Scaffold

- `NeedleBase.sln` with Domain, Application, Infrastructure, Api, Web, Mobile, Mobile.Data (+ test projects stubbed or present)
- Dependency rule enforced (no Web→SQL; no Mobile→Infrastructure/Api project refs)
- Api `/health/live` (and ready stub or DB-ready when SQL wired)
- README: how to restore/build/run Api + Web; secrets via user secrets / env — never committed
- Package baselines: NUlid, EF Core targets documented; no unused Mediator/Redis “for later”

## Slice 1 acceptance — Auth + Business

- Register business + owner; login; JWT + refresh tokens; `X-Auth-Token` → Authorization mapping for mobile
- Claims include `sub`, `business_id`, `role` (Owner for first user)
- All tenant queries prepared to filter `BusinessId` (global filter or explicit — document which)
- Mobile: secure token store; splash/session path; **no** `ClearTokens()` on transient offline/refresh failure
- Web: AuthApi + NeedleBaseApi HttpClients; cookie/session; fail if `Api:BaseUrl` missing
- ULID string IDs (NUlid) from the start
- Tests: auth happy path + unauthorized; BusinessId required on protected endpoints

## Slice 2 acceptance — Customers + measurements

- Domain: `Customer`, `MeasurementProfile` with BusinessId; Application DTOs (list vs detail)
- Api CRUD authorized + BusinessId scoped; paginated lists; `AsNoTracking` reads
- Mobile: Customers tab; add/edit; measurements with garment template; local SQLite save
- Toast/copy: “Saved on this device” when offline path exists (full sync may still be Slice 4)
- Web: Customers list/detail deferred to Slice 6 (oversight) — mobile-only for this slice
- Field limits consistent Domain + EF + DTOs + MAUI validation in the **same** slice
- Journey 1 steps 3–4 pass for customers/measurements

## Slice 3 acceptance — Orders + production

- Domain: `Order`, `OrderLine`; statuses `New → Cutting → Sewing → Fitting → Ready → Collected` (+ Cancelled); Overdue derived
- New Order wizard on mobile; measurement snapshot on lines; order ref ULID/readable as designed
- Status updates on order detail; role rules: Tailor limited when staff exists (full staff gate in Slice 7)
- Api order endpoints BusinessId scoped; list DTOs slim
- Mobile Orders tab; new order from Home, Orders and a customer page; compiled bindings; busy guards
- Journey 1 step 5 (order create) and status visible on detail

## Slice 4 acceptance — Offline sync (Journey 2)

- `SyncQueueItem`, `DeviceInfo` in Mobile.Data; auto-queue on SaveChanges unless `SuppressSyncQueue`
- `POST api/sync/push` + pull since `LastSync` + `DeletedItem` processing; BusinessId on all ops
- Pull apply uses `SuppressSyncQueue` + `finally` reset; batch size (~200); single orchestrator + semaphores
- Idempotent on client ULIDs — reopen + sync does **not** duplicate
- SyncChip + Sync details: Offline / Waiting to sync / Syncing / Synced / Failed
- Token honesty: transient refresh failure does not wipe queue or force login
- Journey 2 fully passes

**Slice 4 status (20 Oct 2026):** all items above built [code] except the device run of Journey 2.
**Device run 26 Nov 2026 (one Pixel 7 API 35 emulator, local Api):** Journey 2 passes on one device: airplane mode → New order shows "Saved on this device" toast + "Not synced yet" badge; force-stop + reopen keeps the badge and "Offline · 1 to sync"; back online → Synced, server has exactly one copy (also after a second Sync now), Sync details "Everything on this device is synced." Two-device run still open (only one emulator).
Server: `Api/Controllers/SyncController.cs`, `Application/Sync/*`, `Domain/Entities/DeletedItem.cs`, migration `20261020131925_Sync`.
Mobile: `Mobile.Data/Data/SyncQueueItem.cs`, `SyncQueueWriter.cs`, `Mobile.Data/Sync/SyncEngine.cs`, migrator v4, `Mobile/Services/SyncService.cs`, `TokenRefreshHandler.cs`, `HttpSyncApi.cs`, Home SyncChip + `SyncDetailsPage`.
Tests: `Api.Tests/SyncEndpointTests`, `Mobile.Tests/SyncEngineTests`, `LocalSchemaMigratorTests`.
Edge-case audit fixes (20 Oct 2026): commit-ordered pull (txid + snapshot cap), tombstone retention/resurrection, parent-deleted/delete-refused conflicts, deferred children, Discard, re-sign-in without wipe, non-retryable 400/403, Retry-After; migration `20261020135519_SyncTxOrder`, migrator v5; tests `Api.Tests/SyncEdgeCaseApiTests`, `Mobile.Tests/SyncEdgeCaseTests`.

Second audit fixes (20 Oct 2026): adoption of pre-sync rows (ServerKnown, migrator v6), discard impact prompt, other-account sign-in prompt, shared decimal parser + amount rules, sync epoch (`SyncState`, recover resync), refresh grace window, per-user sync rate limit, StopAsync before wipe, accent-folded search (makes commit 97b1d85's "accent-insensitive" claim true), SQLite busy timeout + storage-full copy, order-line snapshots; migration `20261020153002_SyncEpochRefreshGrace`.

Third audit fixes (21 Oct 2026): lenient sync push, Android Back guard (`IBackAware`), foreground/periodic/pull-to-refresh sync, wipe on deactivation (`AccessRevokedService`), +233 phone normalisation + duplicate warning, server search keys, optional `baseModifiedUtc` → 409 `STALE_UPDATE`, refresh rate-limit policy + forwarded headers, 118 in cap, page cap, en-GH line totals, background epoch bump (503 `SYNC_MAINTENANCE`), per email+IP login throttle (no lockout), changed-only measurement checks; migration `20261021094529_CustomerSearchKeysPhone`, migrator v7. Device checks still open: Back during save, resume sync, duplicate prompt, deactivation wipe, v7 upgrade.
Device speed (22 Oct 2026): cached Orders/Customers lists, WAL, icon fix, Release profiled AOT — see [code-gaps](code-gaps.md) "Device speed" and G12. Slice 4 device checks added: Orders/Customers tabs during a real (reachable-API) sync and after a pull that changes rows; wipe on a WAL database leaves no `-wal`/`-shm`.
Deviations (conservative): pull is by opaque cursor (not a raw `LastSync` time); no per-business distributed lock (the skill marks it optional; push is idempotent instead). Mark Done after Journey 2 passes on two devices.

## Slice 5 acceptance — Payments (Journey 1 deposit + Journey 4)

- Domain: `Payment`; methods Cash/MoMo/Bank/Other; balances = order total − sum(payments)
- Record deposit and additional payments; receipt preview/share; offline = local record + pending sync
- **No silent overwrite** on payment conflicts — conflict payload + UI resolution
- Api + mobile sync rules aligned; payments never look provider-confirmed when only local
- Journey 1 step 6–7 and Journey 4 pass

**Slice 5 status (22 Oct 2026):** built [code] except the device run of the journeys (the phone was signed out).
**Device run 26 Nov 2026:** Journey 4 passes on the emulator: GH₵200 Cash then GH₵300 MoMo offline on a GH₵800 order → "GH₵ 300.00 left", receipt shows business header, method, totals and "Recorded on this device"; Share PDF receipt opens the Android share sheet with `NeedleBase-receipt-<ref>.pdf`; after sync the Api returns both payments (paid 500) and web order detail shows GH₵ 300.00 left. Second-device and void-race checks still open.
Server: `Domain/Entities/Payment.cs`, `Domain/Enums/PaymentMethod.cs`, `Application/Payments/*` (`PaymentRules`, `PaymentService`), `Contracts/Payments/PaymentDtos.cs`, `Api/Controllers/PaymentsController.cs`, sync pull phase 4 (`SyncCursor.PhasePayments`, cursor stays v2), migration `20261022084825_Payments` (+ `trg_payments_sync_tx`).
Mobile: migrator v8 (`Payments`, FK cascade to Orders), `PaymentLocalService`, `PaymentsPage` (tab), `RecordPaymentPage`, `PaymentReceiptPage` (text share), Order detail payments section; SyncEngine payment push/pull/defer/prune/conflicts.
Tests: `Api.Tests/PaymentApiTests`, `Mobile.Tests/PaymentSyncTests`, `Domain.Tests/PaymentTests`, `Application.Tests/PaymentRulesTests`.
Decisions (defaults): payments are immutable — fix by **void** (one-way, first reason wins), no edit/delete/refunds; balance = total − non-voided payments; REST/device entry refuses overpay (`PAYMENT_EXCEEDS_BALANCE`) and Cancelled orders (`PAYMENT_ORDER_LOCKED`), Collected orders still take payments while a balance remains; sync push is lenient (offline money is real: overpay/cancelled stored, shown as "overpaid"); Owner + Manager only (reads too) — Tailor gets 403 `PAYMENT_FORBIDDEN` and the UI hides payments; order delete refused while payments exist (409 `ORDER_HAS_PAYMENTS` / sync DeleteRefused); same payment id with different content → `SYNC_PAYMENT_MISMATCH` conflict (Keep mine = keep both under a new id, Keep theirs = server copy); recording starts from Order detail.
Deferred: deposit step inside the order wizard (record from Order detail right after create); Payments tab search/paging beyond 100 rows; per-row pending badges in lists (Slice 8). PDF receipt share is plans step 7a (in progress); print/web PDF and photos (R2) remain later.
Edge-case audit (22 Oct 2026): REST/sync payment writes lock the order row + a per-id advisory lock (no overpay race, no duplicate on concurrent same-id, delete-vs-record never 500s); order delete runs under the same order lock; sync pull skips payments for Tailors and resets their payments position (promotion re-pulls all); Tailor phone purges synced payment copies (queued ones kept) and resyncs; amount parser accepts "10,50"/"1,000"/"GH¢", refuses "1.000" and minus; receipt share omits the internal note; cancelled orders show "Order cancelled · GH₵ X recorded"; Payments tab cache keyed by role + "latest 100" note; Record payment honours the Android Back guard; Sync details has payment-specific conflict wording ("Restore order", "Keep both"/"Use theirs").
Second audit (22 Oct 2026): Tailor purge only removes server-confirmed copies; `PAYMENT_EXCEEDS_BALANCE` is 409 with the "Only GH₵ X is left" detail; void is serialised (first reason wins under concurrency); REST refuses payment dates more than 5 min ahead or before 2020, sync dates them "now"; sync stores unknown methods from newer apps as Other with "[label]" in the note; concurrent same-id pushes return PaymentMismatch (not Rejected); Order detail balance live-refreshes; method radio buttons have spoken names.
Device checks still open: record deposit offline → sync → second device sees balance; void on device A while B records; receipt share sheet; Tailor hides payments; v8 upgrade on an existing DB.

## Slice 6 acceptance — Web oversight (Journey 3)

- Web shell: sidebar IA from uiux; Dashboard + Production board + Orders
- Production board shows status columns/cards + assignee when present
- All data via Api HTTP; pagination/filter server-side; parallel independent fetches where useful
- Role-aware nav (hide Staff/Subscription until Slice 7/8 if not ready — do not fake)
- Journey 3 passes (mobile status/assign → visible on web)

**Slice 6 status (22 Oct 2026):** built [code]; Journey 3 not yet run end to end in a browser with a signed-in phone.
**Device + browser run 26 Nov 2026:** status → Sewing on the phone shows on the web Dashboard and Production board. Assignment could not be done in the product: no phone or web screen sets an order's assignee (only sync DTO + Staff reassign-orders); it was set in the dev database to continue. Then web shows "Assigned to Kofi Asante"; Tailor board defaults to Assigned to me; Tailor gets 403 `ORDER_NOT_ASSIGNED` and no status control on an order assigned to someone else (web + phone). Journey 3 was partial until an assign control existed.
**Re-run 26 Nov 2026 after G14 (done): Journey 3 PASS** with no database edits: Owner assigns on the phone (Edit order → Assigned to) and on the web (Order detail → Assigned to); both directions sync; Kofi's board lists the order; Tailor sees the name only, no picker, and can change status on his order.
Api: `GET api/dashboard/summary` (`Application/Dashboard/DashboardService.cs`, `Contracts/Dashboard`), `GET api/staff/names` (active members of the business: user id, name, role; no email/phone; max 500), `GET api/orders` gains `sort=due` (due date, no-date last), `status=open` (not Collected/Cancelled) and `assignedTo=me|<userId>`; `OrderListItemDto.AssignedToUserId`. No migration.
Web: sidebar shell (`_Layout`, `_NavLinks`; collapses to a top menu below 768px), Dashboard (`Pages/Index`), Production board (`Pages/Production`), Orders list + detail with status change (`Pages/Orders`), Customers list, Payments list (Owner/Manager). Typed client `Services/NeedleBaseApi` + `ApiResult` (ok / ProblemDetails / offline); `AppPageModel` maps 401 → login, 403/other → page message.
Tests: `Web.Tests` (client, page models, role gating, error mapping, 401 handler, rendered pages against a fake Api), `Api.Tests/DashboardApiTests`.
Decisions (defaults): web is read-mostly — the only write is order status change (PATCH with `baseModifiedUtc`, STALE_UPDATE shows the fresh order); creating/editing customers, measurements, orders, assignment and recording payments stay in the app for now; board moves go through Order detail (no drag and drop); each board column shows the 30 earliest-due cards with a "See all" link; Tailors' board starts on "Assigned to me" (toggle to everyone); money (dashboard totals, payments, order balance) shown only when the cookie role is Owner/Manager **and** the Api returns it; outstanding = sum of positive balances on non-cancelled orders; "received" uses Accra calendar days; Staff, Settings, Subscription and Measurements are not in the nav until built (Reports added for Owner/Manager in plan step 7b); a 403 from the Api no longer signs the user out.
Edge-case audit (22 Oct 2026): order status PATCH now locks the order row (two PATCHes with the same `baseModifiedUtc` can't both win); a STALE reply when the order already has the requested status shows "Status is X" (double submit); web token refresh no longer re-reads the cookie per call (parallel page fetches raced on HttpContext and could restore the pre-refresh token), refresh sign-out happens inside the per-user lock, the cached identity is cloned before claims change; only connection-refused calls are retried (a timed-out PATCH is never replayed; no 3 × 30 s waits); bare 502/503/504 show the offline state; signed-in pages send `Cache-Control: no-store` (static files keep caching); forwarded headers run first (no HTTPS redirect loop behind a proxy); antiforgery/404 errors show a friendly Error page; Orders keeps `assigned=me` from the board's "See all"; lists show "past the end" instead of "no orders" for a stale page link; `assignedTo=me` without a user id matches nothing; dashboard outstanding is one query; keyboard focus rings on nav/cards.
Known limits (decisions): a role change takes effect on the web at the next token refresh (the Api's JWT role is authoritative until then); one business per user (no switching); Tailors see order totals (not payments/balances); staff names include each member's role; no extra index for `assignedTo` (Status/DueDate indexes cover current tenant sizes).
Deferred at the time: web create/edit forms (built later — WC1–WC7, [web-plan.md](../needlebase-plans/web-plan.md) §5A); auto-refresh (the page shows data as of load — refresh to see phone changes); customer detail page.

## Slice 7 acceptance — Staff + roles (Journey 5)

- `Invitation`, `StaffMembership`; roles Owner / Manager / Tailor
- Invite accept flow; Tailor: no Staff/Subscription; Payments hidden by default; assigned orders only where applicable
- Policies: `RequireOwner`, `RequireManagerOrOwner`, `RequireStaff`
- Mobile + Web nav filtered by role
- Solo businesses still work with zero staff
- Journey 5 passes

**Slice 7 status (26 Oct 2026):** built [code]; Journey 5 not yet run on a device (none connected) or in a browser.
**Device + browser run 26 Nov 2026:** invite on phone (plain role summary) → accept on web → web Staff shows "Accepted · 26 Nov 2026"; second invite accepted on the phone. Tailor nav (web + phone): no Staff, License, Reports, WhatsApp, Export, Payments tab; /Payments, /Staff, /Settings/License, /Reports show owner-only messages. **Bug:** Tailor taps the Home "Payment" quick action → app crashes (`HomeViewModel.RecordPaymentAsync` → `//main/PaymentsPage`, route missing for Tailors). Fixed the same day (code-gaps G13): the Tailor Home has no Payment action and nothing crashes; Owner unchanged. Journey 5 passes.
Server: `Domain/Entities/Invitation.cs` (7-day code, Pending/Accepted/Revoked/Expired), `StaffMembership.ChangeRole/Deactivate/Reactivate` (never the Owner), `Infrastructure/Staff/StaffService.cs`, `AuthService` accept-invite (row lock, one use) + change-password, `Api/Controllers/StaffController.cs` (`GET api/staff` Manager/Owner; invite, revoke, role, deactivate, reactivate Owner only), `POST api/auth/invite-preview|accept-invite` (anonymous, throttled per IP) and `change-password` (RequireStaff); migration `20261026084543_Invitations`. Codes in `StaffErrorMessages` (`INVITE_*`, `STAFF_*`, `PASSWORD_*`); `ORDER_NOT_ASSIGNED` (403) when a Tailor moves an order assigned to someone else (REST + sync).
Web: `Pages/Staff` (Owner manages, Manager views), `Pages/Account/AcceptInvite` (+ link on sign-in), `Pages/Profile/Password` (link next to Sign out); Staff nav for Owner/Manager; Tailor status control only on own/unassigned orders.
Mobile: `MorePage` (Staff for Owner/Manager, Change password, About), `StaffPage` (online only; share code via the share sheet), `AcceptInvitePage` (from sign-in), `ChangePasswordPage`; Payments tab hidden for Tailors; order status picker hidden on others' orders for Tailors.
Tests: `Api.Tests/StaffApiTests`, `Web.Tests/StaffPageTests`, `Mobile.Tests/StaffMobileTests`, `Domain.Tests/InvitationTests`, `Application.Tests/StaffRulesTests`.
Decisions (defaults): no email/SMS provider, so the owner shares the code by hand (WhatsApp/SMS/in person) and it is shown once (only a SHA-256 hash is stored); one account = one business, so an email that already has an account can't be invited; re-inviting an email cancels its old code; max 20 open invites; only the Owner changes staff; Owner can't be changed/deactivated and nobody changes themselves; role change/deactivation rotate the user's security stamp (old tokens fail, refresh gives the new role or `NO_MEMBERSHIP` → the phone wipes its data); sign-in for a turned-off member says `ACCOUNT_DEACTIVATED`; password change signs out every other device (refresh tokens deleted) and keeps this one; Tailors still receive all orders in sync (needed offline) but can only move their own or unassigned ones.
Slice 7b (26 Oct 2026): Gmail SMTP email (MailKit, config/user-secrets only; off → codes shared by hand + startup warning); invite codes also emailed; Forgot/Reset password on web + mobile (shown only when email is configured; 8-digit hashed single-use code, 30 min, 5 tries, 3/hour, IP throttle, signs out every device, audited without secrets); Owner reassigns a turned-off member's open orders (web + mobile, offered right after turning access off and from the staff list; bulk, transactional, audited, sync-safe); one shared password rule (`Application/Common/PasswordPolicy`) drives the web + mobile hints. Deferred: owner transfer; invited users' email isn't verified (the owner typed it); Staff nav shows for a solo Owner (IA says "hidden until someone is invited") so the invite entry point is reachable.

## Slice 8 acceptance — Subscription + polish

- Trial/subscription surfaces per uiux (non-blocking for everyday work)
- Empty/loading/error/recovery on major flows; Sync details complete
- **Per-row pending-sync badge** (backlog, not built): Customers, Orders (and Payments once Slice 5 lands) rows show a small "Not synced yet" badge while the row has a queued `SyncQueueItem`, and "Needs attention" when its op is failed/conflicted; tap opens Sync details. List DTO gets a pending flag from the local queue (no server change); clears on ack/pull. Tests: list VM shows/clears the badge; no badge for synced rows.
- Indexes on BusinessId + hot filters; list page-size caps enforced
- Smoke tests for auth, BusinessId isolation, sync idempotency, payment conflict path
- No invented multi-currency or multi-business switching
- **WhatsApp order updates** (added 26 Oct 2026 at the owner's request): (a) tap-to-send from order detail on phone + web (prefilled, editable, per-status Ghana-friendly text with the shop name; +233 normalisation; works offline; missing/invalid number explained; audited as "opened"); (b) automatic template messages via Meta Cloud API on owner-chosen statuses (config only from user-secrets/env; off + explained when unconfigured; per-business settings; per-customer opt-in, default off, STOP honoured; transactional outbox + background sender with backoff, 2-min debounce, once per order+status across sync replays; signed webhook for delivery states; Owner/Manager log; per-business hourly cap; masked audit). Setup: `docs/whatsapp-setup.md`.

**Slice 8 status (15 Nov 2026; plans steps 1–3 on 25 Nov 2026):** Platform licensing, daily recheck, grace and the read-only lock, WhatsApp (tap-to-send + automatic sending) and pending-sync badges are **built and committed**. PlanCatalog, server staff caps and Free phone-only mode are **built**. Upgrading from Free and later plan steps are **not built**. See [needlebase-plans](../needlebase-plans/SKILL.md). Automatic WhatsApp template messages are not a sold plan feature until Meta verifies the business.
Built: WhatsApp (a) + (b) above; per-row pending-sync badge on the phone's Orders and Customers lists ("Not synced yet" / "Needs attention", one indexed queue query per page; clears when acked). Server: `Domain/Entities/WhatsApp*.cs`, `Application/WhatsApp/WhatsAppLinks.cs`, `Contracts/WhatsApp`, `Infrastructure/WhatsApp/*` (options, client, outbox in `SaveChanges`, sender `BackgroundService`, service, webhook), `Api/Controllers/WhatsAppController.cs`, migration `20261026114928_WhatsApp`. Web: order page WhatsApp card (+ consent and per-order log for Owner/Manager), `Pages/Settings/WhatsApp` (+ nav). Mobile: "Message on WhatsApp" on Order detail (`Launcher`, `whatsapp://` then `wa.me`; Android `<queries>` entry), best-effort opened ping.
Smoke coverage (existing + new): auth (`AuthApiTests`, `StaffApiTests`), BusinessId isolation (tenant tests across Customers/Orders/Payments/Audit + WhatsApp log), sync idempotency (`SyncEndpointTests`, payment replay, WhatsApp once-per-status on re-push), payment conflict path (`PaymentApiTests` SameId/different content). Page-size caps: server `PaginationDefaults.MaxPageSize` = 100, web client clamps, WhatsApp log 50/page.
Added (26 Oct 2026, after user decisions): badge tap → Sync details; Sync details lists conflicts/failures first ("N changes need your choice"), real empty state only after a successful load, load error + Try again; More → "Sync details". Phone: customer WhatsApp consent on Customer detail (works offline: local `WhatsAppConsents` table, schema v10; pushed after each sync with the time it was chosen; the server keeps the newer change, so a STOP reply always wins over a late offline opt-in; the server writes the audit entry; Owner/Manager change it, Tailors see it read-only) and More → WhatsApp settings + message log (online only; Owner/Manager; Save disabled when the server isn't configured or for anyone else). Home shows "Couldn't load" + Try again instead of "Nothing needs attention" when the local read fails. Indexes checked: BusinessId + hot filters all covered; no migration.
**User decisions (26 Oct 2026):** (1) **Trial/subscription: ON HOLD — deferred, don't build** until the user decides plan/price/trial/billing. (2) One shared platform WhatsApp number for all shops is OK for now. (3) Consent + WhatsApp settings also on the phone (built above). (4) Webhook host: ON HOLD — `docs/whatsapp-setup.md` keeps the placeholder URL; delivery ticks and STOP replies only work once a public https Api host is set up.

---

## Slice notes (cross-cutting)

### Per-entity add checklist

Single source: [needlebase-domain](../needlebase-domain/SKILL.md#add-entity-checklist-single-source). Required tests: [testing.md](../needlebase-architecture/testing.md).

### Stock of “done”

Mark a slice **Done** in the table only when its acceptance list is met (or explicitly waived by the user in writing). Do not start the next slice without confirmation.

### Audit trail (cross-cutting, 22 Oct 2026)
Not owned by one slice (only “Recent activity” was in the IA). Built after Slice 6: `AuditEvents` (append-only), Api `GET /api/audit`, web **Activity** page + order History panel + customer History link. Slice 7 must keep emitting `staff.*` (captured automatically from `StaffMembership` changes) and emit `auth.password_changed` from the password-change endpoint it adds. Mobile read-only history: deferred.

### Platform licensing (3 Nov 2026)
Supersedes the 26 Oct "Trial/subscription: ON HOLD" decision (the user approved the licensing flow on 3 Nov 2026). Code + automated tests are committed. Not yet verified against a live Platform in production (see `docs/platform-licensing.md`). Plan prices and feature limits were decided later and are **not built** — see [needlebase-plans](../needlebase-plans/SKILL.md). Platform's product plan catalog is built (PR #11, `9697838`); the admin still needs to add NeedleBase's plans and set its default device limit to 1.
Server: `Business` license fields + migration `20261103123054_PlatformLicense`; `Application/Licensing` (`SubscriptionRules`, `LicenseErrors`, `ILicensePlatform`); `Infrastructure/Licensing` (Platform client, ES256/JWKS token check, encrypted key, re-check worker); `SubscriptionWriteGuard` (read-only refuses new customers/measurements/orders/payments; sync pushes allowed); `GET /api/subscription`, `POST /api/subscription/license` (Owner, rate-limited); register needs a key (`Platform:RequireLicenseKey`); status in every sync pull.
Web: license key on Register; banner on every page (cached 60 s); `Settings/License` (Owner). Mobile: key on Register; Home banner; local read-only gate (offline), status kept in secure storage.
Tests: `LicensingApiTests`, `PlatformLicenseClientTests`, `LicensingRulesTests`, `BusinessLicenseTests`, `LicensePageTests`, `LicenseGateMobileTests`.

## Later work (after the slices)

**Account deletion (built, 13 Nov 2026).** `POST /api/me/delete-account`, the website `/account/delete`, and the phone app at More → Your account → Delete account. A staff delete removes that login; an owner delete closes the shop and removes shop data. Still open: no automatic purge one year after a shop simply stops using NeedleBase; this repo has no Platform API to release a closed shop's licence key.

**Pricing and plan limits (in progress).** Free / Starter / Workshop / Production as in [needlebase-plans](../needlebase-plans/SKILL.md). **Steps 1–4 done 25 Nov 2026** — PlanCatalog; server staff caps; Free phone-only mode; upgrade from Free (licence key, remap, resume-safe first sync). Export/usage display and later steps are not built; keyless online shops stay unlimited for staff. The published Terms and the public landing page were updated on 18 November 2026 to show the decided prices and features; the Play Store privacy form is still pending. Platform's product plan catalog is already built; the admin still needs to add the `starter`, `workshop` and `production` plans to NeedleBase and set its default device limit to 1.

**Planned, not started (1 Dec 2026).** Status of pricing steps 5–7b is in [needlebase-plans](../needlebase-plans/SKILL.md) (steps 5–6 built; reports and expenses built). Two decided plans wait for the user's go-ahead:

| Plan | Doc | Status | Gate |
|------|-----|--------|------|
| Order photos (plan step 7c, Cloudflare R2; order photos only, no customer photo) | [photos-plan.md](../needlebase-plans/photos-plan.md) | Plan written and decisions accepted 1 Dec 2026; **not started** | J7 (planned) |
| Web portal extras — Who owes me, web create forms (orders, payments, customers; online-only), Orders filters/bulk, morning view, reports for any period, production calendar/workload/job sheets/shop display, customer details/regulars/import, team overview, expenses extras; planned PlanCatalog flags `OfficeTools` (Workshop, Production) and `ShopDisplay` (Production) | [web-plan.md](../needlebase-plans/web-plan.md) + feature docs | Plan written and all decisions taken 1 Dec 2026; **D1–D3 + Who owes me OW1–OW7 built; Create on the web WC1–WC7 built (group complete); Orders O1–O4 built (O4 orders CSV, 7 Dec 2026); morning view M1–M2 built 7 Dec 2026; reports R1–R6 built 7 Dec 2026; production P1–P6 built (P1–P5 7 Dec 2026; shop display P6 8 Dec 2026)**; customers C1–C6 built (group complete 8 Dec 2026; import Privacy/Terms still PROPOSED); staff S1–S4 built 8 Dec 2026 (completion timestamps + Right now + permissions + Finished + CSV + workload balance; group complete, J12 not run); expenses extras E1 built 8 Dec 2026 (range + CSV + print + Spent by month); shop display P6 built 8 Dec 2026 | J8 + J8b run 2 Dec 2026; J9 and J10 built with automated coverage, not a Chrome pass; J11 run 8 Dec 2026 (C6); J12 planned |

## Out of scope until explicitly requested

Multi-currency runtime, multi-business workspace switcher, full web offline parity (the planned web create forms are online-only by decision), external payment-provider webhooks as source of truth, AI, Redis, Excel/PDF reporting suites (the planned web CSV/PDF documents in web-plan.md are small, decided exports, not a suite), rewriting away from Clean Architecture / MVVM.

Production readiness, code side (3 Nov 2026, status refreshed 15 Nov 2026): SQLite native package patched; production migration script + deploy doc
(`docs/deployment.md`); settings list + fail-fast start-up check (`docs/production-config.md`); Android Release AAB with
env-based signing and release guards (`docs/android-release.md`). Slices 4–7, published legal pages, Platform licensing and account deletion are built.
Still needed before launch: Play Console listing and a signed production build, a lawyer's review of the legal pages,
an accountant's advice on VAT, and (if required) Data Protection Commission registration. Device/browser journeys 2–5 ran 26 Nov 2026 (J2 pass on one device, J3 pass after G14, J4 pass, J5 pass after G13 fix; see code-gaps). PlanCatalog,
server staff caps, Free phone-only mode and upgrading from Free are built; export/usage and later plan steps are not. Details: code-gaps.md "Production readiness".

CI/CD (3 Nov 2026, G3): GitHub Actions builds/tests only the affected parts with one required "CI result" check;
tag `vX.Y.Z` releases a signed sideload APK + Play AAB, migration SQL and checksums, then deploys Api/Web to
MonsterASP after approval (`docs/ci-cd.md`). Sideload now, Play internal-track upload ready but off.

