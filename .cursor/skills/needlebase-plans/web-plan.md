# Web portal extras — umbrella plan (simple on the phone, rich on the web)

**Screen design before a chunk (7 Dec 2026):** a remaining chunk that shows a screen, or that adds data a screen will show, gets its UI/UX written into the skills before any code. The section of that name, below, is the rule. **Status: plan written 1 Dec 2026; all decisions taken by the user 1 Dec 2026 (four explicit choices — web can create and record W1, import on every paid plan W11, email reminder drafts to any customer with an email W12, regulars/not-seen-lately numbers W13 — and every other recommendation accepted, including the `OfficeTools`/`ShopDisplay` plan flags W5); D1–D3 built 1 Dec 2026; Who owes me OW1 (API + indexes) and OW2 (`/Money/Owed` page) built 1 Dec 2026; OW3 (reminders) built 2 Dec 2026; OW4 (customer statement) built 2 Dec 2026; OW5 (statement PDF + owed CSV) built 2 Dec 2026; OW6 (Top owing dashboard feed + J8) built 2 Dec 2026; OW7 (phone owed line) built 2 Dec 2026 — Who owes me OW1–OW7 complete; Create on the web WC1 (API client + form pattern), WC2 (new/edit customer + minimal customer page), WC3 (new order with deposit), WC4 (record payment + receipts) WC5 (void payment + cancel order), WC6 (sync and conflict hardening) and WC7 (docs + journey J8b) built 2 Dec 2026 — Create on the web WC1–WC7 complete; Orders group O1 (API filters) and O2 (web filter UI + print stylesheet) built 3 Dec 2026; O3 (bulk status and assign) built 7 Dec 2026; O4 (orders CSV) built 7 Dec 2026; morning view M1–M2 built 7 Dec 2026; reports R1–R6 built 7 Dec 2026; production P1–P6 built (P1–P5 7 Dec 2026; shop display P6 8 Dec 2026); customers C1–C6 built (group complete 8 Dec 2026; import Privacy/Terms still PROPOSED); staff S1–S4 built 8 Dec 2026 (group complete; J12 not run); expenses extras E1 built 8 Dec 2026 (range + CSV + print + Spent by month).** Single source of truth for the web portal extras. Feature detail lives in the linked docs; other skills only point here. Do not start the next chunk until the user asks. Follow [standing-rules.md](../standing-rules.md). Legal wording in §9 is **PROPOSED, not applied**.

Why: the phone is the tool at the counter and on the cutting table; it must stay quick and work offline. The owner's office work — chasing money, planning the week, reviewing staff, preparing figures for an accountant — is easier on a big screen. Making the web the "office desk" gives Workshop (GH₵150/month) clear extra value over Starter without taking anything away from the phone.

| Feature | Doc | First build? |
|---------|-----|--------------|
| Who owes me, reminders, customer statements | [web-owes-plan.md](web-owes-plan.md) | **1st (after shared pieces D1–D3)** |
| Create on the web: new customer, new order (with deposit), record payment, void payment, cancel order | this doc (§5A) | **2nd (decided 1 Dec 2026)** |
| Expenses extras, orders search + bulk actions, morning view, admin audit | this doc (§5–§7) | 3rd (orders/morning view), 8th (expenses) |
| Reports: any date range, charts, accountant pack | [web-reports-plan.md](web-reports-plan.md) | 4th |
| Production calendar, workload, job sheets, shop display | [web-production-plan.md](web-production-plan.md) | 5th |
| Customer history, regulars, lapsed customers, spreadsheet import | [web-customers-plan.md](web-customers-plan.md) | 6th |
| Staff: who does what, orders finished, workload | [web-staff-plan.md](web-staff-plan.md) | 7th |

## 1. Principles (accepted by the user, 1 Dec 2026; rule 1 updated the same day)

1. **Counter/offline work stays on the phone; the web can also create and record, but is online-only.** Measurements, new orders, recording payments, status changes, receipt sharing and quick expense entry stay on the phone, simple, and keep working offline. The web can also add customers, take orders, record and void payments and cancel orders (§5A) through the same API rules, but it needs a connection and never queues work offline. Measurements stay phone-only. Nothing is removed from the phone.
2. **Reviewing, chasing, planning, reporting → web, rich.** Lists across the whole shop, filters, printing, exports, bulk actions.
3. **Free is phone-only.** Every web extra is a paid perk. Starter gets the useful basics; Workshop/Production get the extras that justify the price.
4. **Same numbers everywhere.** Web and phone use the same shared calculators (`MonthlyReportCalculator`, `PaymentReceiptShare.BalanceLine`, `Money.Format`), so a balance never differs between screens.
5. **No new automatic messages to customers from these features.** Reminders are drafts the owner sends herself (WhatsApp tap-to-send link, or her own email app for any customer with an email address — decided 1 Dec 2026). Automatic emails that NeedleBase itself sends (status, receipt, correction) still need the customer's email opt-in, exactly as today — and web-created orders and payments trigger those the same way phone ones do (§5A).
6. **Plain words** for tailors, seamstresses, dressmakers and fashion workshop owners (never "sewing shops"); UK spelling; GH₵ via `Money.Format`; dates `dd MMM yyyy`; phones via `CustomerSearchKeys.FormatPhone`.

## 2. What exists today (code audit, 1 Dec 2026)

**Web pages** (`src/NeedleBase.Web/Pages`, sidebar `_NavLinks.cshtml`): Dashboard (stats: active, overdue, due in 7 days, fittings in 7 days, by status; Money card for Owner/Manager: outstanding, orders with balance, received today/7 days; "Due next" list), Production (board: one column per active status, earliest due first, "Assigned to me" for Tailors, 25 per column), Orders (list + search/status/sort/assignee filters; Details; Edit; assignee and status changes), Customers (list + search only — **no customer details page**), Payments (list, paging only — no filters), Reports (one month, Owner/Manager, Workshop+), Expenses (list/create/details/void, Workshop+), Staff (Owner: invite, role, deactivate/reactivate, reassign orders), Settings/WhatsApp, Settings/License, Activity (audit log with filters), Profile/Password, Account (login, register, invite, forgot/reset, delete).

**Web can already write:** edit an order (`Orders/Edit`, with `BaseModifiedUtc` conflict check), change status (including Cancelled) and assignee on Order details, record and void expenses (`Expenses/Create` uses a client ULID from `IdGenerator.NewId()` in a hidden field, so a double submit is idempotent), staff management, settings. **Web cannot today:** create customers, create orders, record or void payments, or edit measurements (`INeedleBaseApi` has no create-customer/order/payment or void-payment calls). **The API already can** (`POST api/customers`, `POST api/orders`, `POST api/orders/{id}/payments`, `POST api/payments/{id}/void`), with the same services sync push uses — so web creation (decided 1 Dec 2026, §5A) is mainly web forms plus `INeedleBaseApi` calls, not new server rules.

**Phone** (`src/NeedleBase.Mobile/Views`): Home, Customers (+ detail, edit, measurements), Orders (+ create, detail, edit), Payments, Record payment, Receipt, Reports (one month, offline from SQLite), Expenses (list, record, detail), More (Monthly reports, Expenses, Staff, WhatsApp, Save a copy, Go online with a licence key, Sync details, Change password, Delete account, Privacy, Terms, Check for updates). **Phone has no Activity log and no licence page for paid shops** (Settings/License is web-only).

**API** (`src/NeedleBase.Api/Controllers`): `dashboard/summary`, `customers` (list/get/create/update/delete, `phone-matches`), `orders` (list with page/search/status/sort/assignedTo, get, create, update, assignee, status, delete), `payments` (list, get, per order, record, void), `reports/monthly?month=`, `expenses`, `staff` (+ invitations, role, deactivate, reactivate, reassign-orders), `audit`, `export` (one JSON file), `subscription`, `whatsapp`, `customers/{id}/email-consent`, `sync`.

**Data facts that shape the plans:**
- Balance is **computed** (order `TotalAmount` − non-voided payments); nothing stored. Lists of balances across a shop need a grouped query, not N calls.
- `Order` has `CreatedAtUtc`, `DueDate`, `FittingDate`, `Status`, `AssignedToUserId`, but **no "finished at" timestamp** — "orders finished per person" needs new server-set `ReadyAtUtc`/`CollectedAtUtc` fields (backfilled from the audit log) ([web-staff-plan.md](web-staff-plan.md)).
- `Customer` has no "last visit" — derived from the latest order/payment date.
- Export is a single JSON file (`api/export`); there is **no CSV** anywhere yet.
- PDF: `Application/Receipts/PdfDocumentWriter` + `TrueTypeFont` + embedded Noto Sans subset (GH₵, Ghanaian letters), A5 receipt layout in `ReceiptPdf`. Reusable for statements, reports and job sheets.
- Web CSP is strict (`default-src 'self'; img-src 'self' data:; script-src 'self' 'nonce-…'; style-src 'self'`): charts must be server-rendered SVG or CSS (the Reports page already draws SVG bars), print uses a print stylesheet, no inline scripts.
- Weekly Owner summary email (Workshop+) already sends: open orders, overdue, due in 7 days, balances owed (`EmailTemplates.WeeklySummary`).

## 3. Decisions table

| # | Decision | Status |
|---|----------|--------|
| W1 | **The web can create and record** (reverses the earlier review-only proposal): new customer/edit customer, new order (with optional deposit), record payment, void payment, cancel order — online-only, through the same API services and rules as phone sync (§5A). Measurements stay phone-only. | **Decided 1 Dec 2026** |
| W2 | One shared **document service** for PDFs and CSV (statements, reports, job sheets, exports), built first, reusing `PdfDocumentWriter` and the Noto font. A4 portrait for statements/reports (printed in an office); A5 stays for receipts. | **Decided 1 Dec 2026** |
| W3 | Printing = (a) browser print with a print stylesheet for every list, and (b) a "Download PDF" for documents that are sent to someone (statements, accountant pack, job sheets). | **Decided 1 Dec 2026** |
| W4 | CSV files: UTF-8 with BOM (Excel on Windows shows GH₵ correctly), comma-separated, one header row, amounts as plain numbers (`1250.00`) plus a separate formatted column only where useful, dates `yyyy-MM-dd` in CSV (sortable) and `dd MMM yyyy` on screen/PDF, formula-injection guard (prefix `'` to cells starting `= + - @`). | **Decided 1 Dec 2026** |
| W5 | New entitlement **`OfficeTools`** (Workshop, Production, Unlimited) → `SubscriptionStatusDto.CanOfficeTools` for the office extras: printable layouts and PDFs (statements, job sheets, list print buttons), CSV downloads, bulk actions, the full morning view, calendar and workload, regulars/not seen lately, staff "Finished" figures and balance. **Starter keeps:** viewing everything on the web (lists, filters, details pages incl. the customer details page, basic morning view, staff "Right now"), the web create forms (§5A), customer import, Who owes me with WhatsApp and email reminder drafts, and the production board basics. Production-only: **`ShopDisplay`** (TV/shop-computer view). Reports pieces stay on the existing `ProfitAndMonthlyReports` (`CanReports`). | **Decided 1 Dec 2026** |
| W6 | Reminders are **drafts only** (WhatsApp link with text, email via `mailto:`/copy text); never sent by the server. | **Decided 1 Dec 2026** |
| W7 | Money pages (owes, statements, reports, expenses, payments) are **Owner/Manager only**; Tailors see their own work (production, their orders). | **Decided 1 Dec 2026** (matches existing `PaymentRules.CanManage`) |
| W8 | Read-only (lapsed) shops can **view, print and export** everything they already could; writes (web create forms, record/void payment, cancel, bulk status/assign, import, expense void) blocked by `SubscriptionWriteGuard`. | **Decided 1 Dec 2026** (matches existing behaviour) |
| W9 | Keyless and complimentary shops = Unlimited → all extras on. | **Decided 1 Dec 2026** |
| W10 | Large-shop safety: every list server-paged (max 200 per page), every aggregate one SQL query with an index, CSV/PDF generation streamed with a row cap (§8). | **Decided 1 Dec 2026** |
| W11 | Customer spreadsheet import on **every paid plan, including Starter** ([web-customers-plan.md](web-customers-plan.md) C4/C5). | **Decided 1 Dec 2026** |
| W12 | Email reminder drafts are **not** limited to customers who agreed to emails: offered for any customer with an email address, because the owner sends them herself. NeedleBase-sent automatic emails (status, receipt, correction) still need the opt-in. | **Decided 1 Dec 2026** |
| W13 | "Regular" = 3 or more orders in the last 12 months; "Not seen lately" choices 90, 180 and 365 days. | **Decided 1 Dec 2026** |
| W14 | Web create forms (§5A) on **every paid plan, including Starter** (core work, not a perk). | **Decided 1 Dec 2026** |
| W15 | Orders get server-set **`ReadyAtUtc`/`CollectedAtUtc`/`ReadyByUserId`**, backfilled from the activity log; orders without history are left out of "finished" figures with "Figures start from…" ([web-staff-plan.md](web-staff-plan.md) S1). | **Built 8 Dec 2026** (S1) |
| W16 | Statements, reminders, job sheets and reports in **English only** for now; Twi later (separate plan). | **Decided 1 Dec 2026** |

## 4. Plan gating matrix

| Feature | Free | Starter | Workshop | Production | Lapsed (read-only) |
|---------|------|---------|----------|------------|--------------------|
| Who owes me list + filters + WhatsApp reminder link | — | **Yes** | Yes | Yes | View |
| Email reminder draft (any customer with an email, W12) | — | **Yes** | Yes | Yes | View (drafts open; no server send) |
| Customer statement (screen, print and PDF), owes CSV, list "Print" buttons | — | Upsell (`OfficeTools`) | **Yes** | Yes | View/print/export |
| Morning view (dashboard delta) | — | Basic (today's due + overdue + money owed total) | Full (+ ready not collected, top owing). Fittings were removed from the dashboard 7 Dec 2026 | Full | View |
| Orders: bigger search/filters (date range, amount, customer) | — | **Yes** | Yes | Yes | View |
| Bulk status change, bulk assign | — | Upsell | **Yes** | Yes | Blocked |
| Orders CSV | — | Upsell | **Yes** | Yes | Yes |
| Reports: any date range, charts, garment/method breakdown, accountant pack | — | Upsell (existing reports gate) | **Yes** (`CanReports`) | Yes | View/export |
| Production board basics (due/pieces on cards, badges, assignee filter, paging) | — | **Yes** | Yes | Yes | View |
| Production calendar + next-week workload | — | Upsell | **Yes** | Yes | View |
| Job sheets (print/PDF) | — | Upsell (`OfficeTools`; decided: printable = office tools) | **Yes** | Yes | Print |
| Shop display (TV view) | — | — | Upsell | **Yes** (`ShopDisplay`) | View |
| **Create on the web** — new/edit customer, new order with deposit, record payment, void payment, cancel order (§5A) | — | **Yes** (core work, same as the phone) | Yes | Yes | Blocked |
| Customer details page (history, lifetime spend) | — | **Yes** | Yes | Yes | View |
| Regulars / not seen for N days | — | Upsell | **Yes** | Yes | View |
| Customer spreadsheet import | — | **Yes** (decided 1 Dec 2026, W11) | Yes | Yes | Blocked |
| Expenses web extras (range, CSV) | — | — (expenses are Workshop+) | **Yes** | Yes | View/export |
| Staff overview (who does what, finished per person, workload) | — | Basic (who has what now) | **Full** (finished counts, trends) | Full | View |

Upsell copy (Owner): "This comes with the Workshop plan. See plans" → `/Settings/License`. Manager: "Ask the shop owner about the Workshop plan." Tailor: never sees money upsells.

## 5. Orders: bigger-screen search and bulk actions (umbrella-owned)

**Phone keeps:** the Orders list with search and status filter, status change and assignment on Order detail.

**Web adds:**
- Filters on `/Orders`: status (multi), due date range ("Due between"), created date range, customer (search), assignee, amount range ("Total from … to …"), "Has a balance" (Owner/Manager), overdue only. All in the query string (shareable, back-button safe). API: extend `GET api/orders` with `dueFrom`, `dueTo`, `createdFrom`, `createdTo`, `minTotal`, `maxTotal`, `hasBalance`, `overdue` (validated, Accra dates). `hasBalance` joins a payments aggregate (Owner/Manager only; Tailor → ignored).
- Sort: due, newest, oldest, customer, total.
- **Bulk actions** (Workshop+, Owner/Manager): tick boxes + "Change status to…" / "Assign to…". New endpoints `POST api/orders/bulk/status` and `POST api/orders/bulk/assignee` taking ≤ 100 ids, each item applied through the existing `OrderService` rules (status transition rules, WhatsApp/email side effects as for a single change), per-item result list (`Updated`, `Skipped: already Collected`, `Failed: not found`). Confirmation shows the count: "Change 12 orders to Ready? Customers who opted in will get the usual message." Audit one event per order (existing) plus one `order.bulk_changed` summary (the draft code `orders.bulk_changed` does not match the `order.` activity group). Confirmation uses the status display name, so Ready is "Ready to collect".
- Orders CSV (Workshop+): the current filter, ≤ 10,000 rows: Order, Customer, Phone (formatted), Status, Created, Due, Total, Paid, Balance (Owner/Manager only), Assigned to.
- Print stylesheet: the filtered list prints as a clean table; the "Print" button is Workshop+ (`OfficeTools`, W5) — the browser's own print isn't blocked, it just gets no print layout on Starter.

Copy: "Filters", "Clear filters", "Showing 1–50 of 213 orders", empty "No orders match these filters. Clear filters", bulk bar "3 selected · Change status · Assign · Clear", results "12 orders updated. 2 skipped: already collected."

Chunks: **O1** API filters + tests (S). **Built 3 Dec 2026** (`OrderListQuery` on `GET api/orders`: `dueFrom`/`dueTo`, `createdFrom`/`createdTo` (Accra days), `minTotal`/`maxTotal`, `hasBalance` (Owner/Manager; ignored for Tailors, cancelled never owe), `overdue`, comma multi-status alongside `open`, sorts `new`/`old`/`due`/`customer`/`total`; badly shaped or reversed ranges and negative totals → 400 `VALIDATION_FAILED`; `OrderListFilterTests`). **O2** web filter UI + print stylesheet (S). **Built 3 Dec 2026** (`/Orders` filter form: status tick boxes (multi, `open` alone = Active), assignee select from staff names (+ Me), due/created date ranges, total range, Has a balance (Owner/Manager only) and Overdue only ticks, sort select (newest/due/oldest/customer/highest total) — everything in the query string via `FilterQuery`, pager keeps the filters, "Showing X–Y of Z orders", empty "No orders match these filters."; bad values dropped on the page, never sent to the Api; Print button + `.nb-print-clean` table layout gated on `OfficeTools`, otherwise the Workshop upsell shows; Web tests incl. rendered-control and Tailor-no-balance checks). **7 Dec 2026:** search, assignee and sort stay on the bar. Dates, totals, status and the balance ticks sit under More filters, which starts open when one of them is set. New order, Print and Download CSV sit beside the title. The table shows Due from 768px and Assigned from 1200px. **O3** bulk endpoints + web bulk bar (M). **Built 7 Dec 2026** (`POST api/orders/bulk/status` and `POST api/orders/bulk/assignee`, ≤ 100 ids; Owner/Manager and `OfficeTools` — Tailor 403 `ORDER_BULK_FORBIDDEN`, Starter 403 `OFFICE_TOOLS_NOT_ALLOWED`, empty or over 100 ids 400 `VALIDATION_FAILED`, bad status `ORDER_STATUS_INVALID`, unknown assignee `ASSIGNEE_INVALID`; a lapsed shop is 403 `SUBSCRIPTION_READ_ONLY` and nothing is written. Each changed order goes through `OrderService`, so the status email, the assignment email and the per-order audit stay the single-change path. Same status, Collected, Cancelled and an unchanged assignee are skipped without a write. An unknown id or another shop's id is `not_found`. One summary audit `order.bulk_changed` ("Changed several orders"). On `/Orders`, Owner/Manager with office tools and a writable plan get tick boxes and a bar; the first post shows the confirm sentence and does not call the Api, the second applies and redirects back to the same filters. `order-bulk.js` only updates the live "N selected" count. Tests: `BulkOrderCopyTests`, `OrderBulkPageTests`, `OrderBulkApiTests`, orders render test). **O4** Orders CSV (S, needs D1). **Built 7 Dec 2026** (`GET api/orders.csv`: the current O1 filter, not one page, at most 10,000 rows, `X-NeedleBase-Truncated` when the file is cut; columns Order, Customer, Phone (formatted), Status, Created, Due, Total, Paid, Balance (Owner/Manager only), Assigned to (the person's name); UTF-8 with BOM, `yyyy-MM-dd` dates, plain amounts and the formula guard from `CsvWriter`; Workshop `OfficeTools`, Starter 403 `OFFICE_TOOLS_NOT_ALLOWED`, a Tailor gets the file without Paid or Balance and `hasBalance` stays ignored; a lapsed shop can still download; another shop's orders never appear; a bad filter is 400 `VALIDATION_FAILED`; audit `export.csv_downloaded`, throttled like the other downloads. Web: Download CSV beside Print on `/Orders`, the same office-tools gate, the current filters on the link, no second upsell. Tests: `OrderCsvApiTests`, `OrderCsvPageTests`).

## 5A. Create on the web: customers, orders, payments, void and cancel (decided 1 Dec 2026, umbrella-owned)

**Decision (W1, user 1 Dec 2026):** the web must allow creating orders and recording payments. Rule: counter/offline work stays on the phone; the web can also create and record, but is online-only. Measurements stay phone-only (the web shows them read-only).

**Phone keeps:** everything — Orders → New order, Record payment, Receipt, void, cancel, offline queue. No phone UI change.

### 5A.1 Server side — honest check (code audit 1 Dec 2026)

- **No new write rules.** The API already has `POST api/customers`, `PUT api/customers/{id}`, `POST api/orders`, `PUT api/orders/{id}`, `PATCH api/orders/{id}/status`, `POST api/orders/{orderId}/payments`, `POST api/payments/{id}/void`, backed by `CustomerService`, `OrderService` and `PaymentService` — the same services sync push calls. Web forms call these through `INeedleBaseApi` (new methods `CreateCustomerAsync`, `UpdateCustomerAsync`, `CreateOrderAsync`, `RecordPaymentAsync`, `VoidPaymentAsync`, `SetEmailConsentAsync`), so phone and web follow one set of rules.
- **Ids and idempotency.** Create requests take an optional client id (`CreateOrderRequest.Id`, `RecordPaymentRequest.Id`, customer and line ids; "client ULID for offline idempotency"). The web generates it with `IdGenerator.NewId()` when the form is first shown and keeps it in a hidden field — the pattern `Expenses/Create` already uses — so a double click, a refresh or a retry after a timeout never makes a second order or payment. A new id is made only after a successful save ("Record another").
- **Entry rules.** REST forces `Lenient = false`, so the web gets the strict entry rules (amount limits, phone format, "more than what's left to pay" refused, `RecordedAtUtc` not more than 5 minutes in the future and not before 1 Jan 2020). Sync push stays lenient for data already queued on phones. Result: a web user cannot over-pay an order; a real over-payment can still arrive from two offline phones and shows as "GH₵ X overpaid" (`OrderPaymentsDto.IsOverpaid`) on web and phone.
- **Order numbers.** `Order.DisplayRef` is random and made unique per shop on the server (`EnsureUniqueDisplayRefAsync` + retry on the unique index race), so web-made and phone-made orders never clash.
- **Locks and races.** Existing locks apply unchanged because the web uses the same endpoints (for example `OrderService` locks the order against a payment being recorded at the same moment as a delete). Edits use `BaseModifiedUtc`, so a web edit against an order changed on a phone gets the existing conflict answer; the web shows "This order was changed on another device. Reload to see the latest, then try again."
- **Read-only licence.** `SubscriptionWriteGuard` refuses every non-GET call for a lapsed shop; the web hides the create buttons and shows "Your plan has ended. You can still view everything, but not add or change records. See plans" (Owner) / "Ask the shop owner to renew the plan." (others).
- **Roles.** Record and void payment: Owner/Manager only (`PaymentRules.CanManage`, same as the phone); a Tailor never sees money buttons. Create customer and create order: whatever the API allows today for each role (no role check found in `OrderService.CreateAsync` — WC3 must confirm phone parity, including which price fields a Tailor sees, before building). Cancel order: existing status rules. Delete order stays phone/API as today (only without payments); the web offers Cancel, not Delete.
- **Plan limits.** Free is phone-only (no web login), so Free's 10-customer cap never applies on the web. Paid plans: no customer/order caps; staff caps already enforced server-side; assignee list = active staff from `api/staff/names`.
- **How phones see web work.** Web-created rows are normal server rows stamped for sync, so phones get them on the next pull (customers → orders → payments phases of `SyncCursor`). No push conflict for new rows (different ids). Phone-side consequences to note in the UI docs: (1) a web order appears on phones only after their next sync (pull-to-refresh or the automatic interval); (2) an offline phone may record a payment on an order the web already settled → stored as an over-payment, visible to the owner on both; (3) if the web voids a payment that a phone shared a receipt for, the phone shows it voided after sync and the customer gets the once-only correction email if they had agreed to emails.
- **Emails.** Customer emails are queued by `CustomerEmailSaveInterceptor` on any server save, so web-made payments, status changes and voids send exactly the same automatic emails as phone-made ones (only for customers who agreed to emails, only when SMTP is configured; correction email once on void). Nothing extra to build; tests must prove it.
- **Receipts.** Text receipt via `PaymentReceiptShare` (WhatsApp link with the receipt text). PDF receipt today is made on the phone; add `GET api/payments/{id}/receipt.pdf` (Workshop+ `CanPdfReceipts`) reusing `ReceiptPdf` (A5, Noto Sans), so the web can download the same PDF.

### 5A.2 Web UI

- **New customer / Edit customer** (`/Customers/New`, `/Customers/Edit/{id}`): name, phone (live format hint; duplicate warning from `customers/phone-matches`: "{Name} already has this number. Open {Name} / Save anyway"), email, notes (Owner/Manager), "Agreed to emails" tick (records who and when via `customers/{id}/email-consent`, like the phone), WhatsApp opt-out state. After save → customer details page (C2; WC2 ships a minimal details page if C2 isn't built yet).
- **New order** (`/Orders/New`, also "New order" on the customer page and from search): (1) customer — search by name/phone, or "New customer" inline (same fields as above, saved first with its own client id); (2) garments — rows of garment type (same garment templates as the phone), quantity, price each, optional measurement profile (read-only pick of the latest per garment); "Add another garment"; total worked out live on the server-rendered page (no inline script; a small nonce'd script file only for adding rows, with a no-JS fallback "Add garment" submit button); (3) dates — due date, fitting date (date inputs, shown `dd MMM yyyy`); (4) assigned to (active staff, optional); (5) notes; (6) **Deposit taken now** (Owner/Manager only): amount + method. Save creates the order, then records the deposit with its own pre-made id; if the order saves but the deposit fails, show "Order #{ref} saved. The deposit wasn't recorded: {reason}. Record it now" with the form kept (retry uses the same id).
- **Record payment** (Order details "Record payment", Who owes me row action, customer page): amount (prefilled with what's left), method (Cash, MoMo and the other `PaymentMethod` values, same labels as the phone), date (today by default; may be earlier, not future), note. Shows "Left to pay: GH₵ X" above. Success: "Payment of GH₵ X recorded. GH₵ Y left." / "Paid in full." with "Send receipt on WhatsApp", "Download receipt (PDF)" (Workshop+) and "Record another".
- **Void payment** (Order details payments list and Payments page, Owner/Manager): confirm with reason: "Void this payment of GH₵ X? It will stay on record, marked voided, and won't count. If this customer agreed to emails, they'll get one correction email."
- **Cancel order:** existing status change gets a proper confirm: "Cancel order #{ref}? It stays on record as Cancelled. Payments already taken are not refunded automatically."
- Breakpoints: ≥ 1024 px two columns (form left, live summary right: customer, garments, total, deposit, left to pay); < 1024 px one column, summary at the bottom, sticky "Save order" button. Keyboard: full tab order, Enter on the last garment row adds a row only via the button. Errors: summary at the top linking to fields, plus messages next to fields; ProblemDetails codes from the API mapped to the same wording the phone uses (move shared validation texts into Application if the phone keeps its own copies, so wording can't drift).
- Offline: if the API can't be reached, nothing is saved and the form keeps what was typed: "Couldn't reach NeedleBase. Nothing was saved. Check your connection and try again." (online-only; no offline queue on the web).

### 5A.3 Copy (exact)

| Key | Text |
|-----|------|
| Buttons | "New order", "New customer", "Record payment", "Void payment", "Cancel order", "Save order", "Save customer", "Add another garment", "Record another" |
| Order saved | "Order #{ref} saved for {name}." (+ " Deposit of GH₵ X recorded." when taken) |
| Over balance | "That's more than the GH₵ X left to pay on this order." |
| Future date | "The payment date can't be in the future." |
| Duplicate phone | "{Name} already has this number." |
| Read-only | "Your plan has ended. You can still view everything, but not add or change records." |
| Conflict | "This order was changed on another device. Reload to see the latest, then try again." |
| Offline | "Couldn't reach NeedleBase. Nothing was saved. Check your connection and try again." |
| Phones note (help text under Save) | "Phones show this after their next sync." |

### 5A.4 Tests

- Web.Tests: each form renders per role (Tailor: no money buttons), validation messages, hidden client id reused on re-post (double submit → one order/payment), deposit-fails path, read-only hides buttons and handles 403, conflict message, offline (API down) keeps input.
- Api.Tests (mostly exist; add): web-shaped requests with client ids are idempotent (same id twice → one row, second returns the first), strict entry rules on REST vs lenient on sync, web-created order/payment/void appear in a phone pull, email outbox rows queued for web-made payment/void exactly as for sync-made ones, `receipt.pdf` gating (Starter 403) and content (GH₵, A5), other shop's ids → 404.
- Mobile.Tests: pull applies a server-created order + payment + void; over-payment display after an offline phone payment on a web-settled order.

### 5A.5 Chunks (group effort **L**)

1. **WC1 Web API client + form pattern** (S): `INeedleBaseApi` create/update/record/void methods, hidden client-id helper, ProblemDetails → field errors, read-only/role helpers. *Accept:* unit tests; double submit idempotent. **Built 2 Dec 2026** (`CreateCustomerAsync`/`UpdateCustomerAsync`/`SetEmailConsentAsync`/`CreateOrderAsync`/`RecordPaymentAsync`/`VoidPaymentAsync`; `ClientIds` (Expenses form now uses it), `ApiProblemExtensions.FieldError`/`AddToModelState` + `AppPageModel.FailForm`, `WriteAccess.BlockedMessage`).
2. **WC2 New/edit customer** (S–M): forms, phone-match warning, email consent with who/when, minimal details page if C2 not built. *Accept:* Web/Api tests; phone sees the customer after sync. **Built 2 Dec 2026** (`/Customers/New`, `/Customers/Edit/{id}`, minimal `/Customers/Details/{id}` on shared `CustomerFormModel`; live curl smoke incl. duplicate warning + save-anyway passed; API idempotency/strict rules already covered in `CustomerEndpointTests`).
3. **WC3 New order** (M–L): customer pick/inline create, garment rows, dates, assignee, notes, live summary, deposit; role parity check with the phone first. *Accept:* J8b steps 1–4; DisplayRef shown; no duplicate on refresh. **Built 2 Dec 2026** (`/Orders/New` + `order-lines.js` progressive enhancement, deposit retry on-page; parity verified — see §11 #1; live curl J8b steps 1–4 incl. refresh replay: one order, one deposit).
4. **WC4 Record payment + receipts** (M): form on order details, owes rows and customer page; WhatsApp receipt text; `api/payments/{id}/receipt.pdf` (Workshop+). *Accept:* over-balance refused with copy; email queued for an opted-in customer only. **Built 2 Dec 2026** (`/Payments/Record?orderId=` — prefilled balance, method/date/note, client-id replay-safe; success state with WhatsApp receipt via shared `PaymentReceiptShare`, `receipt.pdf` endpoint on `PaymentService.ReceiptPdfAsync` gated by `PdfReceipts` entitlement (Starter 403 `PDF_RECEIPTS_NOT_ALLOWED`), audit-logged download; entry buttons on order details, owed rows and the customer page (which lands on the customer's owing orders); live curl smoke incl. replay — one payment; receipt email parity already covered by the email-channel tests, which record via REST).
5. **WC5 Void payment + cancel order** (S): confirms, reasons, correction email check. *Accept:* voided shown struck on web and phone; one correction email. **Built 2 Dec 2026** (`/Payments/Void?paymentId=&orderId=` confirm page — plan copy, optional reason (phone parity), BaseModified stale guard, idempotent redirect; "Void payment" links on order details + Payments list; Cancel leaves the status picker and gets a tick-confirm card on order details under the usual status rules; live curl smoke: void + cancel incl. no-tick refusal and flash; correction email once already proven by `VoidViaApi_SendsOneCorrection_WithVoidedPdf_EvenWhenVoidedTwice`, voided rows already struck via `.nb-voided`).
6. **WC6 Sync and conflict hardening** (S): conflict message on edits, pull tests, over-payment display, perf check (form posts < 500 ms p95). *Accept:* Api/Mobile tests. **Built 2 Dec 2026** (conflict copy audited — customer/order edits and details already had it (WC2/pre-WC); the void page now maps STALE to the same plain wording; `WebCreatedPullTests` prove REST-created (web) customer/order/payment arrive on a sync pull, and web void/cancel/tombstone follow on the next pull; over-payment display verified on order details + record page with tests; perf measured on the dev stack (Release, local Postgres, n=20 warmed): create customer p95 19.7 ms, create order 25.0 ms, record payment 39.5 ms, void 27.9 ms, cancel 21.2 ms, through-the-web record post 34.5 ms — all far under the 500 ms budget).
7. **WC7 Docs + J8b** (S): web/api/uiux skills, information architecture ("web can create, online-only; measurements phone-only"), journey J8b on Chrome + phone. **Built 2 Dec 2026** (J8b run in headless Chrome via CDP, 24/24 checks — see [journeys.md](../needlebase-uiux/journeys.md); the run caught three real WC3 browser bugs, all fixed with regression tests: (1) `/Orders/New` rendered its form **without an antiforgery token**, so a real browser submit got the friendly 400 — earlier checks missed it because page-model tests skip antiforgery, render tests only GET, and curl smokes hand-added a token borrowed from the layout's logout form; the form now uses `asp-page="/Orders/New"`, which injects the token and (2) pins a clean post URL, so the `?handler=Mode`/`?handler=Find` query left in the address bar by the mode/find posts can't swallow the Save submit; (3) `OnPostModeAsync` removes the stale `ModelState` entry, so the customer-mode switch sticks instead of echoing the posted `pick` in the hidden field. `RenderTests` now asserts every rendered post form carries its own token and posts the mode switch end-to-end. The dev shop is keyless/Unlimited, standing in for the Workshop test key; the lapsed-key and email legs rest on the automated coverage named in journeys.md.)

*Likely files:* `Web/Services/INeedleBaseApi.cs` (+ implementation), `Web/Pages/Customers/New|Edit.cshtml(.cs)`, `Web/Pages/Orders/New.cshtml(.cs)`, `Web/Pages/Orders/Details.cshtml(.cs)` (record/void/cancel), `Web/Pages/Payments/Record.cshtml(.cs)`, `wwwroot/js/order-lines.js` (nonce'd file), `Api/Controllers/PaymentsController.cs` (receipt.pdf), tests per project.

### 5A.6 Journey J8b — Take an order at the desk

Ama (Owner, Starter→Workshop test keys) on Chrome: Orders → New order → search "0244…" finds nobody → New customer "Abena Owusu" (phone formatted, duplicate warning when retyping an existing number) → garments: Kaba and slit ×1 GH₵ 450, Shirt ×2 GH₵ 150 → due 18 Dec 2026, fitting 11 Dec 2026, assign Kofi → deposit GH₵ 300 MoMo → Save → "Order #… saved for Abena Owusu. Deposit of GH₵ 300.00 recorded." → refresh the page (no second order) → Record payment GH₵ 500 → refused "more than the GH₵ 450.00 left" → GH₵ 450 → "Paid in full." → Send receipt on WhatsApp opens wa.me with the receipt text → Download receipt (PDF) (Workshop) → void the GH₵ 450 with reason → shows voided, balance back to GH₵ 450 → phone syncs: customer, order, both payments (one voided) appear with the same numbers → Manager can record payments; Tailor sees the order but no money buttons → switch to a lapsed key: buttons hidden, direct POST refused. **Pass:** one order, one customer, numbers equal on web and phone, emails only for an opted-in test customer, 360 px layout usable.

## 6. Morning view (Dashboard delta, umbrella-owned)

The 1 Dec 2026 dashboard had active/overdue/due-in-7/fittings-in-7 counts, status counts, a Money card and a "Due next" list. The morning view replaced that. Fittings were taken off the dashboard on 7 Dec 2026 (the phone never asks for a fitting date). What the page shows now:

| Block | Who | Plan | Source |
|-------|-----|------|--------|
| "Due today" list (with status chip, assignee) | all (Tailor: own) | Starter+ | `GET api/orders?dueFrom=today&dueTo=today` |
| "Overdue" list (oldest first, 5 + "See all") | all (Tailor: own) | Starter+ | `overdue=true` |
| "Ready but not collected" (oldest ready first) | Owner/Manager | Workshop+ | status=Ready, sort by `ReadyAtUtc` (from the staff plan) or modified |
| "Top 5 owing" with link to Who owes me | Owner/Manager | Starter+ | owes API (web-owes-plan) |
| "Money in today / this week" | Owner/Manager | Starter+ | existing |

There is no "Fittings today" list and no "Fittings in 7 days" card. The production status named Fitting still appears under "By status". Morning lists are two columns from 768px. The money hero spans the page above that grid (7 Dec 2026), with New order beside the title. The Active, Overdue and Due in 7 days cards are gone. Each block has its own empty state ("Nothing due today.", "No overdue orders. Well done.", "No one owes you money right now."). One API call: `DashboardSummaryDto` carries `DueToday`, `OverdueList`, `ReadyNotCollected`, `TopOwing` (lists capped at 5).

Phone counterpart: Home already shows counts; add nothing in this plan (optional later: "Due today" card).

Chunks: **M1** DTO + service + tests (S). **M2** web layout + empty states + gating (S). **Built 7 Dec 2026.** Fittings were taken off the dashboard the same day (the phone never asks for a fitting date): no "Fittings in 7 days" card, no "Fittings today" list, and `FittingsNext7Days` / `FittingsToday` are gone from `DashboardSummaryDto`. The orders list filter `fittingFrom`/`fittingTo` stays. The calendar, job sheets and the optional date on New order stay. **Built detail:** (`DashboardSummaryDto` carries `DueToday`, `OverdueList`, `ReadyNotCollected` and `TopOwing`, each capped at 5, still one `GET api/dashboard/summary`. `FittingsNext7Days` and `FittingsToday` were removed the same day. Due today and overdue are every paid plan; a Tailor sees only orders assigned to them. Ready-but-not-collected needs `OfficeTools` (null on Starter, so an owner or manager sees the Workshop note instead of an empty list; a tailor sees no money upsell). Top owing stays on Starter for Owner/Manager, as OW6 and this section's table already shipped it; the matrix line that groups it with the full morning view is the shorthand. Ready orders sort by `DateModifiedUtc` until `ReadyAtUtc` exists. `GET api/orders` keeps `fittingFrom`/`fittingTo` for the orders list, the calendar and job sheets. A lapsed shop still sees the lists (this is a GET). Another shop's orders never appear. Tests: `DashboardApiTests` morning facts, `DashboardOwingTests`, `OrderListFilterTests` fitting dates).

## 7. Expenses extras and admin audit (umbrella-owned)

### 7.1 Expenses on the web

Already built (expenses-plan chunk 8): `/Expenses` list with month/category/order filters, totals by category, Create, Details with Void, order card, Reports Spent/Profit. Delta:
- Date range (`from`/`to`, max 24 months) in addition to month; API `ExpenseListQuery` gains `From`/`To`.
- CSV export of the current filter (Date, Category, Amount, Order, Note — note only for Owner/Manager, who already see it, Recorded by, Voided, Void reason).
- Print stylesheet; "Totals by category" table prints.
- Month-by-month category table (12 months × categories) as an expandable section — reuse the reports range API ([web-reports-plan.md](web-reports-plan.md)).
- **No web "edit expense"** (append-only stays; void and record again).

Phone keeps quick entry, list and void.

Chunks: **E1** range + CSV + print (S, needs D1). **Built 8 Dec 2026** (screen designed the same day in [web-screens.md § Expenses](../needlebase-uiux/web-screens.md#expenses-extras-designed-8-dec-2026)): `ExpenseListQuery.From`/`To` on `GET api/expenses` (≤24 months via `ReportRules.TryResolveRange`; bad range → 400 `EXPENSE_FILTER_INVALID`); `GET api/expenses.csv` (Workshop+ `OfficeTools`, Starter → 403 `EXPENSES_NOT_ALLOWED` because the plan gate runs first); `/Expenses` custom From/To, Print + Download CSV, Totals by category for print, Spent by month `<details>`. Phone unchanged.

### 7.2 Admin: what is web-only already, and gaps

| Item | Phone | Web | Plan |
|------|-------|-----|------|
| Staff invite/role/deactivate/reassign | Yes (More → Staff) | Yes | Keep both (Owner may only have a phone) |
| Licence key, plan, usage | Free upgrade only ("Go online with a licence key") | `/Settings/License` | Keep; optional later: read-only plan card on phone More |
| WhatsApp settings | Yes | Yes | Keep both |
| Email settings | — (server config; customer email opt-in per customer) | — | Nothing to add (shop-level email on/off is a later idea, not planned) |
| Activity log | **No** | Yes | Web-only by design (review task) — record as intentional |
| Export ("Save a copy") | Yes (JSON) | Yes (JSON) | CSV packs added by the features above |
| Change password, forgot/reset | Yes | Yes | Keep |
| Account deletion | Yes | Yes | Keep (Play Store requires in-app deletion) |
| Customer create/edit, orders create, payments record/void, cancel order | Yes | **No (today)** | **Web added in §5A** (W1 decided 1 Dec 2026) — online-only; phone unchanged |
| Measurements | Yes | No | Stay phone-only (taken at the cutting table; web shows them read-only) |

Gap list: none blocking. Record in `needlebase-uiux/information-architecture.md` that Activity is web-only on purpose, that the web can create customers/orders and record/void payments online-only (W1, §5A), and that measurements stay phone-only.

## 8. Shared infrastructure (build first)

**D1 — Document service** (`Application/Documents/`) — **D1 built 1 Dec 2026**: `CsvWriter` + `CsvCell`, `A4Document` (+ `DocumentColumn`, `DocumentHeader`), `DocumentFiles` (file names, content types, truncated header/message), `DocumentAudit`; `AuditActions.CsvDownloaded`/`PdfDownloaded` with Activity groups "CSV downloads"/"PDF downloads"; Api `Http/DocumentResponses` (PDF result, streamed CSV with `X-NeedleBase-Truncated` when the row count is known to exceed the cap); web `INeedleBaseApi.DownloadDocumentAsync` + `DownloadedDocument` (relative `api/...` paths only; CSV/PDF types only); `wwwroot/css/print.css` linked `media="print"` in `_Layout` with a print-only shop name + printed date header. Tests: `Application.Tests/DocumentServiceTests`, `Api.Tests/DocumentResponsesTests`, `Web.Tests/DocumentDownloadTests`. OW5, O4, R5, P5 and P6 use it. The shop name/printed date print header uses an HTML block rather than `@page` margin boxes (not reliable across browsers). Spec:
- `CsvWriter` (W4 rules, streaming to the response, row cap, injection guard) + tests.
- `A4DocumentLayout` on top of `PdfDocumentWriter`: page header (shop name, phone when `ShopPhoneOnReceipts`, document title, period), table helper with column widths, right-aligned money, repeated header rows on new pages, "Page i of N" footer, "HelmutCode Solutions · https://helmutcode.com" small line. The browser print sheet has no page margin, so the browser does not add its own address. Reuses `TrueTypeFont`/Noto subset (already embedded; covers GH₵ and Ghanaian letters).
- Web download pattern: Razor page handler `OnGetPdfAsync` / `OnGetCsvAsync` calling an API endpoint that returns `application/pdf` or `text/csv` (API generates; web streams bytes; same as `DownloadExportAsync`). File names `needlebase-{what}-{yyyy-MM-dd}.csv`.
- Print stylesheet `wwwroot/css/print.css` (`@media print`: hide sidebar/filters/buttons, black text, table borders, page-break rules, shop name + printed date header via CSS `@page` margin boxes where supported).
- Audit: `export.csv_downloaded` / `document.pdf_downloaded` (what, filter summary; throttled like `access.*_viewed`).

**D2 — Shared filter/query patterns** — **D2 built 1 Dec 2026**: `Application/Common/QueryText` (trim/length-cap), `FilterDates` (`yyyy-MM-dd` parse/format + Accra UTC half-open window); `ReportRules.TryResolveRange` / `RangeLabel` / `RangeInvalidCode` (`REPORT_RANGE_INVALID`, max 24 months, from ≤ to, not before `EarliestMonth`, not after today); web `FilterQuery` (omit blanks, page key `p`) + existing `_Pager` / `PagerModel` wired through it; Orders/Customers/Activity/Expenses/Payments list pages use the helpers. Tests: `Application.Tests/FilterQueryTests`, `Web.Tests/FilterQueryTests`. First feature consumers: OW, R2 range reports (built 7 Dec 2026), O1 order filters.

**D3 — Entitlements** — **D3 built 1 Dec 2026**: `PlanEntitlements.OfficeTools` (Workshop/Production/Unlimited) and `.ShopDisplay` (Production/Unlimited); `SubscriptionStatusDto.CanOfficeTools` / `.CanShopDisplay` filled by `LicenseService`; `OfficeToolsRules` + `PlanAccessExtensions.HasOfficeToolsAsync` / `HasShopDisplayAsync`; Api `ApiProblems.OfficeToolsNotAllowed` / `ShopDisplayNotAllowed` (`OFFICE_TOOLS_NOT_ALLOWED`, `SHOP_DISPLAY_NOT_ALLOWED`); web `UpsellModel` + `_ShowUpsell` (Owner → Licence link, Manager → ask-owner; Reports page uses it). Tests: `OfficeToolsRulesTests`, `PlanCatalogTests` flags, `UpsellPartialTests`, Api plan gating asserts the new flags. OW, O3, O4, the Workshop morning blocks (M1) and P6 consume OfficeTools / ShopDisplay. Photo caps (`MaxPhotosPerOrder` / `MaxPhotoStorageBytes`) stay for the photos step.

**Performance (W10):** new indexes as each plan lists (e.g. `Payments (BusinessId, OrderId) INCLUDE (Amount) WHERE NOT IsVoided`, `Orders (BusinessId, Status, DueDate)`, `Orders (BusinessId, CustomerId, CreatedAtUtc)`); aggregates in SQL (`GROUP BY`) never in memory; per-request caching only (no cross-request cache — numbers must be fresh after a sync); target p95 < 500 ms for a shop with 20,000 orders / 60,000 payments (seed script in Api.Tests perf category, not in CI by default).

**Tenant isolation:** every new query goes through `ApplicationDbContext` with the business filter; bulk endpoints load ids with the filter (unknown/foreign ids → "not found" per item, never touching another shop); CSV/PDF endpoints check role and plan before streaming; tests per feature include "other shop's id → 404".

## 9. Legal and privacy impact (flag only; PROPOSED wording, not applied)

- **Customer import** brings personal data (names, phones, emails) from a spreadsheet. Privacy already covers customer records entered by the workshop; add PROPOSED: "A workshop can also add customers by uploading a spreadsheet. The workshop must have collected those details fairly and may only upload customers it serves." Terms: "You are responsible for having the right to upload customer details you import."
- **CSV/PDF downloads** leave NeedleBase's control. PROPOSED Privacy line: "Owners and Managers can download lists and reports (for example a customer statement or a CSV file). Once downloaded, the workshop is responsible for keeping those files safe."
- **Reminder drafts** are sent by the workshop from its own WhatsApp or its own email app; NeedleBase sends nothing. Decided 1 Dec 2026 (W12): the email draft is offered for **any customer with an email address**, not only those who agreed to NeedleBase emails. The Privacy text currently describes the email opt-in for NeedleBase-sent emails; PROPOSED clarification (lawyer review): "Your workshop may also contact you about money owed from its own email or WhatsApp, using the details it holds. Automatic emails sent by NeedleBase (order updates, receipts and corrections) are only sent if you agreed to them." Lawyer to confirm a debt reminder from the workshop's own email needs no separate consent (Ghana Data Protection Act 2012 — legitimate interest / contract).
- **Web create forms** (§5A) record the same data as the phone (customers, orders, payments); no new kind of personal data. PROPOSED Privacy note only if wanted: "Records can be added from the NeedleBase app or the website." Customer email consent entered on the web is recorded with who and when, exactly like the phone.
- **Staff performance figures** (orders finished per person) are staff personal data. PROPOSED Privacy line under staff accounts: "The Owner and Managers can see how many orders each member of staff finished."
- Lawyer review flag for all of the above; nothing applied until the user signs off.

## Screen design before a chunk (7 Dec 2026)

Customers were designed in the UI skills on 7 Dec 2026, and only then was C1 built. Do the same for every remaining chunk that shows a screen, or that adds data a screen will show. When the user asks for that chunk, write the UI/UX into the skills first. Start the code only after that write-up is in the docs. The same request can do both, in that order. Do not start a chunk the user has not asked for.

A thorough write-up covers:

- The route, and whether it is in the sidebar.
- The title row on the shipped desktop shell: the title, the primary action, and the quiet actions.
- The filter bar. Only search grows from 768px. Other filters sit under More filters.
- Who sees it: Owner, Manager, Tailor, the plan (Starter, office tools, shop display, reports), and a read-only shop.
- What the page shows from 768px and from 1024px, and what drops below that. One column under 1024px where a page splits.
- Empty, filtered empty, error, loading, upsell, and read-only.
- The exact copy, in the feature plan and in [content-and-states.md](../needlebase-uiux/content-and-states.md).
- What stays off the page.
- Print, when the page prints, using the plain document rules in design-system.md.
- The phone: unchanged, or the exact phone screen when this chunk changes the phone.

Write it in the feature plan and in needlebase-uiux: [web-screens.md](../needlebase-uiux/web-screens.md) and/or [mobile-screens.md](../needlebase-uiux/mobile-screens.md), content-and-states.md, and design-system.md, information-architecture.md or review-checklist.md when the screen changes a shared pattern. There are no tabs. The customer pages are the pattern.

**Already written (7 Dec 2026).** The customer list, the customer page, Regulars and Import are in web-screens.md. C1–C6 built 7–8 Dec 2026 (group complete; import Privacy/Terms stay PROPOSED). Do not redesign it. If a gap shows up while reading it, fill the skills before writing code.

**Still a product sketch, not a screen design.** Write the screen before the first chunk of the group. An API-only chunk waits with it, so the fields match the page.

| Group | First chunk waits on | What exists today |
|-------|----------------------|-------------------|
| Shop display (P6) | **Built 8 Dec 2026** — Settings create/revoke + TV page | [web-screens.md § Shop display](../needlebase-uiux/web-screens.md#shop-display-designed-8-dec-2026); [web-production-plan.md](web-production-plan.md) |
| Team overview (S1–S4) | **Designed 8 Dec 2026; S1–S4 built 8 Dec 2026** (group complete; J12 not run) | [web-screens.md § Team overview](../needlebase-uiux/web-screens.md#team-overview-designed-8-dec-2026); [web-staff-plan.md](web-staff-plan.md) |
| Expenses extras (E1) | **Built 8 Dec 2026** — range + CSV + print (+ by-month details) | [web-screens.md § Expenses](../needlebase-uiux/web-screens.md#expenses-extras-designed-8-dec-2026); §7.1 |
| Order photos | The phone order screen and the web order card, before photos chunk 1 | Product decisions in [photos-plan.md](photos-plan.md) §5.5, §6 and §9 |

## 10. Phasing, effort and dependencies

| Order | Chunk group | Effort | Depends on |
|-------|-------------|--------|------------|
| 1 | **D1–D3** shared documents, filters, entitlements — **D1–D3 built 1 Dec 2026** | M | — |
| 2 | **Who owes me + statements + reminders** (OW1–OW7) — **complete (OW6 Top owing + J8 2 Dec 2026; OW7 phone owed line 2 Dec 2026)** | M | D1, D3 |
| 3 | **Create on the web** (WC1–WC7): new/edit customer, new order + deposit, record payment, void, cancel — **WC1–WC7 built 2 Dec 2026 (group complete)** | **L** | D3 (read-only/role checks exist); owes page for the "Record payment" row action; customer details page C2 is nice-to-have (WC2 ships a minimal one if C2 isn't built) |
| 4 | **Orders filters, bulk, CSV; morning view** (O1–O4, M1–M2) — **built (O4 orders CSV and M1–M2 morning view, 7 Dec 2026)** | M | D1, D3; owes API for "Top owing" |
| 5 | **Reports range, charts, accountant pack** (R1–R6) — **built 7 Dec 2026** | L | D1 |
| 6 | **Production calendar, workload, job sheets** (P1–P5) — **built 7 Dec 2026**; shop display P6 built 8 Dec 2026 | M (+M) | Done |
| 7 | **Customers: details, regulars, import** (C1–C6). **Built 7–8 Dec 2026** (group complete; J11 run; import Privacy/Terms still PROPOSED) | L | D1; owes API (lifetime/balance); WC2 customer form |
| 8 | **Staff overview** (S1–S4). Screen designed 8 Dec 2026; **S1–S4 built 8 Dec 2026** (group complete; J12 not run) | M | Done |
| 9 | **Expenses extras** (E1). **Built 8 Dec 2026** (range + CSV + print + Spent by month) | S | Done |
| 9b | **Shop display** (P6). **Built 8 Dec 2026** | M | [web-screens.md § Shop display](../needlebase-uiux/web-screens.md#shop-display-designed-8-dec-2026) |
| 10 | Docs, journeys J8–J12 (+ J8b), legal (after sign-off) | S | each group |

Each group is independently shippable and gets its own journey before being called done.

**Gates per group:** clean `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (only the known XA0033), all 5 test projects green, browser journey on Chrome desktop + a 360 px phone-width window, print preview checked, Ralph Balanced pass if the user still runs it. Then update statuses here, in [SKILL.md](SKILL.md), [phases.md](../needlebase-phases/phases.md) and the web/api skills.

**Journeys** (add to [journeys.md](../needlebase-uiux/journeys.md); detailed steps in each feature doc): J8 Chase money (owes → reminder → statement), **J8b Take an order at the desk** (web new customer → new order with deposit → record balance → void a mistake → phone sees it after sync; §5A), J9 Accountant pack, J10 Plan next week (calendar → bulk assign → job sheets), J11 Switch to NeedleBase (import customers), J12 Staff review.

## 11. Decisions (all taken 1 Dec 2026) and what to verify before building

**Decided by the user, 1 Dec 2026** (four explicit choices, then "go with your recommendations" for the rest):
1. **Web can create and record** (W1): new/edit customer, new order with deposit, record and void payments, cancel orders — online-only, same API rules as phone sync; measurements stay phone-only (§5A, WC1–WC7, right after Owes). **Built 2 Dec 2026.**
2. **Web create forms on every paid plan, including Starter** (W14).
3. **Customer import on every paid plan, including Starter** (W11).
4. **Email reminder drafts for any customer with an email address** (W12), owner-sent only; NeedleBase's automatic emails (status, receipt, correction) keep the opt-in.
5. **"Regular" = 3+ orders in 12 months; "Not seen lately" 90/180/365 days** (W13).
6. **`OfficeTools` plan flag** on Workshop, Production and Unlimited (W5). Starter keeps viewing everything, the web create forms, customer import, Who owes me with reminder drafts and the production board basics; printable/exportable layouts and the other office extras need `OfficeTools`.
7. **`ShopDisplay` plan flag** on Production (and Unlimited) only; shop display built last (P6).
8. **A4 PDFs** for statements and reports; receipts stay A5 (W2).
9. **"Finished at" on orders** (`ReadyAtUtc`, `CollectedAtUtc`, `ReadyByUserId`), filled from the activity log (W15, staff S1).
10. **English only for now**, Twi later (W16).
11. Every feature-doc question per its recommendation — see §10/§9 "Decisions" in [owes](web-owes-plan.md), [reports](web-reports-plan.md), [production](web-production-plan.md), [customers](web-customers-plan.md), [staff](web-staff-plan.md).

**Still to verify before building** (not decisions — checks):
1. **Role check on web order creation matches the phone** — **Verified 2 Dec 2026 (WC3):** `OrdersController` is `RequireStaff` and `OrderService.CreateAsync` has no role gate; the phone's create flow asks every role for garment prices (`CreateOrderViewModel`), so the web form does the same for Owner/Manager/Tailor. Only the deposit stays Owner/Manager (`PaymentRules.CanManage`), like every payment.
2. **Lawyer review** of the PROPOSED Privacy wording in §9 (owner-sent email reminders without opt-in; spreadsheet import; downloads; staff figures; "records can be added from the website"). Nothing applied until the user signs off.
3. **Excel reader** (customers C4): **Settled 8 Dec 2026.** No new package. A small first-sheet reader (shared strings, inline strings, cached values; formulas are not run). CSV and `.xlsx` only. See [web-customers-plan.md](web-customers-plan.md) Import rules.
4. **Backfill coverage**: **Measured 8 Dec 2026 on local `NeedleBase`** (see [web-staff-plan.md §5A](web-staff-plan.md)): ~2,327 of 3,450 Ready/Collected orders have a Ready audit; first Ready event 22 Oct 2026. Re-check the production copy the same way before release.
5. **PlanCatalog change set**: `OfficeTools` and `ShopDisplay` added in D3 (1 Dec 2026). Still to add with photos: `MaxPhotosPerOrder`/`MaxPhotoStorageBytes` replacing `ExtraPhotoStorage` ([photos-plan.md](photos-plan.md)) without changing published prices; the landing page wording for Workshop/Production only after features ship and the user signs off.
6. No external service prices apply to the web extras (no new hosting or storage vendor; R2 prices are a photos-plan check only). Confirm the shop display's polling stays within the current API rate limits.
