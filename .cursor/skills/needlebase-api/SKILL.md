---
name: needlebase-api
description: >-
  NeedleBase ASP.NET Core Api and Infrastructure: controllers, JWT/refresh auth
  and policies, fail-closed Business tenancy filters, EF Core PostgreSQL and
  migrations, ProblemDetails errors, health/ping, sync push/pull with
  DeletedItem, licensing and account deletion. Use when editing Api
  controllers, middleware, Program.cs, Infrastructure persistence or identity,
  EF migrations, or API error handling.
---

# NeedleBase API & Infrastructure

## Standing rules

Follow [standing-rules.md](../standing-rules.md) on every change in this repo: back up the file before you edit it, never touch `.vscode`, commit only when the user says "commit" (locally, no push, no amend or rebase, no `--no-verify`), never commit secrets, use `grep` not `rg`, treat Platform and AssetTag as read-only, and ship a clean Release `--no-incremental` build with 0 warnings and all tests passing. Product copy is plain language for tailors, seamstresses, dressmakers and fashion workshop owners — never "sewing shops".

Composition: **Api** host + **Infrastructure** implementations of **Application** interfaces. Domain stays persistence-ignorant.

**Built:** auth (register-business, login, refresh-token, logout, invite-preview, accept-invite, change-password, forgot/reset password, `GET api/auth/options`), `/api/me`, `POST /api/me/delete-account` (staff removes that login; owner closes the shop), Customers + Measurements CRUD, customer list fields and `GET api/customers/{id}/summary` (C1, 7 Dec 2026; money is null for a tailor), `GET api/customers/insights` and `insights.csv` (C3, 8 Dec 2026; Owner/Manager and office tools; a tailor is 403 `INSIGHTS_FORBIDDEN`, Starter is 403 `OFFICE_TOOLS_NOT_ALLOWED`), customer spreadsheet import `api/customers/imports` (C4, 8 Dec 2026; Owner/Manager, every paid plan; Tailor 403 `IMPORT_FORBIDDEN`; not office tools; C5–C6 web wizard + docs/J11 8 Dec 2026; import Privacy/Terms still PROPOSED), Orders CRUD + status patch, health, ping, ProblemDetails, sync push/pull + `DeletedItem` (S4), Payments (S5), Staff/Invitations (S7, including `POST api/staff/{userId}/reassign-orders`), Platform licensing (`GET /api/subscription`, `POST /api/subscription/license`) and the read-only lock when a licence lapses, WhatsApp send + tap-to-send. Email: `IEmailSender.TryQueue` (never blocks a request; never log codes/passwords); settings section `Email` (Host, Port, Username, Password, FromAddress, FromName, AppBaseUrl, TimeoutSeconds), password only from user-secrets/env. **Built (plans 1–6):** PlanCatalog, staff caps, Free, upgrade from Free, export/usage, paid emails (`PlanEmailWorker`). **Step 7:** PDF receipts done (`CanPdfReceipts` on subscription status; server receipt download `GET api/payments/{id}/receipt.pdf` built 2 Dec 2026 (WC4) — Owner/Manager, `PdfReceipts` entitlement, audit-logged); profit/monthly reports done (`GET api/reports/monthly`, `ReportsController` + `Infrastructure/Reports/MonthlyReportService`, `CanReports` on subscription status); expenses Domain through web UI done (chunks 1–8; UI/UX docs chunk 9 remain — [expenses-plan.md](../needlebase-plans/expenses-plan.md)); photos next via Cloudflare R2 — see [needlebase-plans](../needlebase-plans/SKILL.md). Automatic WhatsApp template messages are in code but are not a sold plan feature until Meta verifies the business.

## Hard rules

1. **ULID string IDs** (NUlid) — never int/Guid PKs for domain entities.  
2. **BusinessId filter, fail closed** — every tenant entity gets a global filter `x.BusinessId == CurrentBusinessId` set by `BusinessTenancyMiddleware` from the `business_id` claim. **Null business id → no rows.** Login/refresh/membership checks use `.IgnoreQueryFilters()` with explicit `UserId`/`BusinessId` predicates. Every tenant endpoint has a cross-tenant isolation test.  
   [code] Filters are `CurrentBusinessId != null && x.BusinessId == CurrentBusinessId`; `Identity/AuthService.cs` login/refresh membership lookups use `.IgnoreQueryFilters()` scoped by user id. Tests: `TenancyIsolationTests`.  
3. **DeletedItem (S4, built)** — `SaveChanges` tracks deletes for mobile pull, with BusinessId (`Domain/Entities/DeletedItem.cs`; server-only).  
4. **Sync push (S4, built)** — `RequireStaff`; scoped to the token's business by the fail-closed filters; idempotent on client ULIDs (identical replay = applied no-op). No distributed lock (optional; not built).  
5. **Payment conflicts** — do not silently overwrite; return conflict payload for mobile UI.  
6. **Auth** — JWT Bearer + refresh tokens; map `X-Auth-Token` → `Authorization` for mobile. Do not log tokens in Production.  
7. **Health** — `/health/live`, `/health/ready` (DB), mobile ping `GET /api/test/ping` (`DiagnosticsController`) — all anonymous.  
8. **Migrations** — In **Development only**, `Program.cs` listens first, then runs `MigrateAsync()` + `DevelopmentDataSeeder` (logs and continues if Postgres is down). Production never auto-migrates: apply a reviewed `dotnet ef migrations script --idempotent` after a DB backup. Never edit an applied migration.  
9. **Email links** — use `FrontendBaseUrl` / `Email:AppBaseUrl`; never hardcode Web hostnames.  
10. **Thin endpoints** — controllers call Application use-case services and return DTOs or `ApiProblems.*`.
   [code] `Application/Customers/` (via `IApplicationDbContext`).  
11. **Speed & EF hygiene** — `AsNoTracking()` + DTO projection for reads; index `BusinessId` (and common filter/sort columns); no N+1; paginate lists with a hard max page size; pass `CancellationToken`; batch sync apply/`SaveChanges`; prefer `ExecuteUpdate`/`ExecuteDelete` only when DeletedItem/sync side-effects are handled. Full rules: [code-quality-performance](../needlebase-architecture/code-quality-performance.md).  
12. **Inspect before coding** — Follow [engineering-review](../needlebase-architecture/engineering-review.md): inspect first, fix root cause (no parallel workarounds), remove obsolete code, verify with evidence.

## Layout

Real folders and target: [solution-layout.md](../needlebase-architecture/solution-layout.md). Api today: `Controllers/` (Auth, Customers, Measurements, Me, Diagnostics), `Http/ApiProblems.cs`, `Middleware/BusinessTenancyMiddleware.cs`, `Program.cs`. Rate limiting: `auth` fixed-window policy (30/min per IP) in `Program.cs`, applied to `AuthController` via `[EnableRateLimiting("auth")]`.

## Auth & roles

- Roles: Owner, Manager, Tailor (per business membership)  
- Policies (in `Infrastructure/DependencyInjection.cs`): `RequireStaff`, `RequireOwner`, `RequireManagerOrOwner`. JWT validation re-checks active membership (`IgnoreQueryFilters` + explicit predicate)  
- Tailor: limit to assigned orders where applicable  

## Sync API (S4, built)

- **Epoch** (`SyncState` row: Epoch, HighWaterTx; cursor field `e`): a new watermark below HighWaterTx, or below the highest position of a same-epoch cursor, bumps the epoch once (row lock, re-stamps rows/tombstones, HighWaterTx = snapshot xmin). The re-stamp runs in the **background** (one per process, `ApplicationDbContext.StartEpochBump`); meanwhile pull and push answer **503 `SYNC_MAINTENANCE`** + Retry-After 10 s (devices treat it as transient). Tests wait with `ApplicationDbContext.WaitForEpochBumpAsync()`. Mismatched cursor → 400 `SYNC_EPOCH_CHANGED` with extension `reset: SYNC_CURSOR_INVALID` (older apps reset). HighWaterTx is updated in steps of `HighWaterStep` (1000) to avoid a write per pull.
- **Rate limit**: policy `sync`, per user token bucket (burst 300, 10/s), 429 + Retry-After; `UseRateLimiter` runs after auth. Auth policy (login/register/logout) per IP is `RateLimits:AuthPermitPerMinute` (default 30; tests raise it). `refresh-token` has its own per-IP policy `refresh` (`RateLimits:RefreshPermitPerMinute`, default 300) so routine refreshes from a shop behind one IP never use up the login budget.
- **Client IP**: `UseForwardedHeaders` runs first; X-Forwarded-For is trusted only from loopback plus `ForwardedHeaders:KnownProxies` (IPs) / `KnownNetworks` (CIDR). The Web app forwards the browser IP on auth calls (`ForwardClientIpHandler`). Production behind a proxy must set these.
- **Login throttle** (no account lockout): Identity lockout is off and old `LockoutEnd` values are ignored (anyone could lock an owner out). `Infrastructure/Identity/LoginThrottle` counts wrong passwords per email + IP: 5 free, then 30 s doubling to 15 min; forgotten after 1 h; success clears. Throttled → 429 `LOGIN_THROTTLED` + Retry-After. The password is checked before account state, so `ACCOUNT_DEACTIVATED` is only shown to someone who knows the password.
- **Refresh grace**: a rotated token presented again within 30 s, once, while its successor is unused, rotates the successor (plain tokens are not stored, so the client gets a new one); otherwise reuse revokes the family.
- **Sync push is lenient**: SyncService sets `Lenient = true` (`[JsonIgnore]`, never bound from JSON) on every create/update request it hands to the Customer/Measurement/Order services, which then skip the input rules added after data may already be queued on devices (unit price/line-count limits, measurement ranges, phone format, a missing profile without snapshot → line kept without measurements). Domain invariants still apply. REST and the device stay strict. Edits re-check only **changed** measurement values (`AmountRules.EnsureChangedMeasurements`; all of them if the unit changed) and only a **changed** phone, so old over-limit rows keep editable notes.
- **Optimistic concurrency (REST)**: `UpdateCustomerRequest`, `UpdateMeasurementRequest`, `UpdateOrderRequest`, `UpdateOrderStatusRequest` take optional `baseModifiedUtc` (the `dateModifiedUtc` the client loaded). Older → **409 `STALE_UPDATE`** (`Application/Common/StaleUpdate`). Omitted = last write wins (old clients).
- **Phones**: `Domain/Common/PhoneNumbers` — `Normalize` (Ghana → `+233XXXXXXXXX`, `+`/`00` international → `+digits`, anything else kept as typed; never throws) runs in `Customer.Create/Update`; `Check` (strict format) on REST create and changed numbers → 400 `PHONE_INVALID`. `GET api/customers/phone-matches?phone=&excludeId=` lists same-number customers for a non-blocking duplicate warning. Sync replay compares with `PhoneNumbers.Same`.
- **Search** (customers and orders): `Application/Common/CustomerSearchFilter` + `CustomerSearchKeys` (same rule as the device): shadow columns `SearchName` / `PhoneDigits` on Customers, stamped in SaveChanges (migration `CustomerSearchKeysPhone`, PhoneDigits index with `varchar_pattern_ops`). Rows not yet backfilled (null keys) fall back to a contains match. `Infrastructure/Persistence/CustomerKeyBackfillService` (hosted, one-off, idempotent, retries until the migration ran) fills keys and normalises old phones with `ExecuteUpdate` (DateModifiedUtc untouched; the SyncTxId trigger makes devices pull it).
- **Paging**: `PaginatedResponse.Normalize` caps the page so `(page-1)*pageSize` can't overflow (was a 500).

Code: `Api/Controllers/SyncController.cs` → `Application/Sync/SyncService.cs` (reuses Customer/Measurement/Order services, so validation = REST). DTOs: `Application/Contracts/Sync/SyncDtos.cs`.
- Push op: `opId`, `entityType` (customer|measurement|order), `entityId`, `operation` (upsert|delete), `baseModifiedUtc` (null = create). Max 200 ops. Each op runs in its own transaction (`IApplicationDbContext.InTransactionAsync`, inside the Npgsql execution strategy) and commits only when applied, so an order create + status change is atomic. Result per op: `applied` (with server copy) | `conflict` (server copy returned, nothing overwritten): `SYNC_CONFLICT` stale base, `SYNC_DELETED_ELSEWHERE`, `SYNC_PARENT_DELETED` (measurement/order whose customer is gone), `SYNC_DELETE_REFUSED` (customer delete refused because it has orders) | `failed`: rule code, `SYNC_PAYLOAD_INVALID`, or `SYNC_REJECTED` (id taken/unsavable; never reveals another business's ids; foreign update/delete look exactly like a missing id).
- Pull: opaque cursor v2, keyset on `(SyncTxId, Id)`. `SyncTxId` is a shadow bigint set by the Postgres trigger `nb_sync_stamp_tx()` (`pg_current_xact_id()`) on Customers, MeasurementProfiles, Orders and DeletedItems (migration `20261020135519_SyncTxOrder`). Each sync run caps reads at `pg_snapshot_xmin(pg_current_snapshot())`, taken at the start, so a row can never commit behind the cursor (a long-open transaction only delays rows; keep transactions short). Phases customers → measurements → orders(+lines) → deletes. The first pull (no cursor) skips tombstones. Limit default 200, max 500. Bad, old-format, or older-than-retention cursor → 400 `SYNC_CURSOR_INVALID` (the device does a full resync).
- `DeletedItem` tombstones written in `ApplicationDbContext.SaveChanges` for customers, measurements, orders, order lines (including cascades). Re-creating an id removes its tombstone in the same SaveChanges. Tombstones are kept 90 days (`SyncTime.TombstoneRetention`) and purged daily by `Infrastructure/Sync/TombstoneCleanupService`.


- `POST api/sync/push` — body of queued operations; returns success/fail/conflict per op id  
- Pull — changes since `LastSync` + DeletedItems for business  
- DTOs live in Application contracts; Mobile.SyncService must match  

## Culture & money

Default `en-GH` / GH₵ formatting for MVP; keep consistent with Web/Mobile. Design fields for future currency codes without implementing multi-currency until needed.

## User-facing errors (ProblemDetails)

All errors are **RFC 9457 ProblemDetails** (`application/problem+json`) [code]:
- `AddProblemDetails(...)` adds `traceId`, a default `code` per status (`VALIDATION_FAILED`, `UNAUTHORIZED`, `FORBIDDEN`, `NOT_FOUND`, `RATE_LIMITED`, `SERVER_ERROR`), and generic 5xx copy outside Development.
- `UseExceptionHandler()` (non-Development) + `UseStatusCodePages()` mean empty 401/404/429 bodies also become ProblemDetails. `[ApiController]` model validation returns `ValidationProblem` with `errors`.
- Controllers return `ApiProblems.*` (`NeedleBase.Api/Http/ApiProblems.cs`). **Never** `new { message }`, never bare `NotFound()`.

Rules:
1. `title`/`detail` are end-user English (no claim names, exception text or stack traces). E.g. a missing business claim → 401 `SESSION_INVALID` "Please sign in again".
2. `code` is a stable UPPER_SNAKE extension member; clients switch on it. Auth codes come from `AuthResult.ErrorCode` (`INVALID_CREDENTIALS`, `LOGIN_THROTTLED` (429), `ACCOUNT_DEACTIVATED`, `NO_MEMBERSHIP`, `REFRESH_INVALID`, …). `ACCOUNT_LOCKED` is no longer issued (copy kept for old servers). Other codes added in audit 3: `STALE_UPDATE` (409), `PHONE_INVALID` (400), `SYNC_MAINTENANCE` (503).
3. New error → add a factory in `ApiProblems` + a test asserting `code` (see `AuthEndpointTests.Login_WrongPassword_ReturnsProblemDetailsWithCode`).
4. Use-case services return typed results, never English strings: `OrderResult`/`OrderError` → `ApiProblems.ForOrder` (NotFound/Customer/Measurement → 404; `ORDER_CONFLICT`, `ORDER_LOCKED` → 409; `ORDER_STATUS_INVALID`, `ASSIGNEE_INVALID`, `ORDER_TOTAL_MISMATCH` → 400; other domain validation → 400 `VALIDATION_FAILED`). `CustomerDeleteResult` → 404 or 409 `CUSTOMER_HAS_ORDERS` (pre-check + defensive `DbUpdateException` catch). Copy: `Application/Contracts/Errors/OrderErrorMessages.cs`. Customers/measurements: `RecordResult<T>`/`RecordError` (`Application/Common/RecordResult.cs`, codes + copy in `Contracts/Errors/RecordErrorMessages.cs`) → `ApiProblems.ForRecord`: `CUSTOMER_NOT_FOUND`/`MEASUREMENT_NOT_FOUND` 404, `CUSTOMER_CONFLICT`/`MEASUREMENT_CONFLICT` 409, `STALE_UPDATE` 409, `PHONE_INVALID` 400, other validation 400 `CUSTOMER_SAVE_FAILED`/`MEASUREMENT_SAVE_FAILED` (kept for old clients). `MeasurementService.DeleteAsync` returns `RecordError`. Callers (controllers, `SyncService`, mobile VMs) branch on `.Error`, never on `.Message`; the `(value, message)` deconstruct is for display only. Device local services (`ICustomerLocalService`, `IMeasurementLocalService`) return the same type, plus `STORAGE_FULL` (device-only). Device `IOrderLocalService` returns `RecordResult<OrderDetailDto>` too (`OrderErrorMapping.ToRecord`, order RecordError values carry the `ORDER_*`/`ASSIGNEE_INVALID` codes and `OrderErrorMessages` copy); the server `OrderService` keeps `OrderResult`.
5. **Search**: customer name/phone matching uses the stored keys via `CustomerSearchFilter` (see Search above), the same on Postgres and SQLite. Order refs use `SearchText.Ref` (trims `#`, upper-cases). Don't add new `ToLower().Contains` searches on customers.
6. Client mapping: [content-and-states.md §5](../needlebase-uiux/content-and-states.md#5-api-errors-to-user-copy).

## Local

```bash
dotnet run --project src/NeedleBase.Api --launch-profile https
```

`docker compose up -d` gives Postgres on localhost:5435. Connection string via user secrets / env var `ConnectionStrings__DefaultConnection`; never commit secrets. Tests: [testing.md](../needlebase-architecture/testing.md).

## Shop display (P6, 8 Dec 2026)

`DisplayToken` (hash-only, max 5 active). Owner/Manager + `ShopDisplay`: `GET|POST api/production/display-tokens`, `POST api/production/display-tokens/{id}/revoke` (audit `production.display_created` / `production.display_revoked`). Anonymous rate-limited `GET api/production/display?token=` (`shop-display` policy) returns Due today / Overdue / Ready (first name only, no money/phone); revoked or plan-lapsed → 401 `SHOP_DISPLAY_OFF`. Web: `/Settings/ShopDisplay`, `/Production/Display`. Tests: `ShopDisplayApiTests`.

## Related

- [needlebase-architecture](../needlebase-architecture/SKILL.md)  
- [needlebase-domain](../needlebase-domain/SKILL.md)  
- [needlebase-mobile-sync](../needlebase-mobile-sync/SKILL.md)  


## Payments (Slice 5)
`GET api/payments`, `GET api/payments/{id}`, `GET|POST api/orders/{orderId}/payments`, `POST api/payments/{id}/void`. Owner/Manager only (403 `PAYMENT_FORBIDDEN`). Codes: `PAYMENT_NOT_FOUND` 404, `PAYMENT_CONFLICT` 409 (same id, different content), `PAYMENT_EXCEEDS_BALANCE` / `PAYMENT_ORDER_LOCKED` 409, `PAYMENT_INVALID` 400. Order DELETE with payments → 409 `ORDER_HAS_PAYMENTS`. Create is idempotent on the client id.

Second audit: `PAYMENT_EXCEEDS_BALANCE` → 409 with the specific detail; `RecordedAtUtc` more than 5 minutes ahead or before 2020 → 400 `PAYMENT_INVALID` (sync push dates it at server time instead); void runs under the payment lock.

## Expenses (built through web UI — step 7b-2 chunks 1–8; E1 8 Dec 2026)
`GET|POST api/expenses`, `GET api/expenses/{id}`, `POST api/expenses/{id}/void` (Payment pattern: idempotent create and void), additive `GET api/reports/monthly` spent/profit fields, export `expenses` array, monthly Owner email `MonthProfitSummary`, `ORDER_HAS_EXPENSES` on order delete. Sync: `SyncEntityType.Expense` in `All`, push via `IExpenseService` lenient, pull phase 5 (`z` cursor key), Tailor/Starter skip+reset. Phone: schema v13, `ExpenseLocalService`, plan-hold queue, More→Expenses screens + reports Spent/Profit. Web: `INeedleBaseApi` expense methods, `/Expenses` pages, order card, `/Reports` Spent/Profit/`ProfitNote` (`CostsNote` removed). **E1 (8 Dec 2026):** `ExpenseListQuery.From`/`To` on `GET api/expenses` (≤24 months via `ReportRules.TryResolveRange`; bad range → 400 `EXPENSE_FILTER_INVALID`); list response carries `From`/`To`/`ByMonth`; `GET api/expenses.csv` (Workshop+ `OfficeTools`; Starter → 403 `EXPENSES_NOT_ALLOWED` because AccessAsync runs before OfficeTools). Range reports (R1–R6, 7 Dec 2026): `GET api/reports/range`, `GET api/reports/range.pdf` and `GET api/reports/accountant-pack` (Owner/Manager, `ProfitAndMonthlyReports`; Tailor 403 `REPORTS_FORBIDDEN`, Starter 403 `REPORTS_NOT_ALLOWED`, a bad range 400 `REPORT_RANGE_INVALID`; GET so a lapsed shop can still download). The ZIP is `summary.pdf`, `payments.csv`, `expenses.csv`, `orders.csv`, `months.csv`. Audit `document.report_downloaded`. No new migration. Codes, statuses and order of checks: [expenses-plan.md](../needlebase-plans/expenses-plan.md) §4–8. UI/UX docs (chunk 9) remain. Production P1–P5 (7 Dec 2026): `GET api/orders` gains `assignedTo=unassigned` and `includeLines=pieces`; `GET api/production/calendar`, `GET api/production/workload` (Owner/Manager, Tailor 403 `WORKLOAD_FORBIDDEN`), `GET api/orders/{id}/job-sheet`, `GET api/orders/{id}/job-sheet.pdf`, `GET api/orders/job-sheets.pdf` and `GET api/production/job-sheets.pdf` (Workshop `OfficeTools`, Starter 403 `OFFICE_TOOLS_NOT_ALLOWED`; a Tailor only receives orders assigned to them). All of these are GET, so a lapsed shop can still view and print. Migration `FittingDateIndex` adds `Orders (BusinessId, FittingDate)`. Shop display is not built.

## Slice 6 endpoints (22 Oct 2026)

- `GET api/dashboard/summary` (RequireStaff): active/overdue/due-7d, counts per status, `Money` only for Owner/Manager (null for Tailor). Accra calendar days. Morning view adds `DueToday` and `OverdueList` (Tailor: own orders only), `ReadyNotCollected` (Workshop+ `OfficeTools`, Owner/Manager, null otherwise; oldest `ReadyAtUtc` first, else `DateModifiedUtc` — S1 built 8 Dec 2026), and `TopOwing` (Owner/Manager, including Starter). Each list is at most 5. Fittings are not on this payload (removed 7 Dec 2026). `GET api/orders` still takes `fittingFrom`/`fittingTo` for the orders list. `Order.ReadyAtUtc` / `CollectedAtUtc` / `ReadyByUserId` are server-set on status change (S1); sync pull may carry them; phones ignore.
- `GET api/staff/names` (RequireStaff): active members of the caller's business — `userId`, `name`, `role`; never email/phone; max 500.
- Team overview S2 (8 Dec 2026): `GET api/staff/overview/now` and `GET api/staff/permissions` (RequireManagerOrOwner; Tailor 403). Right now = active orders/pieces/overdue/due-this-week/next due per active member + Unassigned; deactivated omitted. Permissions = static Yes/No table from role rules (`StaffTeamRules`).
- Team overview S4 (8 Dec 2026): `StaffNowOverviewDto.AveragePieces` + per-person `IsBusy` (pieces strictly above 1.5× average, Unassigned included in the mean). Web shows Workload bars only when `CanOfficeTools`; API always returns the flags.
- Team overview S3 (8 Dec 2026): `GET api/staff/overview/finished?from&to` and `GET api/staff/overview/finished.csv` (RequireManagerOrOwner + Workshop+ `OfficeTools`; Starter → `OFFICE_TOOLS_NOT_ALLOWED`; bad range → `STAFF_FINISHED_RANGE_INVALID`). Credits `ReadyByUserId`; former staff labelled; Accra from/to inclusive ≤12 months.
- `GET api/orders`: `sort=due` (due asc, no date last, then id), `status=open` (excludes Collected/Cancelled), `assignedTo=me|<userId>` (max 64 chars); list items carry `assignedToUserId`. O1 filters (web-plan, built 3 Dec 2026): `status` also takes a comma list, sorts add `old`/`customer`/`total`, plus `dueFrom`/`dueTo`, `createdFrom`/`createdTo` (Accra days), `minTotal`/`maxTotal`, `hasBalance` (Owner/Manager only, ignored for Tailors; cancelled never owe) and `overdue` — badly shaped/reversed dates and negative or reversed totals are 400 `VALIDATION_FAILED` (`OrderListQuery`, `OrderListFilterTests`). O3 bulk (built 7 Dec 2026): `POST api/orders/bulk/status` and `POST api/orders/bulk/assignee` (≤ 100 ids). Owner/Manager plus `OfficeTools`; Tailor 403 `ORDER_BULK_FORBIDDEN`; Starter 403 `OFFICE_TOOLS_NOT_ALLOWED`; empty or over 100 ids 400 `VALIDATION_FAILED`; bad status `ORDER_STATUS_INVALID`; unknown assignee `ASSIGNEE_INVALID`. Each changed order uses `OrderService` (emails and per-order audit). Skips do not write. Unknown or another shop's id is `not_found` on that item. One summary audit `order.bulk_changed`. A lapsed shop is blocked by `SubscriptionWriteGuard` before any write (`OrderBulkApiTests`). O4 orders CSV (built 7 Dec 2026): `GET api/orders.csv` uses the same O1 filters, not one page, at most 10,000 rows (`X-NeedleBase-Truncated` when cut). Workshop `OfficeTools` (Starter 403 `OFFICE_TOOLS_NOT_ALLOWED`). Columns: Order, Customer, Phone, Status, Created, Due, Total, Paid, Balance, Assigned to — Paid and Balance only for Owner/Manager; a Tailor's `hasBalance` flag is still ignored. A lapsed shop can download (GET). Another shop's orders are absent. A bad filter is 400 `VALIDATION_FAILED`. Audit `export.csv_downloaded`, throttled (`OrderCsvApiTests`).

## Audit (22 Oct 2026)

- `GET /api/audit` (RequireManagerOrOwner; Tailor 403). Query: `page`, `pageSize` (≤100), `userId`, `action` (exact or prefix ending “.”, e.g. `payment.`), `entityType`, `entityId`, `orderId`, `customerId`, `source`, `from`/`to` (Accra dates, inclusive; from>to → 400), `search` (literal, summary). Newest first.
- Owner sees everything incl. `auth.*`, IP and user agent; Manager sees data + payment events, no `auth.*`, no IP/UA. Events without a business (unknown-email logins) are visible to no tenant.
- Optional headers: `X-NeedleBase-Client: web`, `X-Device-Id`, `X-Correlation-Id`. Sync push/pull bodies take an optional `deviceId`.
- New write endpoints need nothing extra (capture is in SaveChanges); new security/read-sensitive endpoints call `IAuditLog.WriteAsync` with a throttle key if noisy.

## Email setup (Gmail SMTP, Slice 7b)

Needs a Google account with 2-Step Verification and an **App Password** (Google Account → Security → App passwords; 16 characters). Your normal Gmail password will not work. Never put the password in appsettings or git.

Dev (user-secrets, `UserSecretsId` `needlebase-api-dev-secrets`):

```bash
cd src/NeedleBase.Api
dotnet user-secrets set "Email:Host" "smtp.gmail.com"
dotnet user-secrets set "Email:Port" "587"
dotnet user-secrets set "Email:Username" "you@gmail.com"
dotnet user-secrets set "Email:Password" "<16-character App Password>"
# optional
dotnet user-secrets set "Email:FromName" "NeedleBase"
dotnet user-secrets set "Email:AppBaseUrl" "https://your-web-address"   # links in emails; defaults to FrontendBaseUrl
```

Production: environment variables `Email__Host`, `Email__Port`, `Email__Username`, `Email__Password`, … . Restart the Api; the log says "Email sending is on (…)" or warns that it's off. Off = invite codes shared by hand and no Forgot password link. Gmail allows about 500 messages a day; a restart drops unsent queued mail.

## WhatsApp (Slice 8, 26 Oct 2026)

Full Meta setup: `docs/whatsapp-setup.md`. Section `WhatsApp` (`Infrastructure/WhatsApp/WhatsAppOptions.cs`); secrets (AccessToken, AppSecret, VerifyToken) only via user-secrets / env `WhatsApp__*`. Unconfigured = automatic messages off (`Configured=false`, enabling returns 409 `WHATSAPP_NOT_CONFIGURED`), tap-to-send unaffected.
Endpoints `api/whatsapp`: `GET/PUT settings` (Manager/Owner; status without template → 400 `WHATSAPP_NO_TEMPLATE`), `GET customers/{id}/consent` (Staff), `PUT …/consent` (Manager/Owner), `GET messages?orderId=&page=` (Manager/Owner, 50/page, masked phones), `POST orders/{id}/opened` (Staff, 204/404), `GET|POST webhook` (anonymous; verify token / HMAC SHA-256 with AppSecret; 404 when not configured).
Flow: `ApplicationDbContext.SaveChanges` → `WhatsAppOutbox.AddAsync` adds a Pending row when an order's status changes to an enabled status for an opted-in customer (dedupe per order+status while pending/sent); `WhatsAppSender` (every 15 s) sends rows older than `DelaySeconds`, re-checking status/consent/settings first (else Skipped with a reason), claims rows with a conditional update, backoff 1m/5m/30m/2h, 5 tries, per-business hourly cap; webhook moves states forward only (failed wins) and turns STOP replies into opt-out. Tests fake `IWhatsAppClient`; no test calls Meta.

Consent `PUT /api/whatsapp/customers/{id}/consent` (Owner/Manager) takes optional `ChangedAtUtc` (phone, maybe offline; null = now; future clamped to now). If the stored consent changed later (another device, or a STOP reply), the request is ignored and the current state returned (200) — the phone adopts it.
