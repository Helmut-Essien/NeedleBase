# Expenses — implementation plan (plan step 7b-2)

**Status: built (chunks 1–9, 27–30 Nov 2026); Journey J6 PASS 30 Nov 2026.** Single source of truth for expenses. Other skills only point here. Landing copy and Terms/Privacy wording for expenses applied 1 Dec 2026 after the user's sign-off (see §8); the final legal text should still be reviewed by the user or their lawyer. Follow [standing-rules.md](../standing-rules.md) and the [add-entity checklist](../needlebase-domain/SKILL.md#add-entity-checklist-single-source).

Why: step 7b reports show money in and owed, but the Terms and landing page sell "profit and monthly reports". Profit needs costs. Expenses close that gap before Workshop/Production are sold. Photos (7c) stay after this.

## 1. Product scope

**What it is:** a cash-basis log of money the shop paid out (fabric, staff pay, rent and bills, repairs, transport, other), optionally linked to one order. Monthly report: **Profit = money in − expenses** for the same Accra month. Unpaid balances and unrecorded costs are not counted (copy says so).

**Not in scope:** recurring expenses, receipts/photos of bills, suppliers, budgets, VAT, editing an expense (void and record again), per-staff payroll, multi-currency, cost-per-line on orders, expenses on Free.

### Plan gating (decision: share the reports entitlement)

| Shop | Expenses |
|------|----------|
| Workshop, Production | Yes |
| Complimentary, keyless (unlimited) | Yes |
| Starter, trial key (acts as Starter), unknown/blank plan (fails closed to Starter) | No: API 403 `EXPENSES_NOT_ALLOWED`; UI shows the upgrade message, no form |
| Free (phone only) | Hidden completely (no menu entry, no table rows created) |
| Lapsed / read-only (any plan) | View and export only. Writes blocked (`SubscriptionWriteGuard` → 403 `SUBSCRIPTION_READ_ONLY` on API; phone `LocalSubscriptionGate.IsReadOnly` → "Your plan has ended…" and no form) |

- Gate = existing `PlanEntitlements.ProfitAndMonthlyReports` surfaced as `SubscriptionStatusDto.CanReports`. **No new `CanExpenses` flag**: expenses only exist to make profit; one flag cannot drift. Doc comment on `CanReports` must say "monthly reports and expenses".
- **Downgrade** Workshop → Starter: existing expenses stay in the database, appear in export, are not listed via API (403) and not pulled by phones (pull phase skipped, cursor reset). Re-upgrade: cursor is null, so the next pull brings them all back. Nothing is deleted.
- **Free → paid upgrade:** Free cannot create expenses, so nothing to upload; `FreeUpgradeLocalService.RemapBusinessIdAsync` still lists `"Expenses"` in its table list (defensive, cheap).

### Roles

| Role | API | Phone | Web |
|------|-----|-------|-----|
| Owner | list, get, record, void | More → Money → Expenses; order detail section | Sidebar Expenses; order detail section |
| Manager | same as Owner | same | same |
| Tailor | 403 `EXPENSES_FORBIDDEN` on every route; sync pull skips phase; push → Failed `EXPENSES_FORBIDDEN` | no entry, no section; local rows purged on role change | no nav link; direct URL → access-denied page |

Role rule: `ExpenseRules.CanManage(role)` = Owner or Manager (same set as `PaymentRules.CanManage`; separate method so the rules can diverge later).

### Language and formats

- Screen title "Expenses"; subtitle "Money the shop paid out: fabric, staff pay, rent and other costs". Buttons: "Record expense", "Void expense". Report: "Spent", "Profit" (or "Loss" with the absolute value when negative, never a bare minus sign alone).
- UK spelling ("licence"), GH₵ via `Money.Format`, dates `dd MMM yyyy`, months `MMMM yyyy`, phones via `FormatPhone`. Never "sewing shops". No invented numbers in marketing.

### Categories (string codes, extensible like `PaymentMethod`)

| Code | Label |
|------|-------|
| `Materials` | Fabric and materials |
| `StaffPay` | Staff pay |
| `RentAndBills` | Rent, light and water |
| `Equipment` | Machines and repairs |
| `Transport` | Transport |
| `Other` | Other |

`Domain/Enums/ExpenseCategory.cs`: constants, `All`, `DisplayName(code)`, `IsValid` (same name as `PaymentMethod.IsValid`). Unknown code on REST → 400 `EXPENSE_INVALID`; on sync push → mapped to `Other` with "[original]" appended to the note (same as `PaymentRules.NormalizeSyncMethod`). `FieldLimits.ExpenseCategory = 16`.

## 2. Domain and database

### `Domain/Entities/Expense.cs` (`Entity, IBusinessScoped`)

| Field | Type | Rule |
|-------|------|------|
| `Id` | string ULID (26) | client-generated; idempotency key |
| `BusinessId` | string (26) | tenant; fail-closed filter |
| `Amount` | decimal(18,2) | > 0, ≤ 50,000,000 (`Expense.AmountMax`), ≤ 2 decimals, never rounded (reuse the `Payment.CheckAmount` logic via a shared `MoneyRules.CheckAmount`) |
| `Category` | string (16) | one of `ExpenseCategory` |
| `SpentOn` | `DateOnly` | **Accra calendar date** the money left the shop |
| `Note` | string? (≤ `FieldLimits.Notes` 2000) | trimmed, control chars removed (`CleanText`), empty → null |
| `OrderId` | string? (26) | optional; must be an order of the same shop |
| `RecordedByUserId` | string? (≤ `FieldLimits.AssignedToUserId` 450) | server sets from the caller (REST and sync); null for rows from before accounts (never on Free) |
| `IsVoided` | bool | one-way |
| `VoidedAtUtc` | DateTimeOffset? | |
| `VoidedByUserId` | string? (450) | server sets |
| `VoidReason` | string? (≤ Notes) | required on REST void (min 3 chars after trim), lenient on sync |
| `CreatedAtUtc`, `DateModifiedUtc` | DateTimeOffset | `SyncTime.Normalize` |
| shadow `SyncModifiedUtc`, `SyncTxId` | | same as other synced entities |

**Date decision:** `SpentOn` is a `DateOnly` in Accra time, not a UTC instant. The user picks a date ("I paid rent on 1 Nov"), not a moment; a date has no timezone shift, so month grouping is exact. Payments are grouped by the Accra date of `RecordedAtUtc` (`BusinessTime`), so both land in the same Accra month. Rules: `SpentOn` ≥ 2020-01-01 (`ReportRules.EarliestMonth`) and ≤ today in Accra (REST 400 `EXPENSE_INVALID`, "The date can't be in the future"); sync push clamps a future date to today (Accra) and keeps the row.

Methods: `Create(id, businessId, amount, category, spentOn, note, orderId, recordedByUserId, todayAccra, utcNow)` (Domain has no clock zone, so callers pass today's Accra date), `CheckSpentOn(spentOn, todayAccra)`, `Void(reason, voidedByUserId, utcNow)` (idempotent: already voided → no change, first reason wins), `DetachOrder(utcNow)` (only used by sync, see 5). No update method (append-only).

### EF (`ApplicationDbContext`)

- `DbSet<Expense> Expenses`; table `Expenses`; precision (18,2); max lengths from `FieldLimits`; `SpentOn` as Postgres `date`.
- Indexes: `(BusinessId, SpentOn)`, `(BusinessId, OrderId)` (filtered `OrderId IS NOT NULL`), plus the shared sync indexes `(BusinessId, SyncModifiedUtc, Id)` and `(BusinessId, SyncTxId, Id)` by adding `typeof(Expense)` to the synced-type loop.
- FKs: Business cascade; Order **NO ACTION** (same as payments). Order delete with linked expenses → refused (see 3). Query filter `CurrentBusinessId != null && x.BusinessId == CurrentBusinessId`.
- Add `Expense => SyncEntityType.Expense` to the SaveChanges sync-type switch (stamps `SyncModifiedUtc`).
- Add `UPDATE "Expenses" SET "SyncTxId" = …` to `BumpSyncEpochAsync`.
- Migration `Expenses`: table, indexes, `SyncTxId` column, trigger `trg_expenses_sync_tx` copied from the Payments migration; `Down` drops trigger and table. Regenerate `migrations.sql` per `docs/deployment.md`.
- `AuditCapture`: `case Expense e: ExpenseEvents(...)`: Added → `expense.recorded` "Recorded expense GH₵ 120.00 (Fabric and materials)"; Modified with `IsVoided` true → `expense.voided` "Voided expense … — reason". Note text never logged.

## 3. Application

- `Domain/Enums/SyncEntityType`: `Expense = "expense"` (+ `All`).
- `Application/Expenses/ExpenseRules.cs`: `CanManage(role)`, `CheckEntry(request, todayAccra, strict)`, codes/messages: `NotAllowedMessage` ("Expenses come with the Workshop and Production plans. Upgrade to see your profit after costs."), `ForbiddenMessage`, `VoidReasonMin = 3`.
- `Application/Contracts/Expenses/ExpenseDtos.cs`:
  - `RecordExpenseRequest(Id?, Amount, Category, SpentOn, Note?, OrderId?)`
  - `VoidExpenseRequest(Reason, BaseModifiedUtc?)`
  - `ExpenseDto(Id, Amount, Category, CategoryLabel, SpentOn, Note, OrderId, OrderDisplayRef?, CustomerName?, RecordedByName?, IsVoided, VoidedAtUtc, VoidReason, VoidedByName?, CreatedAtUtc, DateModifiedUtc)`
  - `ExpenseListQuery(Month?, Category?, OrderId?, IncludeVoided=true, Page=1, PageSize=50 max 200)`
  - `ExpenseListResponse(PaginatedResponse<ExpenseDto> Items, decimal Total (non-voided, whole filter), int Count, IReadOnlyList<CategoryTotalDto> ByCategory)`
  - `CategoryTotalDto(Category, Label, Total, Count)`
- Validators (FluentValidation, same limits as Domain): amount, category known, SpentOn range, note ≤ 2000, OrderId ≤ 26, reason 3–2000.
- `Infrastructure/Expenses/ExpenseService.cs` (`IExpenseService`): 
  - entitlement check first (`ReportAccess` helper extracted from `MonthlyReportService`: resolve plan → `ProfitAndMonthlyReports`) → `ExpensesNotAllowed`; role → `ExpenseForbidden`.
  - Create: id = request.Id ?? Ulid; global lookup with `IgnoreQueryFilters` — same business + same content → return existing (200), else `ExpenseConflict` 409; OrderId must exist in the shop (`ExpenseOrderInvalid` 400; cancelled/collected orders allowed); advisory lock on id (`pg_advisory_xact_lock(hashtext(id))`) to make concurrent replays safe.
  - List: AsNoTracking, `SpentOn` within the Accra month (`ReportRules.TryResolveMonth`), category, orderId (no month needed), includeVoided; order by SpentOn desc, CreatedAtUtc desc, Id; totals computed by a grouped query over the same filter (voided excluded). Names joined from staff/orders in one round trip.
  - Get, Void (idempotent; `BaseModifiedUtc` mismatch → `Stale` 409 with fresh DTO).
  - Logs `access.expenses_viewed` (throttled 1 h, like payments) on list.
- `RecordError` additions: `ExpensesNotAllowed`, `ExpenseForbidden`, `ExpenseNotFound`, `ExpenseConflict`, `ExpenseInvalid`, `ExpenseOrderInvalid`. Order delete: `OrderService.DeleteAsync` refuses when linked expenses exist (including voided, same as payments) → `OrderHasExpenses` (409 `ORDER_HAS_EXPENSES`, "Expenses are recorded on this order, so it can't be deleted. Keep the order."); sync order delete → existing `DeleteRefused` conflict with the same message.
- `AuditActions`: `ExpenseRecorded = "expense.recorded"`, `ExpenseVoided = "expense.voided"`, `ExpensesViewed = "access.expenses_viewed"`, labels, `IsExpense`, activity filter group `("expense.", "Expenses")`. Activity shows to Owner and Manager (existing audit policy).

### Reports (`MonthlyReportCalculator`, additive)

- Input `ReportExpenseRow(Amount, Category, SpentOn, IsVoided)`; voided ignored.
- `MonthlyReportDto` adds: `Spent`, `ExpenseCount`, `Profit` (= MoneyIn − Spent, may be negative), `PreviousProfit`, `ProfitChangeDisplay`, `IsLoss`, `SpentByCategory: IReadOnlyList<CategoryTotalDto>` (sorted by total desc, zero categories omitted), `HasExpenses`.
- `MonthTrendDto` adds `Spent`, `Profit` for the 6-month trend.
- `IsEmpty` = no payments, no orders and no expenses.
- Replace `ReportRules.CostsNote` with `ProfitNote`: "Profit is money in minus the expenses you recorded for the month. Money still owed and costs you haven't recorded aren't counted." When the month has no expenses: "No expenses recorded this month, so profit equals money in."
- Same calculator on server (`MonthlyReportService` loads expenses for the 6-month window by `SpentOn`) and phone (`ReportLocalService`). New fields are additive; old phones ignore them.

### Export (`BusinessExportService`)

Add `expenses` array (all rows incl. voided: id, amount, category, categoryLabel, spentOn yyyy-MM-dd, note, orderId, recordedByUserId, isVoided, voidedAtUtc, voidedByUserId, voidReason, createdAtUtc). Works while read-only (export is `[AllowWhenReadOnly]`) and on Starter after downgrade (export is data the shop owns).

### Plan emails (`PlanEmailService` / `EmailTemplates.MonthlySummary`)

Decision: for shops with `ProfitAndMonthlyReports`, the monthly Owner summary adds "Money in", "Spent" and "Profit/Loss" for the month just ended (computed with the same calculator), plus a link to `/Reports`. Starter emails unchanged. Weekly summary unchanged.

## 4. API (`ExpensesController`, `[Authorize(Policy = "RequireStaff")]`, role check in service)

| Method & route | Success | Errors |
|----------------|---------|--------|
| `GET /api/expenses?month=yyyy-MM&category=&orderId=&includeVoided=true&page=1&pageSize=50` | 200 `ExpenseListResponse` (works read-only) | 400 `EXPENSE_FILTER_INVALID` (bad month/category/page), 403 `EXPENSES_NOT_ALLOWED`, 403 `EXPENSES_FORBIDDEN` |
| `GET /api/expenses/{id}` | 200 `ExpenseDto` | 404 `EXPENSE_NOT_FOUND` (also other shop's id), 403 as above |
| `POST /api/expenses` | 201 `ExpenseDto` + Location; 200 on identical replay | 400 `EXPENSE_INVALID` / `VALIDATION_FAILED`, 400 `EXPENSE_ORDER_INVALID`, 409 `EXPENSE_CONFLICT`, 403 `SUBSCRIPTION_READ_ONLY`, 403 as above |
| `POST /api/expenses/{id}/void` body `{ reason, baseModifiedUtc? }` | 200 `ExpenseDto` (also when already voided — idempotent like payments, so no `EXPENSE_ALREADY_VOIDED`) | 400 `EXPENSE_INVALID` (reason), 404, 409 `STALE_UPDATE`, 403 read-only/plan/role |
| `GET /api/reports/monthly` (existing) | additive fields from 3 | unchanged |
| `DELETE /api/orders/{id}` (existing) | | new 409 `ORDER_HAS_EXPENSES` |

All errors via `ApiProblems.ForExpense` (ProblemDetails with `code`, plain `detail`). Rate limiting: existing per-user policy. Order of checks: auth → plan → role → validation → existence.

## 5. Sync (server `SyncService` + `Mobile.Data`)

### Contracts

- `SyncExpenseDto(Id, Amount, Category, SpentOn, Note, OrderId, IsVoided, VoidedAtUtc, VoidReason, CreatedAtUtc, DateModifiedUtc)` (user ids are server-only).
- `SyncPushOperation.Expense`, `SyncPushResult.Expense`, `SyncPullResponse.Expenses` (init; null from older servers).
- `SyncErrorCodes`: `ExpenseMismatch = "SYNC_EXPENSE_MISMATCH"`, `ExpensesNotAllowed = "EXPENSES_NOT_ALLOWED"`, `ExpensesForbidden = "EXPENSES_FORBIDDEN"`.

### Server push (`ApplyExpenseAsync`)

- Upsert only; `delete` → Failed `SYNC_PAYLOAD_INVALID`.
- Plan off → Failed `EXPENSES_NOT_ALLOWED`; Tailor → Failed `EXPENSES_FORBIDDEN` (phones normally never send these, see engine rules).
- Lenient entry: category normalised, future date clamped, amount invalid → Failed `SYNC_PAYLOAD_INVALID`.
- New id → create (RecordedBy = caller). Same id + same content → Applied, merging a void from either side (void wins; first reason kept; VoidedBy = first voider). Same id + different amount/category/date/order → Conflict `SYNC_EXPENSE_MISMATCH` with the server copy (never overwritten).
- `OrderId` unknown/deleted on the server → keep the expense, store `OrderId = null`, append "[order removed]" to the note, Applied **with the server copy** so the phone adopts it. (A money record is never lost because an optional link broke.)
- Read-only shop: push still applies (offline work must land), matching payments.

### Server pull

- New phase `PhaseExpenses = 5` appended after payments; `PhaseLast = PhaseExpenses`; cursor JSON key `x`; `CurrentVersion` stays 2 (old cursors simply have no `x`).
- Phase skipped with `cursor.Expenses = null` when the role can't manage or the plan lacks the entitlement (so a later promotion/upgrade pulls everything).

### Phone (`Mobile.Data`)

- `LocalDbContext`: `DbSet<Expense>`, same config, `SpentOn` stored as TEXT `yyyy-MM-dd` (EF converter; sorts and compares correctly), `ServerKnown` column + `IX_Expenses_Unknown` filtered index, indexes `(BusinessId, SpentOn)`, `(BusinessId, OrderId)`. Order FK: none locally (link is optional; a missing order shows "Order removed").
- `LocalSchemaMigrator` **version 13** = Expenses table + indexes (forward-only; v12 is the latest today).
- `SyncQueueWriter`: queue `Expense` upserts only (label "Expense GH₵ 120.00"), ParentId = OrderId when set.
- `SyncEngine`: push sort rank after payments; adoption (`UnadoptedExpenses`/`UnqueuedExpenses`, `MarkExpensesKnownAsync`); **skip pushing expense ops while `LocalSubscriptionGate.Current?.CanReports != true` or role is Tailor** (they stay Pending with Sync details text "Waiting for the Workshop plan" / removed on Tailor purge); apply pulled/result copies with `SuppressSyncQueue`; deferred apply when the linked order isn't local yet (`SyncDeferred`, released after orders); resync prune list includes expenses not in `seen` and not queued; conflict text for `SYNC_EXPENSE_MISMATCH`: "A different expense with this id was saved elsewhere. Keep both or keep the saved one." (Keep mine = re-record with a new id; Keep theirs = drop local).
- Order deleted on server with a local unsynced expense linked: the server refuses deletes with linked expenses; for the remaining race the push rule above detaches the link.
- Tailor role change: `IExpenseLocalService.PurgeHiddenAsync` (non-queued rows) + `ResyncPending`, same trigger as payments.
- Sign-out: `StopAsync` then `LocalDatabaseService.WipeAsync` deletes the database file — expenses included, no extra code; add a test assertion.
- `LocalDataVersion.NotifyChangedBySync` already fires; Expenses/Reports/Order detail view models subscribe and reload.
- `SyncStatusViewModel` / Sync details: entity label "Expense", states for the codes above.

## 6. Phone screens (MAUI)

All new pages: XAML with compiled bindings (`x:DataType`) or code-only `Ui` builders matching neighbours (ReportsPage is code-only; forms follow `RecordPaymentPage`). Routes registered in `AppShell`, DI in `MauiProgram`. 48 dp targets, `SemanticProperties` on every control, status = colour + text + icon, SyncChip in the header.

1. **More → Money** section: "Monthly reports" (existing) + **"Expenses"** (Owner/Manager, not Free). Starter/trial/unknown: tapping shows the upgrade message page state (same as reports). Tailor: hidden.
2. **ExpensesPage** (`ExpensesViewModel`): month switcher (‹ November 2026 ›, no future months, back to Jan 2020); summary card "Spent this month GH₵ X · N expenses"; category chips (All + six, horizontally scrolling, selected = filled); list rows: category icon + label, amount, `dd MMM yyyy`, note first line, order ref chip ("#A1B2 · Efua Mensah") when linked, badges "Not synced yet" (queued) and "Voided" (strikethrough amount, grey); pull-to-refresh triggers sync; toolbar/primary button "Record expense" (hidden when read-only or not allowed); states: loading skeleton, empty ("No expenses in November 2026. Record fabric, staff pay, rent and other costs to see your profit."), filtered empty, offline banner (list still works from SQLite), read-only banner, not-allowed state. Tap row → detail.
3. **RecordExpensePage** (`RecordExpenseViewModel`, query `orderId` optional): Amount (numeric keyboard, GH₵ prefix, validation messages from `ExpenseRules`), Category (picker or six chips, required), Date (DatePicker, default today Accra, max today, min 01 Jan 2020, shown `dd MMM yyyy`), Note (editor, counter at 2000), Order (optional: "Link to an order" → order search picker reusing the order list search; prefilled and locked-but-removable when opened from an order), Save (disabled while saving; double-tap safe via client ULID created once per page), Cancel with unsaved-changes prompt (`IBackAware`). On save: toast "Saved on this device" when offline/queued, "Expense recorded" when synced; back to the previous page. Errors inline + summary for screen readers.
4. **ExpenseDetailPage** (`ExpenseDetailViewModel`): amount, category, date, note, linked order (tap → OrderDetailPage, or "Order removed"), recorded by + when, sync badge; voided block (reason, who, when). "Void expense" (Owner/Manager, not voided, not read-only) → sheet with reason (required, 3+ chars) and confirm "Void GH₵ 120.00? It stays in your records and stops counting toward profit." Offline void queues and shows "Not synced yet".
5. **OrderDetailPage**: new "Expenses for this order" section (Owner/Manager + plan): total spent on this order, up to 3 latest rows, "See all" (ExpensesPage filtered by order, month switcher hidden), "Add expense" (opens RecordExpensePage with orderId). Order delete confirmation text explains "has expenses" refusal.
6. **ReportsPage** updated: cards Money in · Spent · Profit/Loss (with change vs last month), "Spent by category" bars (text + amount, not colour only), 6-month trend showing in/spent/profit per month, `ProfitNote`, link "See expenses" → ExpensesPage for that month. Live refresh on sync.
7. **Home**: no new quick action (keeps four). Free: nothing changes.
8. Update `needlebase-uiux` [information-architecture](../needlebase-uiux/information-architecture.md), [mobile-screens](../needlebase-uiux/mobile-screens.md), [content-and-states](../needlebase-uiux/content-and-states.md) in the same change.

## 7. Web pages (Razor, HTTP-only to the API, strict CSP, no inline styles/scripts)

1. **Sidebar**: "Expenses" under Reports for Owner/Manager (`User.CanSeePayments()`), with Material icon; Tailor never sees it.
2. **`/Expenses`** (`Pages/Expenses/Index`): month selector (‹ › links + `<input type="month">` GET form), category filter (select), "Include voided" checkbox, summary strip (Spent, count, top category), table (Date · Category · Amount · Note · Order · Recorded by · Status) collapsing to cards below md, pagination, row "Void" button → `/Expenses/Details/{id}`. States: empty, filtered empty, not-allowed (upgrade text + link to Licence page for Owner), read-only banner (no Record/Void buttons), API error banner.
3. **`/Expenses/Create`** (`?orderId=` prefill): amount, category select, date (`type=date`, max today), note (maxlength 2000), order picker (search box → select of recent open/collected orders; prefilled read-only label with "Remove link" when orderId given); antiforgery; hidden client ULID generated on GET so a double submit is idempotent; server validation messages mapped from ProblemDetails; success → redirect to `/Expenses?month=` with TempData "Expense recorded".
4. **`/Expenses/Details/{id}`**: all fields, linked order link, voided info, Void form (reason textarea required, confirm checkbox "I understand this stays in the records", POST with `baseModifiedUtc`; `STALE_UPDATE` shows the fresh copy).
5. **`/Orders/Details`**: "Expenses for this order" card (total + rows + "Add expense" → `/Expenses/Create?orderId=`), Owner/Manager + plan only.
6. **`/Reports`**: Spent and Profit/Loss tiles, by-category table, trend columns, new note, link to `/Expenses?month=`.
7. **`/Activity`**: "Expenses" filter group.
8. **Landing / Terms — applied 1 Dec 2026 (user signed off)**: `LandingSalesInfo` Workshop highlight is now "Monthly reports with profit after costs" (replaces "Monthly reports of money in and owed"; Production inherits via "Everything in Workshop"). Terms "Business Data" now ends "payment records and expense records" and Privacy section 2 has an "Expense records" item (notes may name staff, e.g. "Kofi's pay"; keep notes to what the shop needs), in all three copies (docs/legal, web, MAUI); "Last updated" 1 December 2026. Final legal text still to be reviewed by the user or their lawyer.
9. `INeedleBaseApi`: `GetExpensesAsync`, `GetExpenseAsync`, `RecordExpenseAsync`, `VoidExpenseAsync`.

## 8. Tests and gates

| Project | Tests |
|---------|-------|
| Domain.Tests | `ExpenseTests`: create rules (amount bounds/decimals, category, date range, note clean), void idempotent/first reason wins, DetachOrder |
| Application.Tests | `ExpenseRulesTests` (strict vs lenient, category normalise, future-date clamp), `MonthlyReportTests` additions (profit, loss, voided ignored, by-category order, trend, Accra month edges 31 Oct/1 Nov, empty), `PlanCatalogTests` unchanged |
| Api.Tests | `ExpensesApiTests`: record 201/replay 200/conflict 409; list filters + totals + pagination; get 404 other shop; void 200 twice, stale 409; Tailor 403 all routes; Starter/trial/unknown 403 `EXPENSES_NOT_ALLOWED`; keyless/complimentary allowed; invalid/foreign orderId 400; read-only POST 403, GET 200; order delete 409 `ORDER_HAS_EXPENSES`; audit rows recorded/voided/viewed (throttled); export contains voided + live; `ReportsApiTests` profit fields; `ExpenseSyncTests`: push create/replay/void merge/mismatch/plan/Tailor/delete-op/unknown order detach, pull phase 5 order + Tailor/Starter skip + cursor reset + old cursor without `x` |
| Mobile.Tests | `ExpensesMobileTests`: offline record → reopen → one row after sync; queue skipped while plan off; void offline; Tailor purge; v12→v13 migration; Free remap; sign-out wipe; `ReportLocalService` profit equals server calculator; view-model validation messages |
| Web.Tests | `ExpensesPageTests` (render, not-allowed, read-only hides forms, Tailor denied, prefilled orderId), `ReportsPageTests` updated, nav test |

**Journey J6** (see [journeys](../needlebase-uiux/journeys.md)).

**Gates before calling it done:** clean `dotnet build -c Release --no-incremental -warnaserror` for the solution (Android head as far as the known XA0033 allows), full `dotnet test`, migration applies on a fresh and an existing database, Ralph Balanced pass, J6 on emulator + browser. Then update statuses here, in [SKILL.md](SKILL.md) step 7, [phases.md](../needlebase-phases/phases.md) and the pointers.

## 9. Build order (one PR-sized chunk at a time, stop for the user between chunks if asked)

1. Domain (`Expense`, `ExpenseCategory`, limits, `MoneyRules`) + tests. **Done 27 Nov 2026** (`Domain/Entities/Expense.cs`, `Enums/ExpenseCategory.cs`, `Common/MoneyRules.cs` shared with `Payment`, `FieldLimits.ExpenseCategory`, `DomainErrorCodes.ExpenseInvalid`; `ExpenseTests`). `SyncEntityType.Expense` constant added in chunk 2 (for server stamping) but joins `All` only in chunk 5, so sync never accepts an op it can't apply.
2. Infrastructure EF + migration + audit capture + epoch restamp. **Done 27 Nov 2026** (`ApplicationDbContext` `Expenses` config + `IApplicationDbContext.Expenses`; migration `20261127084705_Expenses` with `trg_expenses_sync_tx`, verified on a fresh DB, the dev DB and Down/Up; `BumpSyncEpochAsync` restamps Expenses; SaveChanges stamps `SyncModifiedUtc` via `SyncEntityType.Expense`, which stays **out of** `SyncEntityType.All` until chunk 5; `AuditCapture.ExpenseEvents` + `AuditActions` expense.recorded/voided/updated/deleted, "Expenses" activity group, recorder/voider ids skipped in change lists; owner shop delete purges Expenses before Orders; tests `ExpensePersistenceTests`). No check constraints: Payments have none, the Domain enforces the rules.
3. Application/Infrastructure service, validators, `RecordError`/`ApiProblems`, order-delete guard, controller + API tests. **Done 27 Nov 2026**: `Application/Expenses/ExpenseRules` (strict/lenient, category normalise, date clamp, void reason ≥ 3) + `ExpenseService` (in Application next to `PaymentService`, so sync can reuse it; plan check through new `IPlanAccess` → `Infrastructure/Licensing/PlanAccess`), `Contracts/Expenses/ExpenseDtos` (`ExpenseSaveResult` tells 201 from replay 200), `IApplicationDbContext.LockForExpenseAsync` (advisory id lock, then the order row), `RecordError` + codes `EXPENSES_NOT_ALLOWED`/`EXPENSES_FORBIDDEN`/`EXPENSE_NOT_FOUND`/`EXPENSE_CONFLICT`/`EXPENSE_INVALID`/`EXPENSE_ORDER_INVALID`/`EXPENSE_FILTER_INVALID`, `ApiProblems.ForExpense`, `OrderError.HasExpenses` → 409 `ORDER_HAS_EXPENSES` (sync order delete → `DeleteRefused`), `ExpensesController`, `access.expenses_viewed` (1 h throttle). Deviations: request validation uses DataAnnotations like payments (no FluentValidation in the repo); page size uses the shared defaults (20, max 100); `ExpenseDto` carries `RecordedByUserId`/`VoidedByUserId` (clients map names from the staff list; Application can't read Identity names). Tests: `ExpenseRulesTests`, `ExpensesApiTests`.
4. Reports calculator/DTO + export + plan email + tests. **Done 27 Nov 2026**: `ReportExpenseRow` + optional `expenses` argument on `MonthlyReportCalculator.Build` (voided ignored; unknown category → Other; month = Accra `SpentOn`); `MonthlyReportDto` adds `Spent`, `ExpenseCount`, `PreviousSpent`, `SpentByCategory` (biggest first, ties in category order) and computed `Profit`, `PreviousProfit`, `IsLoss`, `HasExpenses`, `ProfitLabel`/`ProfitDisplay` ("Loss" + absolute amount), `ProfitChangeDisplay`, `ProfitNote`; `MonthTrendDto` adds `Spent` + computed `Profit`/`IsLoss`/`ProfitLabel`/`ProfitDisplay`; `IsEmpty` counts expenses. `ReportRules.ProfitNote`/`NoExpensesNote`/`ProfitNoteFor`; `CostsNote` kept (still shown by phone/web report screens) until chunks 7/8 switch to `ProfitNote`, then delete it. `MonthlyReportService` adds a third no-tracking query (six-month `SpentOn` window). `ReportLocalService` passes no expenses until chunk 6. Export: `expenses` array (live + voided, `categoryLabel`, `spentOn` yyyy-MM-dd). Monthly Owner email: `MonthProfitSummary` block "Last month (October 2026)" Money in / Spent / Profit or Loss + `/Reports?month=` link, only when `ProfitAndMonthlyReports`; Starter and weekly unchanged. The email uses SQL sums with the calculator's rules (same numbers, no row load). Tests: `MonthlyReportTests` +6, `PlanEmailTemplateTests` extended, `ReportsApiTests` +1, `ExpensesApiTests` export/downgrade +1, `StaffApiTests` monthly profit Workshop vs Starter +1.
5. Sync contracts, server push/pull + tests. **Done 27 Nov 2026**: `SyncEntityType.Expense` joins `All`; `SyncExpenseDto` (+ `SyncMapper.ToDto(Expense)`), `SyncPushOperation.Expense`, `SyncPushResult.Expense` (optional last parameter), `SyncPullResponse.Expenses` (init), `SyncErrorCodes.ExpenseMismatch`/`ExpensesNotAllowed`/`ExpensesForbidden`. Push `ApplyExpenseAsync` goes through `IExpenseService` lenient record/void (plan → `EXPENSES_NOT_ALLOWED`, Tailor → `EXPENSES_FORBIDDEN`, delete → `SYNC_PAYLOAD_INVALID`, bad amount → `SYNC_PAYLOAD_INVALID`, same content → Applied + void merge (first reason wins), different content → Conflict `SYNC_EXPENSE_MISMATCH` with the server copy, another shop's id → `SYNC_REJECTED`, missing order → detached + Applied with the server copy, applies on read-only shops). Pull `PhaseExpenses = 5` after payments, skipped with the position reset for Tailors and plans without reports (one plan lookup per page via `IPlanAccess`). **Deviation:** the cursor key is `z`, not `x` (`x` is already the cap); old cursors without `z` decode fine and read all expenses. Tests: `ExpenseSyncTests` (11).
6. Mobile.Data (v13, queue, engine, local service, purge, remap) + tests. **Done 27 Nov 2026**: `DbSet<Expense>` (table `Expenses`, no FK to Orders, indexes `(BusinessId, SpentOn)`, `(BusinessId, OrderId)`, filtered `IX_Expenses_Unknown`; `SpentOn` = EF 9 native DateOnly TEXT `yyyy-MM-dd`); `LocalSchemaMigrator` v13 `V13Expenses` (matches EnsureCreated); `ThrowIfReadOnly` covers expenses. `SyncQueueWriter` queues `Expense` upserts (label "Expense GH₵ 120.00", ParentId = linked order). `SyncEngine`: adoption (`UnadoptedExpenses`/`UnqueuedExpenses`, `MarkExpensesKnownAsync`), push rank 4 (after payments), **plan hold** `SyncEngine.ExpensesSyncAllowed(businessId)` = last pulled `LocalSubscriptionGate` for this shop has `CanReports` (unknown = hold; items stay Pending, untouched); `RunAsync` pushes again right after a pull that turns the plan on (upgrade / first pull); a server `EXPENSES_NOT_ALLOWED` keeps the item Pending (LastError = `ExpenseRules.NotAllowedMessage`, no retry count) and holds the rest of that run; result/pulled copies via `ApplyExpenseCopiesAsync` (ServerKnown); phase-5 pull applied directly, **no deferral** (an expense never waits for its order; a missing/removed order shows "Order removed"); resync prune deletes server-known expenses the server didn't send (Starter/Tailor) and adopts never-synced ones; `SYNC_EXPENSE_MISMATCH` text + Keep mine (re-record under a new id, keep both) / Keep theirs (server copy); `SeenIds.Expenses`, `DeleteLocalAsync` expense case. `IExpenseLocalService`/`ExpenseLocalService` (registered in MauiProgram): `RecordAsync` (strict `ExpenseRules.Check`, client ULID, same-id replay, order must be local, refused with the upgrade message when the last pulled plan lacks reports, read-only/storage-full messages), `VoidAsync` (reason ≥ 3, idempotent), `ListAsync(ExpenseListQuery)` (month/category/order/includeVoided, totals + by-category in C#), `GetAsync`, `PurgeHiddenAsync`; `LocalExpense` (`IsPending`, `StatusBadge`, `OrderLine` incl. "Order removed"), `LocalExpenseList`. Tailor purge trigger: `SyncService.AfterRun` in MauiProgram (after each sync, role can't manage → `PurgeHiddenAsync`); the engine itself doesn't know the role (server refuses Tailor pushes with `EXPENSES_FORBIDDEN` → Failed). `ReportLocalService` passes non-voided local expenses (six-month `SpentOn` window, queued included). `FreeUpgradeLocalService` remaps/has-rows include `Expenses`. Sign-out wipe needs no code (file deleted). Tests: `ExpensesMobileTests` 12 (reopen + one row, plan hold + upgrade, server plan refusal, void + filters, record rules/replay, mismatch keep both, order removed, Tailor purge, v12→v13, Free remap, wipe, report = calculator). Chunk 7 to do: Sync details text "Waiting for the Workshop plan" for held items (the queue row has no flag; derive from `ExpensesSyncAllowed`), view-model validation tests.
7. Phone screens (More, list, record, detail, order section, reports). **Done 27 Nov 2026**: code-only pages like Reports/Staff (`Views/ExpensesPage`, `RecordExpensePage`, `ExpenseDetailPage`, shared `ExpenseUi`), routes in `AppShell`, transient VMs/pages in `MauiProgram` (list refresh and record use `SyncService.SyncForRefreshAsync`). Gate `ExpenseAccess.Gate` = Free → Workshop text; Tailor → forbidden; `CanReports != true` (Starter or unknown) → upgrade text. More → Money card: "Expenses" row under Monthly reports (Owner/Manager only; Starter row explains the plan; Free never sees the online slot). `ExpensesViewModel`: month switcher (Jan 2020 … this month, `?month=` clamped), summary, All + 6 chips, rows (category, amount, `dd MMM yyyy`, first note line, order chip / "Order removed", "Not synced yet", "Voided"), pull-to-refresh sync, `?orderId=` mode (no month switcher), empty / filtered-empty / offline / read-only / not-allowed states, live refresh. `RecordExpenseViewModel`: GH₵ amount (`RecordPaymentViewModel.TryParseAmount`), category chips, DatePicker 01 Jan 2020 … today (Accra), note counter "n / 2000", optional order (prefilled via `?orderId=`, removable, search picker; a missing order unlinks with a message), one client ULID per page (double tap = one row), `IBackAware` + own Back/Cancel ask "Discard this expense?", inline errors + summary banner, toast "Saved on this device" unless a sync right after save shows it is no longer pending ("Expense recorded"). `ExpenseDetailViewModel`: all fields, open order (or "Order removed"), "Recorded by you/name · when" (pulled rows: "Recorded when"), sync badge, voided block, "Void expense" with reason ≥ 3 + confirmation, live refresh. `OrderDetailPage` (XAML, compiled bindings): "Expenses for this order" (total, latest 3, See all → `ExpensesPage?orderId=`, Add expense → `RecordExpensePage?orderId=`), Owner/Manager + plan only; the phone has no order delete, so no delete text changed. `ReportsPage`: Money in · Spent · Profit/Loss cards with change vs last month (`ReportsViewModel.SpentChange`), "Spent by category" bars (text + amount, bar decorative), trend rows in/spent/profit, `r.ProfitNote` replaces `CostsNote` on the phone (`ReportRules.CostsNote` kept for web until Chunk 8), "See expenses" → `ExpensesPage?month=`, live refresh. Sync details: kind "Expense", held pending expense items read "Expense · Waiting for the Workshop plan" (derived from `LocalSubscriptionGate.Current.CanReports`), `SYNC_EXPENSE_MISMATCH` → Keep both / Use theirs. Tests: `ExpensesUiTests` 12 (gate, list gating, list/filter/empty, month clamp, read-only, record validation, back prompt, offline save once, record blocked, detail void, reports binding, sync details text). UI/UX docs (needlebase-uiux) deferred to Chunk 9.
8. Web pages (nav, list, create, details, order card, reports, activity) + tests. **Done 27 Nov 2026**: `INeedleBaseApi`/`NeedleBaseApi` `GetExpensesAsync` (page/pageSize clamped, `includeVoided`, month/category/orderId), `GetExpenseAsync`, `RecordExpenseAsync`, `VoidExpenseAsync` (order expenses = list with `orderId`, no extra route). `Services/ExpenseWeb` (role check `CanSeeExpenses`, cached licence status shared with the banner, names from `api/staff/names` → "Former team member"/"Not recorded", order line incl. "Order removed", first note line). Sidebar (`_NavLinks`): "Expenses" under Reports for Owner/Manager. `/Expenses`: ‹ › month links + `type=month` GET form (Jan 2020 … this month; bad/future month → this month), "Include voided" (default on), All + 6 category links, `?orderId=` view (order header, "All expenses" chip, no month switcher), summary (spent, count, biggest cost), table collapsing to cards (Date · Category · Amount · Note · Order · Recorded by · Status/Void), pager, "Record expense" hidden when read-only; states empty / filtered empty / Starter upgrade card (Owner → Licence page, Manager → ask the owner) / read-only banner / Api error; Tailor → forbidden text, no Api call. `/Expenses/Create`: client ULID made on GET (double submit = one row; `data-nb-once-submit`), amount (GH₵, `EditModel.ParseMoney`), category select, `type=date` 2020-01-01 … today (Accra), note maxlength 2000, order prefilled from `?orderId=` with "Remove link" or a select of the 30 latest orders + GET search; strict `ExpenseRules.Check` + field errors and summary; Api codes mapped (EXPENSES_NOT_ALLOWED → upgrade card, SUBSCRIPTION_READ_ONLY, EXPENSE_ORDER_INVALID → order field, EXPENSE_CONFLICT → new id + message); success → `/Expenses?month=` or back to the order with "Expense recorded." `/Expenses/Details/{id}`: all fields, order link or "Order removed", recorded by + when, voided block, Void form (reason ≥ 3, confirm box "I understand this stays in the records", `baseModifiedUtc`; STALE_UPDATE / already voided show the fresh copy). `/Orders/Details`: "Expenses for this order" card (total + latest 5, See all → `/Expenses?orderId=`, Add expense → `/Expenses/Create?orderId=` hidden when read-only); hidden for Tailor and when the Api refuses (Starter). The web has no order delete, so `ORDER_HAS_EXPENSES` needs no web copy (the shared `OrderErrorMessages` text exists). `/Reports`: Money in · Spent · Profit/Loss tiles with change vs last month (`IndexModel.SpentChange`), "Spent by category" bars (text + amount; SVG bar, CSP-safe), trend columns in / spent / profit / orders, `r.ProfitNote`, "See expenses for {month}" → `/Expenses?month=yyyy-MM` (same key as Reports, not year+month). `ReportRules.CostsNote` removed (no references left). `/Activity`: the "Expenses" filter group and labels already existed (chunk 2); `access.expenses_viewed` stays under "Sensitive views"; activity rows for an expense get an "Open expense" link. Tests: `ExpensesPageTests` (14 model + 4 render: list/names/month bounds/filters/order view, Tailor no calls, Starter upgrade, read-only hides Record/Void, create prefill/validation/post/refusals, details order removed + 404, void reason/confirm/stale, order card owner/Tailor/Starter; rendered list, create antiforgery + prefill, details void form, Tailor no link, order card), `ReportsPageTests` (profit note, spent card, see-expenses link; spent change/loss), `ApiClientTests` +2 (list URL + JSON, record/void routes and body).
9. uiux docs, landing copy (after the user agrees), J6, gates. **Done 30 Nov 2026**; landing and legal wording applied 1 Dec 2026: uiux `information-architecture.md`, `mobile-screens.md` (new Money section), `content-and-states.md` (expense codes and shared copy) and `journeys.md` J6 updated; J6 PASS on emulator + Chrome (see journeys.md); Release build 0 warnings (only the existing Android XA0033 Java-version error); full `dotnet test` green. Applied 1 Dec 2026: Workshop landing highlight "Monthly reports with profit after costs"; "expense records" in Terms Business Data and the Privacy list (expense notes may name staff).

## 10. Open questions (answer before coding)

1. Category list and labels above — keep, rename or add (e.g. "Tailoring outsourced")?
2. Monthly summary email gets profit (planned) — and should the weekly one too?
3. Allow recording on the website, or phone only? (Plan: both, since Owners do bookkeeping on a computer.)
4. Future dates: block (planned) or allow for planned costs?
5. ~~Approve flagging Terms "Business Data" / Privacy list to add "expense records"~~ — applied 1 Dec 2026; final text for your/lawyer's review.
6. ~~Change the landing Workshop line to mention profit after costs~~ — applied 1 Dec 2026.
