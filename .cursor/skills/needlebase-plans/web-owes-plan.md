# Who owes me, reminders and customer statements — web plan

**Status: plan written 1 Dec 2026; all decisions taken 1 Dec 2026 (§10); OW1 built 1 Dec 2026 (API + service + `OwedIndexes`); OW2 built 1 Dec 2026 (`/Money/Owed` page); OW3 built 2 Dec 2026 (reminders); OW4 built 2 Dec 2026 (customer statement: `CustomerStatement` builder + `GET api/customers/{id}/statement` + `/Customers/Statement/{id}` screen/print page); OW5 built 2 Dec 2026 (statement A4 PDF + owed CSV via D1); OW6 built 2 Dec 2026 (dashboard Top owing feed + uiux docs + J8 browser check); OW7 built 2 Dec 2026 (phone Customer detail "Owes GH₵ X across N orders" line, offline from SQLite — the Who owes me group OW1–OW7 is complete). First web extra (after the shared pieces D1–D3), followed by the web create forms ([web-plan.md §5A](web-plan.md)).** Part of [web-plan.md](web-plan.md) (principles, gating, shared document service D1).

Why: getting paid is the biggest pain for most workshop owners. Balances already exist per order (phone and web), but nothing shows "everyone who owes me, oldest first" or produces a statement a customer can be sent. All the data exists; this is mostly a grouped query and good screens.

## 1. Scope

**In:** `/Money/Owed` page (Owner/Manager) listing customers with a balance, oldest debt first, with filters; expand a customer to see their owing orders; one-click reminder drafts (WhatsApp link with text; email `mailto:` draft for any customer with an email address — decided 1 Dec 2026); a "Record payment" action on each owing order once web payment recording ships (WC4, [web-plan.md §5A](web-plan.md)); printable and PDF **customer statement** (all orders and payments for one customer over a period, voided payments shown correctly); CSV export of the owed list; "Top 5 owing" feed for the morning view ([web-plan.md §6](web-plan.md)).

**Out:** automatic reminders or scheduled chasing (reminders are always owner-sent drafts); SMS; interest/late fees; partial write-offs ("forgive balance" — later idea, needs a money rule); payment links (MoMo); statements on the phone (phone keeps per-order balances and receipts).

**Phone counterpart (simple):** unchanged order balances and receipts. Built (chunk OW7, 2 Dec 2026): on phone Customer detail, a "Owes GH₵ X across N orders" line using the same calculation (offline from SQLite; hidden when nothing is owed).

## 2. Rules

- **Balance** per order = `TotalAmount` − sum of non-voided payments (same as `PaymentLocalService`/`PaymentService`). Cancelled orders: excluded from "owed" (a cancelled order owes nothing), but money recorded on them shows on statements ("Order cancelled · GH₵ X recorded", existing `BalanceLine`). Overpaid orders (balance < 0): excluded from owed totals; listed in a separate small section "Paid more than the order total" so the owner can sort it out.
- **Age** of a debt = days since the order's `DueDate` if set and in the past, else since `CreatedAtUtc` (Accra dates). Buckets: "Not due yet", "1–30 days", "31–60 days", "61–90 days", "Over 90 days". Customer age = oldest owing order.
- **Collected but unpaid** is the most important case (garment gone, money not in) → flag "Collected, not paid" chip; default sort puts these first within the same age.
- Customer total owed = sum of positive order balances (not netted against another order's overpayment — keep it simple and visible).

## 3. Data and API

- `Application/Money/OwedQuery` + `Infrastructure/Money/OwedService` (or Application service next to `PaymentService`, matching the expenses pattern):
  - One SQL query: orders (not cancelled) LEFT JOIN payments aggregate (non-voided) → balance > 0, grouped by customer with `SUM(balance)`, `COUNT`, `MIN(age date)`, `BOOL_OR(Status = Collected)`; paged.
  - Index: `Payments (BusinessId, OrderId) INCLUDE (Amount) WHERE NOT "IsVoided"` (new, migration `OwedIndexes`); `Orders (BusinessId, Status, CustomerId)`.
- Endpoints (`MoneyController`, `[Authorize(Policy = "RequireStaff")]`, `PaymentRules.CanManage` → `MONEY_FORBIDDEN` 403 for Tailors):
  - `GET api/money/owed?age=&minAmount=&maxAmount=&customer=&status=&collectedOnly=&sort=&page=&pageSize=` → `OwedListResponse(Items: OwedCustomerDto[], TotalOwed, CustomerCount, OrderCount, ByAge: AgeBucketDto[])`.
  - `OwedCustomerDto(CustomerId, Name, Phone, PhoneDisplay, Email?, EmailOptedIn, WhatsAppOptedIn?, TotalOwed, OrderCount, OldestAgeDays, AgeBucket, HasCollectedUnpaid, LastPaymentDate?, Orders: OwedOrderDto[] (≤ 10, rest via customer page))`.
  - `GET api/money/owed.csv` (Workshop+, `OFFICE_TOOLS_NOT_ALLOWED`): one row per owing **order**: Customer, Phone, Order, Status, Created, Due, Total, Paid, Balance, Days, Collected.
  - `GET api/customers/{id}/statement?from=&to=` → `CustomerStatementDto` (opening balance before `from`, lines in date order: order taken (+total), payment (−amount), voided payment (shown, struck, not counted), order cancelled (order total removed), closing balance, per-order summary). `GET …/statement.pdf` (Workshop+). Default period: all time; options: last 3 months, last 12 months, custom.
  - `GET api/money/owed/top?take=5` for the dashboard (or folded into `DashboardSummaryDto.TopOwing`).
- Read-only shops: all GETs allowed (W8). Audit: `access.owed_viewed` (throttled 1 h), `document.statement_downloaded`.

## 4. Reminder drafts (no automatic sending)

### 4.1 WhatsApp
Link built with existing `WhatsAppLinks.Url(phone, text)` (wa.me). Text (English, editable in WhatsApp before sending):
> "Hello {FirstName}, this is {Shop}. A friendly reminder that GH₵ {total} is still to be paid for order #{ref}{, due dd MMM yyyy}. You can pay by cash or MoMo when you come in. Thank you."

Several orders: "…GH₵ {total} is still to be paid for {n} orders (#{ref1}, #{ref2}…)…". First name via `PersonName.FirstName`. Shop phone not needed (it comes from the shop's WhatsApp). Landline numbers (`IsGhanaLandline`) → no WhatsApp button, show "Call {PhoneDisplay}".

### 4.2 Email (`mailto:`)
**Decided 1 Dec 2026:** shown for **any customer with an email address** — not limited to customers who agreed to emails — because the owner sends it herself. Opens the owner's own email app with subject "{Shop}: payment reminder for order #{ref}" and the same text plus "If you have already paid, please ignore this message." A "Copy text" button sits next to it for owners who use webmail (copies subject and body; small nonce'd script file, falls back to a selectable text box). **NeedleBase sends nothing** — no server email, no queue, no tracking. This is different from the automatic emails NeedleBase sends (status updates, payment receipts, correction email on void): those still go only to customers who agreed to emails, unchanged. `EmailOptedIn` stays in the DTO only to show "Agreed to NeedleBase emails" / "Not agreed to NeedleBase emails" as information next to the button.

### 4.3 Recording that a reminder was opened
`POST api/money/reminders` (customerId, channel) → audit `money.reminder_opened` and `LastReminderAt` shown in the list ("Reminded 3 days ago") so the owner doesn't nag twice. Stored as audit events only (no new table); list reads the latest per customer (index on audit `(BusinessId, CustomerId, OccurredAtUtc)` exists).

### 4.4 Consent
WhatsApp tap-to-send is the shop messaging its own customer from its own phone/WhatsApp, as today on Order detail; no extra consent gate, but if the customer has explicitly **opted out** of WhatsApp notices (`WhatsAppConsent` false), show the button greyed with "This customer asked not to get WhatsApp messages." and offer "Call" instead. Email reminder drafts: no opt-in gate (owner-sent, decided 1 Dec 2026); the automatic NeedleBase emails keep their opt-in. PROPOSED Privacy clarification and lawyer flag: see [web-plan.md §9](web-plan.md).

## 5. Web UI

**`/Money/Owed`** (sidebar "Who owes me" under Payments, Owner/Manager):
- Header tiles: "Owed to you GH₵ 12,450.00" · "38 customers · 52 orders" · age bar (CSS stacked bar with text labels, not colour-only).
- Filters (query string): Age (bucket select), Amount ("At least GH₵"), Customer search, Order status (any/active/ready/collected), "Collected, not paid only", Sort (oldest first [default], biggest first, name).
- Table (≥ 768 px): Customer (name + phone) · Owes · Orders · Oldest · Last payment · Reminded · Actions (WhatsApp, Email, Statement, Record payment). Row expands (`<details>`, no JS) to owing orders: #ref · status chip · due · total · paid · balance · link to order.
- < 768 px: cards with the same data; actions as full-width buttons.
- Overpaid section (collapsed): "Paid more than the order total (3)".
- Buttons: "Download CSV" and "Print" (both Workshop+ `OfficeTools`, decided 1 Dec 2026).
- States: loading (server-rendered, no spinner), empty "No one owes you money right now.", filtered empty "No customers match these filters. Clear filters", error (existing `_PageState`), Starter (statement, CSV and Print show "Comes with Workshop" upsell; list, WhatsApp **and email** reminder drafts and Record payment work — decided 1 Dec 2026), Tailor (no nav link; direct URL → access-denied page).

**`/Customers/Statement/{id}`** (also linked from the customer details page, [web-customers-plan.md](web-customers-plan.md)):
- Period picker ("All time", "Last 3 months", "Last 12 months", "Custom" from/to).
- Screen and print layout identical: shop name, phone (plan setting), "Statement for {Customer full name}", phone, period, printed date; table Date · Details · Charges · Payments · Balance; voided payment lines in grey with "Voided — not counted"; closing balance in bold ("Balance owed GH₵ X" / "Nothing owed" / "Paid GH₵ X more than ordered"); per-order summary; footer "Thank you — {shop}".
- "Download PDF" (Workshop+): A4 via D1; file `statement-{customer-first-name}-{yyyy-MM-dd}.pdf`. Never shows private payment notes or void reasons.

**Accessibility:** table headers with `scope`, money right-aligned with tabular figures, age conveyed in text, action links named ("Send WhatsApp reminder to Efua Mensah"), focus order filters → table, print colour-independent.

## 6. Copy (exact)

| Key | Text |
|-----|------|
| Nav / title | "Who owes me" · subtitle "Customers with money still to pay, oldest first." |
| Total | "Owed to you {GH₵ X}" · "{n} customers · {m} orders" |
| Age buckets | "Not due yet", "1–30 days", "31–60 days", "61–90 days", "Over 90 days" |
| Chip | "Collected, not paid" |
| Reminded | "Reminded today" / "Reminded {n} days ago" / "Not reminded yet" |
| Buttons | "WhatsApp reminder", "Email reminder", "Statement", "Download CSV", "Print" |
| Opt-out | "This customer asked not to get WhatsApp messages." |
| No email | "No email saved" (the Email reminder button is hidden) |
| Email info | "Agreed to NeedleBase emails" / "Not agreed to NeedleBase emails — this reminder comes from your own email" |
| Copy | "Copy text" · copied "Reminder copied. Paste it into your email." |
| Record payment | "Record payment" (Owner/Manager; opens the web payment form, WC4) |
| Empty | "No one owes you money right now." |
| Overpaid | "Paid more than the order total ({n})" |
| Statement title | "Statement for {name}" · "Period: {dd MMM yyyy} to {dd MMM yyyy}" · "Printed {dd MMM yyyy}" |
| Statement lines | "Order #{ref} taken", "Payment ({method})", "Payment voided — not counted", "Order #{ref} cancelled" |
| Statement closing | "Balance owed {GH₵ X}" / "Nothing owed" / "Paid {GH₵ X} more than ordered" |
| Upsell (Owner) | "Statements, printing and CSV downloads come with the Workshop plan. See plans" |
| Forbidden | "Only the shop owner or a manager can see money owed." |

## 7. Tests

| Project | Tests |
|---------|-------|
| Application.Tests | balance/age/bucket maths (due vs created, Accra midnight edges), cancelled excluded, overpaid separated, collected-unpaid flag; reminder text (first name, one/many orders, due date optional); statement builder (opening balance, voided shown not counted, cancelled order, overpaid closing); CSV writer usage (BOM, injection guard) |
| Api.Tests | owed list paging/filters/sort; totals equal sum of order balances; Tailor 403; other shop 404 on statement; Starter CSV/PDF 403 `OFFICE_TOOLS_NOT_ALLOWED`, list 200; read-only GET 200; reminder audit + latest per customer; statement PDF text via `PdfText` (GH₵, voided line); perf seed (20k orders) under 500 ms (perf category) |
| Web.Tests | page render owner/manager, tailor denied, Starter upsell, empty/filter-empty, mailto shown whenever an email is saved (no opt-in needed) and hidden without one, automatic emails still opt-in only (no outbox row for a non-opted-in customer after a web payment), WhatsApp greyed on opt-out, landline → Call, statement print layout, PDF/CSV handlers stream bytes |

## 8. Chunks

1. **OW1 API + service + index migration** (M) — **built 1 Dec 2026**: owed query (`Application/Owed`), DTOs (`Contracts/Owed`), `MoneyController`, rules, audit `access.owed_viewed`, migration `OwedIndexes`, Application + Api tests. *Accept met:* totals match `GET api/orders/{id}/payments` for seeded shops.
2. **OW2 Web page** (M) — **built 1 Dec 2026**: `/Money/Owed` (`Pages/Owed`, route kept under Money), filters, expand rows, empty/filtered/upsell/Tailor states, nav "Who owes me", Print via `print.css` + `nb-no-print`, Web tests. Reminders / Record payment / Statement / CSV stay OW3–OW5. *Accept met:* Web tests (role, empty, filters, Starter upsell, nav).
3. **OW3 Reminders** (S) — **built 2 Dec 2026**: `OwedReminder` text/subject/body builders, `POST api/money/reminders` → throttled `money.reminder_opened` audit (CustomerId set; `AuditEntry` gained CustomerId/OrderId), list carries reminder text + `LastReminderAt`/"Reminded" label (AuditEvents + Businesses on `IApplicationDbContext`); web expanded row: WhatsApp reminder (wa.me), Email reminder (mailto:, any saved email), Copy text with selectable-text fallback, opt-out/landline → Call, agreed/not-agreed info line; clicks logged by a site.js keepalive beacon (links work without JS). *Accept:* Application/Api/Web tests green. Real-browser check done 2 Dec 2026 (headless Chrome against local Api+Web): wa.me and mailto hrefs built correctly on `/Money/Owed`, Copy click showed "Reminder copied" and the beacon recorded it - after reload the row showed "Reminded today". The final handoff inside WhatsApp/the mail app (pressing Send) is the owner's, by design.
4. **OW4 Statement** (M): statement builder + API + screen/print page. *Accept:* matches hand-worked example with a voided payment and a cancelled order. **Built 2 Dec 2026** — builder `NeedleBase.Application/Owed/CustomerStatement.cs` (order taken +total, payment −amount, voided shown struck and never counted, cancelled order adds then removes its total at `DateModifiedUtc`; Accra-day period bounds; per-order summary); `OwedService.StatementAsync` (Owner/Manager → `MONEY_FORBIDDEN`; plan → `RecordError.OfficeToolsNotAllowed` / `OFFICE_TOOLS_NOT_ALLOWED`; other shop's customer → 404; shop phone only with `ShopPhoneOnReceipts`); `GET api/customers/{customerId}/statement?from=&to=`; `/Customers/Statement/{id}` page (period presets + custom dates, one screen/print layout, linked from each customer row on `/Money/Owed` when `CanOfficeTools`; Starter sees `_ShowUpsell`). Tests: builder maths + Api (hand-worked totals/periods, Starter 403, Tailor 403, other-shop 404, lapsed Workshop 200) + Web (model/render/upsell).
5. **OW5 PDF + CSV** (S, needs D1): statement PDF, owed CSV. *Accept:* PDF text test; CSV opens in Excel/LibreOffice with GH₵ intact. **Built 2 Dec 2026** — `StatementPdf` renders the OW4 DTO on D1 `A4Document` (voided lines marked by the words, not colour; file `statement-{first-name}-{yyyy-MM-dd}.pdf`); `GET api/customers/{id}/statement.pdf` + `GET api/money/owed.csv` (one row per owing order; same filters as the list via the extracted `OwedService.GroupedOwingAsync`; both Owner/Manager + `OFFICE_TOOLS_NOT_ALLOWED`); downloads audit-logged via D1 `DocumentAudit` (`document.pdf_downloaded` / `export.csv_downloaded` — the generic D1 actions stand in for §3's `document.statement_downloaded`); web "Download PDF" on the statement page and "Download CSV" on `/Money/Owed` stream through `DownloadDocumentAsync` and bounce back to the page on a gate failure. Tests: PDF text (GH₵, voided line, Ghanaian letters, file name) + Api (PDF/CSV content, BOM/header, filters, Starter/Tailor 403, audit row) + Web (handlers stream bytes, Tailor 403, links render).
6. **OW6 Dashboard feed + docs + J8** (S): Top 5 owing, uiux docs, journey J8 on Chrome. **Built 2 Dec 2026** — `GET api/money/owed/top?take=5` (`OwedService.TopOwingAsync`: the owed list's first customers, oldest first, no plan gate, Owner/Manager; separate endpoint rather than folding into `DashboardSummaryDto`, so the shared DTO is untouched); dashboard "Top owing" card (rows open Who owes me filtered to the customer; best-effort — a failed feed hides the card, never the page). uiux docs: web-screens.md + journeys.md J8 marked built. **J8 run 2 Dec 2026** (headless Chrome, local Api+Web, seeded GH₵ 1,600 owing incl. a voided payment and a collected-unpaid order): all 14 checks pass — Top owing card, See all, collected-only filter, statement voided/closing, PDF (%PDF) and CSV (header + rows) downloads. Record payment leg waits for WC4; Starter/Tailor legs covered by tests.
7. **OW7 Phone customer line** (S): "Owes GH₵ X across N orders" on phone Customer detail (offline). **Built 2 Dec 2026** (`IOrderLocalService.GetOwedForCustomerAsync` + `CustomerDetailViewModel.OwedText`).

*Likely files:* `Application/Money/*`, `Api/Controllers/MoneyController.cs`, `Infrastructure/Persistence/Migrations/*_OwedIndexes.cs`, `Web/Pages/Money/Owed.cshtml(.cs)`, `Web/Pages/Customers/Statement.cshtml(.cs)`, `Web/Services/INeedleBaseApi.cs`, `Web/Pages/Shared/_NavLinks.cshtml`, `wwwroot/css/print.css`, tests per project.

## 9. Journey J8 — Chase money

Ama (Owner, Workshop) on Chrome desktop: Dashboard "Top owing" → See all → Who owes me shows total and age bar → filter "Collected, not paid" → expand Efua's row (2 orders) → WhatsApp reminder opens wa.me with the text and first name → back, "Reminded today" shows → Email reminder for a customer who has an email but never agreed to NeedleBase emails opens her mail app (and no NeedleBase email is queued) → "Record payment" on one order records GH₵ 100 (after WC4) and the owed total drops → Statement → All time → voided payment shown grey, not counted, closing balance matches the list → Download PDF opens with GH₵ → Download CSV opens in a spreadsheet. Switch to a Starter test key: list, WhatsApp and email reminder drafts and Record payment still work; Statement, PDF, CSV and Print show the upsell. Tailor login: no nav link, direct URL refused. **Pass:** numbers match order pages, no private note or void reason anywhere, print preview clean, 360 px layout usable.

## 10. Decisions (all taken 1 Dec 2026)

- Email reminder drafts for any customer with an email address (not limited to opt-in), on Starter too; owner-sent only; NeedleBase's automatic emails keep the opt-in.
- Age from the due date when set, else from the order date.
- Overpaid orders in a separate section, not netted.
- Statement default period "All time", with quick 3- and 12-month choices; A4 PDF (receipts stay A5).
- Reminder wording as in §4 (friendly and short), English only for now (Twi later).
- Statements, CSV and Print need `OfficeTools` (Workshop+); the list, reminders and Record payment are on every paid plan.
