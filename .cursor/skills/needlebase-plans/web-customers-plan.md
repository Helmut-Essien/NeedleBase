# Customers on the web: history, lifetime spend, regulars, lapsed customers and spreadsheet import

**Status: plan written 1 Dec 2026; all decisions taken 1 Dec 2026 (§10; the web can create customers — [web-plan.md §5A](web-plan.md) WC2, forms built 2 Dec 2026). Screen design for the list, the customer page, Regulars and Import written 7 Dec 2026 in [web-screens.md § Customers](../needlebase-uiux/web-screens.md#customers-designed-7-dec-2026) (no tabs; same title row and filter bar as Orders). C1–C6 built (C6 docs, legal flag and J11 on 8 Dec 2026). They follow that screen design. Do not redesign it. If a gap shows up, fill the skills before writing code.** Part of [web-plan.md](web-plan.md). Customer group complete. Do not start staff or expenses extras until the user asks.

Why: the web Customers page is a searchable list only — there is **no customer details page on the web**. Owners want to see a customer's whole history, who their regulars are, who hasn't been back, and — when a shop switches to NeedleBase — to bring in the customers they already keep in a notebook or spreadsheet without typing each one on a phone.

## 1. Scope

**Phone keeps (simple):** search, call, WhatsApp, customer detail with measurements and orders, add/edit customer, add measurements. No change. (The "Owes GH₵ X across N orders" line from web-owes-plan OW7 is built, 2 Dec 2026.)

**Web adds:**
- **Customer details page** `/Customers/Details/{id}` (Starter+): name, phone (`FormatPhone`), email (Owner/Manager), notes (Owner/Manager), WhatsApp and email consent state (changed through Edit customer, WC2, which records who and when like the phone), buttons "New order", "Record payment" (Owner/Manager) and "Edit customer" from the web create forms (WC2–WC4), first order date, last visit (latest order or payment), lifetime spend (non-voided payments, Owner/Manager), number of orders, current balance with link to the statement, orders table (newest first, status, due, total, balance), payments table (Owner/Manager), measurements summary (latest profile per garment; read-only — measurements stay phone-only). If WC2 shipped a minimal details page first, C2 replaces it.
- **Customer list upgrades** (Starter+): columns Last visit · Orders · Owes (Owner/Manager); sort by name / last visit / lifetime spend (Workshop+) / owes; filters "Owes money", "Has an active order".
- **Regulars and lapsed customers** (`/Customers/Insights`, Workshop+ `OfficeTools`, Owner/Manager): "Regulars" (**decided 1 Dec 2026:** 3 or more orders in the last 12 months, sorted by spend; also a "Regular" tag next to the name in the list and on the details page, Starter+), "Not seen lately" (**decided:** choices 90, 180 and 365 days, default 90; last visit before then, at least one past order), each with a WhatsApp "We miss you" draft (opt-out respected) and CSV export.
- **Spreadsheet import** `/Customers/Import` (**every paid plan including Starter — decided 1 Dec 2026**, Owner/Manager): upload CSV/XLSX → map columns → preview with validation and duplicate check → confirm → result with undo.

**Out:** importing orders, payments or measurements (too error-prone for a first version — Q3); merging duplicate customers (later); a separate web customer create/edit form here (it is built in [web-plan.md §5A](web-plan.md) WC2 — single customers there, bulk via this import); marketing campaigns or bulk messaging (never automatic).

## 2. Data and API

- `GET api/customers` gains `sort` (`name|lastVisit|spend|owes`), `owes=true`, `activeOrder=true`; list item DTO gains `LastVisitDate?`, `OrderCount`, `Owes?` (Owner/Manager only; null for Tailor). Computed with grouped subqueries (orders per customer, payments per customer); indexes `Orders (BusinessId, CustomerId, CreatedAtUtc)`, `Payments (BusinessId, CustomerId, RecordedAtUtc)`.
- `GET api/customers/{id}/summary` → `CustomerSummaryDto` (first order, last visit, lifetime spend, order count, balance, orders page 1, payments page 1, latest measurements per garment: garment and date). Money fields are null for a Tailor, and the payments list is empty. The customer list and this summary stay visible to every role. The phone and the current web already show every customer; there is no assignee filter on customers, so C1 does not hide a customer a tailor can already open. "Customer since" on the page is when the customer was added, not the first order date.
- `GET api/customers/insights?kind=regulars|lapsed&days=&page=` (Workshop+, Owner/Manager) + `.csv`.

### Insights rules (filled 8 Dec 2026, before the C3 code)

The 7 Dec screen stays as written. These are the gaps that screen left open.

- A regular has 3 or more orders that are not cancelled, created in the last 12 Accra months. The window starts at the start of the Accra day 12 months ago (`BusinessTime.StartOfDayUtc(today.AddMonths(-12))`). An order at that instant counts. The list is sorted by lifetime spend (payments that were not voided) descending, then by name. The Orders column is that 12-month count, not every order they have ever had.
- Not seen lately: the last visit is strictly before the start of the Accra day N days ago. A visit on that day means they have been back. Last visit is the same moment as the customer list: the later of any order's created time (a cancelled order still counts as a visit) and any payment that was not voided. They also need at least one order that is not cancelled. The Orders column is how many of their orders are not cancelled, over the whole time they have been a customer. Sorted by the oldest last visit, then name. N is 90, 180 or 365. A missing N is 90. Any other N is 400 on the API. The page treats a bad N as 90 and does not send it.
- The page is `/Customers/Insights`. `kind=regulars` is the default. Two links, not tabs: Regulars, and Not seen lately. Not seen lately has one field and an Apply button, so it works with no script. Download CSV sits beside the title when there are rows. "Back to customers" matches the customer page. It is not a sidebar item.
- CSV columns: Name, Phone, Orders, Spent, Last visit. Spent is `0.00` with no cedi sign. Last visit is `yyyy-MM-dd`. The file is the whole list, not one page, capped at `CsvWriter.DefaultMaxRows`, with `X-NeedleBase-Truncated` when it stops early. The file has no WhatsApp link. The name is `needlebase-regulars-yyyy-MM-dd.csv` or `needlebase-not-seen-lately-yyyy-MM-dd.csv`. The download is audited as `export.csv_downloaded`.
- The WhatsApp "We miss you" link is only there when the customer has agreed (`WhatsAppConsent.OptedIn` is true). No row, or not agreed, is an empty cell. The web builds the wa.me link from the shared sentence. With no first name it starts "Hello, this is {Shop}." The shop name is the signed-in business name, or "NeedleBase".
- The word Regular is plain text beside the name on the web list and on the customer page. Every role sees it, on every paid plan including Starter. It is not a status chip, and it is not on the phone. A tailor does not see the Regulars link or this page. The page says "Only the owner or a manager can see regulars." (`INSIGHTS_FORBIDDEN`). That check comes before the plan, so a tailor is not shown the Workshop note. Starter, and any plan without office tools, stays `OFFICE_TOOLS_NOT_ALLOWED` and the page shows the usual Workshop note. A read-only shop can still open the list and download the CSV.
- The Regulars link sits beside the Customers title only for an owner or a manager, and only when the plan has office tools.
- **Import** (Owner/Manager, every paid plan including Starter — decided, blocked when read-only):
  - `POST api/customers/imports` (multipart, ≤ 2 MB, ≤ 5,000 rows; CSV UTF-8/UTF-16/Windows-1252 auto-detect; XLSX first sheet via a small reader — Q4) → `ImportPreviewDto(ImportId, Columns, SuggestedMapping, Rows (first 50), Stats)`; file kept server-side for 24 h (`CustomerImports` table: Id, BusinessId, CreatedBy, CreatedAt, FileName, RowCount, Status `Previewed|Committed|Undone|Expired`, MappingJson, ResultJson; raw rows in a `bytea`/JSON column, deleted after commit + 7 days).
  - `POST api/customers/imports/{id}/validate` (mapping) → per-row result: `New`, `Duplicate (same phone as {existing name})`, `Duplicate in file (row 12)`, `Invalid: phone`, `Invalid: name missing`, `Too long: notes`.
  - `POST api/customers/imports/{id}/commit` (choice for duplicates: skip [default] or update empty fields only) → creates customers with the same rules as `Customer.Create` (name required, `PhoneNumbers.Normalize` / `PhoneNumbers.Check`, `EmailAddresses`, field limits), in batches of 200 inside **one** transaction for the whole commit (a failure adds nobody). Idempotent (commit twice → same result, no extra rows; import row number recorded per created customer in `ResultJson`).
  - `POST api/customers/imports/{id}/undo` within 7 days → deletes customers created by this import **that have no orders, measurements or payments yet** (existing `HasOrders` rule), reports how many were kept.
  - Consent: imported customers get **no** WhatsApp or email opt-in (consent must be recorded by staff with who/when — Privacy promise). Column "Email" is imported as data only.
  - Sync: imported customers reach phones through normal pull (server-created rows are sync-stamped like API-created ones). Large import → phones pull in pages (existing).
  - Template: `GET api/customers/imports/template.csv` with headers `Name,Phone,Email,Notes` and two example rows.
  - Audit: `customer.imported` (count, file name, user), `customer.import_undone` (entity.verb; same Customers activity group).
  - Free limits do not apply (Free has no web); paid plans have unlimited customers (PlanCatalog), so no cap beyond the 5,000-row file limit.

### Import rules (filled 8 Dec 2026, before the C4 code)

The 7 Dec import screen stays as written. These are the gaps that screen left open. C4 is the API only. The wizard page is C5.

- **No new package.** Excel is a small first-sheet reader (`System.IO.Compression` + XML): shared strings, inline strings, and the cached value of a number or formula. Formulas are not run. A zip that inflates past 8 MB is rejected. A corrupt file or an old `.xls` file gets "Choose a CSV or Excel (.xlsx) file." Decision 4's library is not used; a library would be the risk that decision said to avoid. This closes web-plan "Still to verify" item 3.
- **Text.** A file that starts with a zip header is Excel. Otherwise a BOM selects UTF-8 or UTF-16. Otherwise strict UTF-8, and only invalid UTF-8 is read as Windows-1252 (a private map, not a package). ɛ and ɔ are not in Windows-1252; they survive when the file is UTF-8, with or without a BOM. Extensions `.csv` and `.xlsx` only.
- **Size.** One sentence for a file over 2 MB (the file bytes, not the header) and for more than 5,000 data rows: "The file is too big. Split it into files of up to 5,000 customers." Blank rows are skipped and do not count. A file with no data rows: "The file has no customers." More than 64 columns uses the too-big code with "The file has too many columns." The request limit sits a little above 2 MB so the multipart wrapper fits.
- **Rows.** The first non-blank row is the header. Its spreadsheet row number is kept (usually 1). The first customer is the next row. "Duplicate in file (row N)" points at the earlier row. The first valid row wins.
- **One reason, in this order:** name missing ("Invalid: name missing"), name too long ("Too long: name"), missing or bad phone ("Invalid: phone"), bad email including a too-long email ("Invalid: email"), notes too long ("Too long: notes"). Duplicate checks run only when the row is otherwise valid. A phone already on a customer in this shop beats a repeat in the file. The in-file repeat is not an update target.
- **Duplicates.** The key is `PhoneNumbers.Normalize` / `PhoneNumbers.Same`. Lookup is `Phone IN (...)` on the `(BusinessId, Phone)` index, in chunks, then `Same()`. Skip (default) adds nothing for a match. Fill changes only an empty email or empty notes on the existing customer. It does not change the name or the phone, and it does not set consent. A match with nothing missing is skipped. Counts are Added, Skipped, Filled, Problems. In-file repeats and invalid rows count as problems.
- **Sentences.** Skip: "{n} customers added. {s} skipped (already in NeedleBase). {p} not added (problems)." One added customer is "1 customer added". Fill: "{added} customers added. {filled} already in NeedleBase, with a missing email or notes filled in. {skipped} skipped (already complete). {problems} not added (problems)."
- **Mapping.** Validate stores the mapping. Commit's body is only the duplicate choice (`skip` or `fill`, default skip). Commit without a stored mapping is "Choose which column has the name and which has the phone number." Commit checks the file again against the customers in the shop now. A second commit while the import is saved returns the stored result and creates nothing. After undo, another commit does not recreate; the detail says the import was undone. Undo twice returns the same removed and kept counts and deletes nothing more.
- **Headers.** Trim, lower case, collapse spaces. Exact aliases first, then a whole-word contains. Name: name, customer, client, client name, customer name, full name. Phone: phone, mobile, tel, telephone, phone number, mobile number. The word "number" matches only the whole header, so "order number" is not a phone. Email: email, e-mail, e mail. Notes: notes, note, comment, comments. The first matching column wins. An empty header is shown as "Column {n}" (1-based). A CSV with no comma on the first line, but with semicolons, is semicolon-separated.
- **Time.** A preview lasts 24 hours from `CreatedAtUtc`. After that the status is Expired, the bytes are cleared, and the detail is "This upload has expired. Upload the file again." After commit the bytes stay until 7 days after `CommittedAtUtc`, then the same expired detail. Undo after those 7 days uses that sentence. Old rows are cleared when an import is opened or when the shop uploads another file. There is no background worker.
- **Problem rows.** `GET api/customers/imports/{id}/problems.csv` so C5 does not need a new endpoint. Columns: Row, Name, Phone, Email, Notes, Problem. The bytes are the rows stored at the last check or the last commit. Owner or manager. A GET, so a read-only shop can download it.
- **Template.** `GET api/customers/imports/template.csv` is UTF-8 with a BOM and these exact rows: `Name,Phone,Email,Notes` / `Ama Mensah,024 555 0123,ama@example.com,Prefers Saturday` / `Kojo Boateng,020 111 2233,,`. Owner or manager. A read-only shop can GET it. POSTs are refused by the existing read-only guard (`SUBSCRIPTION_READ_ONLY`, the usual "New changes are paused" detail). The import page's own sentence ("Your plan has ended. You can still view customers, but not import new ones.") is C5, not a second API code.
- **Who.** Owner or manager, every paid plan including Starter. Not office tools. A tailor is 403 `IMPORT_FORBIDDEN` ("Only the owner or a manager can import customers.") and that check is first. Another shop's id is 404 `IMPORT_NOT_FOUND` because the tenant filter hides it. Other codes: `IMPORT_EXPIRED`, `IMPORT_FILE_TYPE`, `IMPORT_TOO_BIG`, `IMPORT_MAPPING`, `IMPORT_EMPTY`, `IMPORT_UNDONE`. A bad duplicate choice is `VALIDATION_FAILED`.
- **File name.** The file name only (`Path.GetFileName`), control characters removed, at most 180 characters, empty becomes `customers.csv`. The activity summary stays within 300 characters and does not list phone numbers.
- **Not synced.** `CustomerImport` is not a phone entity. It is not added to the sync-stamp list, and its spreadsheet bytes are not written into the change audit. Each new customer still gets the usual `customer.created` row. Imported customers are stamped like any API-created customer, so phones pick them up on the next pull, in pages. No consent rows are written.
- **Undo.** Delete customers this import created who have no orders, no measurements and no payments. A payment is enough to keep them (payments do not vanish with the customer). The sentence stays the decided one: "{x} customers removed. {y} kept because they already have orders or measurements." The kept count includes payment-only customers. Deleted customers get the usual sync tombstone.

## 3. Web UI

- **Details page:** two columns from 1024px (left: contact and figures; right: orders, then payments). One column below. No tabs. Title row: New order and Edit customer. Text links under the title: Statement, Record payment, History, Call, WhatsApp. Empty: "No orders yet." The rest of the screen is in [web-screens.md § Customers](../needlebase-uiux/web-screens.md#customers-designed-7-dec-2026).
- **Insights:** two links, Regulars and Not seen lately, not tabs (the 7 Dec screen design). The second view has one field for 90, 180 or 365 days, default 90. Table Name · Phone · Orders · Spent · Last visit · WhatsApp. Empty: "No regulars yet — customers with 3 or more orders in a year show here." / "Everyone has been back in the last {N} days." The full layout is in [web-screens.md § Customers](../needlebase-uiux/web-screens.md#customers-designed-7-dec-2026).
- **Import wizard** (4 steps with a step indicator, each a server-rendered page; no JS needed):
  1. "Upload" — file input, link "Download the template", help "Use a spreadsheet with one customer per row: name and phone are needed; email and notes are optional."
  2. "Match columns" — for each NeedleBase field a select of the file's columns (suggested by header names: Name/Customer/Client, Phone/Mobile/Tel/Number, Email, Notes/Comment).
  3. "Check" — counts ("120 new · 8 already in NeedleBase · 3 with problems"), table of problem rows with reasons, duplicate choice radio ("Skip them" / "Fill in missing email or notes only").
  4. "Done" — "120 customers added. 8 skipped (already in NeedleBase). 3 not added (problems)." + "Download the problem rows (CSV)" + "Undo this import" (7 days).
- **States:** wrong file type "Choose a CSV or Excel (.xlsx) file."; too big "The file is too big. Split it into files of up to 5,000 customers."; no name/phone column mapped → "Choose which column has the name and which has the phone number."; read-only → "Your plan has ended. You can still view customers, but not import new ones."; expired preview → "This upload has expired. Upload the file again."
- **Accessibility:** wizard steps announced ("Step 2 of 4: Match columns"), error summary at top linking to rows, tables with headers.

### Import UI rules (filled 8 Dec 2026, before the C5 code)

The 7 Dec import screen stays as written. These are the gaps that screen left open. C5 is the wizard only; it calls the C4 API.

- **One page.** `/Customers/Import`. Query `step` is `upload` (default), `match`, `check` or `done`. From match onward, `importId` is required. There is no separate URL per step and no new JavaScript.
- **Who.** Owner or manager (`CanSeePayments`). A tailor sees "Only the owner or a manager can import customers." and no form. The Import link sits beside New customer on `/Customers` for an owner or manager when the shop can write. Not office tools: Starter imports. A read-only shop still opens the page and can download the template and problem rows; POSTs are blocked on the page with "Your plan has ended. You can still view customers, but not import new ones." (the API still uses the usual read-only detail).
- **Bag between steps.** After preview, the web keeps a slim preview (columns, suggested mapping, file name, stats — not the sample rows) in the session, keyed by import id, so a refresh still works. After validate, the check bag stores counts plus problem rows only (not every "New" row — Cookie TempData cannot hold a 5,000-row file). After commit, the done summary is kept the same way. A match or check GET with no bag says to upload again (same not-found sentence as the API). The import id alone is not enough for match, because the API has no GET preview.
- **Upload.** File input (`accept=".csv,.xlsx"`), "Download the template" (page handler → `GET api/customers/imports/template.csv` via `DownloadDocumentAsync`), help "Use a spreadsheet with one customer per row: name and phone are needed; email and notes are optional." Primary button continues. The web request size matches C4 (`CustomerImportRules.RequestBytes`). The API client posts multipart field `file`.
- **Match columns.** One select per NeedleBase field (Name, Phone, Email, Notes), label above the field. Options are the file's column labels. Email and Notes also offer "Not in this file" (unmapped). Suggested mapping is pre-selected. Primary button runs validate. Missing name or phone mapping shows the API mapping sentence on the form.
- **Check.** Counts line: "{n} new · {a} already in NeedleBase · {p} with problems". Table of problem rows only (invalid, too long, or duplicate in file — not "already in NeedleBase"), with Row, Name, Phone, Problem. Duplicate choice radios: "Skip them" (default) / "Fill in missing email or notes only". Primary button commits.
- **Done.** Shows the commit `Summary` sentence. When Problems > 0, "Download the problem rows (CSV)" (handler → `…/problems.csv`). "Undo this import" opens a confirm card: "Remove the {n} customers added by this import? Customers who already have orders or measurements will be kept." then Remove them / Keep them. Undo result replaces the card with the undo `Summary`. Added is 0 → no Undo. Expired / undone / not-found API details show as the form or page error.
- **Step chrome.** One white card. Announced heading: "Step {n} of 4: {Upload|Match columns|Check|Done}". "Back to customers" like Regulars. Form errors at the top of the card (`role="alert"`). Antiforgery on every POST form. `data-nb-once-submit` on primary buttons.
- **API client.** `PreviewCustomerImportAsync`, `ValidateCustomerImportAsync`, `CommitCustomerImportAsync`, `UndoCustomerImportAsync`. Template and problems use the existing document download helper.

## 4. Copy (exact, additional)

| Key | Text |
|-----|------|
| Details | "Customer since {dd MMM yyyy}", "Last visit {dd MMM yyyy}", "Spent with you {GH₵ X}", "{n} orders", "Owes {GH₵ X}" / "Owes nothing" |
| Consent (read-only) | "WhatsApp messages: agreed / not agreed", "Email updates: agreed / not agreed" |
| We miss you draft | "Hello {FirstName}, this is {Shop}. It's been a while — we'd love to make something for you again. Come and see our new styles. Thank you." |
| Import result | see §3 step 4 |
| Undo | "Undo this import" · confirm "Remove the {n} customers added by this import? Customers who already have orders or measurements will be kept." · result "{x} customers removed. {y} kept because they already have orders or measurements." |

## 5. Phone impact

None required. Imported customers appear on phones after the next sync; the Customers tab copes with thousands (search is server-key based locally; list virtualised). Check the first sync after a 5,000-row import on a low-end phone (target: under 60 s on 3G, no UI freeze).

## 6. Tests

| Project | Tests |
|---------|-------|
| Application.Tests | header suggestion mapping; CSV parsing (BOM, quotes, commas in names, Windows-1252 for a byte that is not valid UTF-8, UTF-8 ɛ/ɔ), phone normalisation and duplicate detection (in file and against DB, any format), validation messages, regulars/lapsed rules, summary maths (voided excluded) |
| Api.Tests | import preview/validate/commit/undo; commit idempotent; undo keeps customers with orders; consent never set; read-only 403; Tailor 403; other-shop import id 404; 5,000-row import under 30 s; imported customers appear in sync pull; insights gating (Starter 403); summary for Tailor hides money |
| Mobile.Tests | pull of 5,000 imported customers applies in pages without error |
| Web.Tests | details page owner/tailor; list columns/sorts; insights; wizard steps, errors, template download, undo |

## 7. Chunks

1. **C1 Customer summary API + list fields** (M). **Built 7 Dec 2026.** `GET api/customers` sort, owes and activeOrder; list item LastVisitDate, OrderCount, Owes (null for a tailor). `GET api/customers/{id}/summary`. Indexes on orders and payments. *Accept:* API tests; numbers match order/payment endpoints.
2. **C2 Web customer details page + list upgrades** (M). **Built 8 Dec 2026.** *Accept:* Web tests; links from orders/owes/payments go to the new page.
3. **C3 Insights (regulars, lapsed) + CSV** (S, needs D1). **Built 8 Dec 2026.** `GET api/customers/insights` and `insights.csv`. `/Customers/Insights`. The Regular tag is on the web list and the customer page. *Accept:* Application tests for the rules; API tests for the count, the cutoff and Starter 403; Web tests for the page.
4. **C4 Import backend** (L). **Built 8 Dec 2026.** Table + migration, parser, validation, commit, undo, audit, template, problems CSV. *Accept:* Api tests incl. idempotency and undo.
5. **C5 Import wizard UI** (M). **Built 8 Dec 2026.** `/Customers/Import` four steps, Index Import link, API client. *Accept:* Web tests for steps, antiforgery, tailor/read-only, template and undo; J11 Chrome with a real spreadsheet is C6.
6. **C6 Docs, legal flag, J11** (S). **Built 8 Dec 2026.** Skills and plan status mark C1–C6 complete. Import Privacy/Terms wording stays **PROPOSED (not applied)** until the user signs off (§9). J11: see [journeys.md](../needlebase-uiux/journeys.md).

C1–C6 follow the 7 Dec screen design. Customer group complete. Do not open a second design pass unless a gap shows up, and then fill the skills before the code.

*Likely files:* `Application/Customers/CustomerImport*.cs`, `CustomerService.cs`, `Api/Controllers/CustomersController.cs` (+ `CustomerImportsController.cs`), `Infrastructure/Persistence/Migrations/*_CustomerImports.cs`, `Web/Pages/Customers/Details|Insights|Import*.cshtml`.

## 8. Journey J11 — Switch to NeedleBase

Ama (Owner, Starter) → Customers → Import → Download the template → upload her own spreadsheet (150 rows, headers "Client name, Mobile") → columns suggested → Check shows 140 new, 6 already in NeedleBase, 4 problems (missing phone) → Skip duplicates → Done → download problem rows → phone A syncs and finds an imported customer by phone → Undo removes the 140 (none have orders) → re-import → create an order for one on the phone → Undo now keeps that one. **Pass:** no duplicate customers, no consent set, counts exact, phone sync smooth.

## 9. Legal/privacy

**C6 flag (8 Dec 2026): still PROPOSED, not applied.** Privacy: "A workshop can also add customers by uploading a spreadsheet. The workshop must have collected those details fairly and may only upload customers it serves. Uploaded files are deleted from NeedleBase within 7 days." Terms: "You are responsible for having the right to upload customer details you import." Flagged in `docs/legal/README.md`. Do not edit the published three copies (`privacy-policy.md` / `terms-and-conditions.md`, web `/Privacy` `/Terms`, MAUI Privacy/Terms) until the user signs off. Lawyer review.

## 10. Decisions (all taken 1 Dec 2026)

1. Import on every paid plan, including Starter.
2. Duplicates by phone (any format) skipped by default.
3. Customers only in v1 — no importing orders or measurements.
4. Excel (.xlsx) accepted as well as CSV. **8 Dec 2026:** no reader library (a library was the risk this decision allowed avoiding). C4 reads the first sheet itself. See Import rules.
5. "Regular" = 3 or more orders in the last 12 months; "Not seen lately" choices 90, 180 and 365 days.
6. Regulars/not seen lately lists and their CSV need `OfficeTools` (Workshop+); the "Regular" tag and the customer details page are on every paid plan.
