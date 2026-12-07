# Reports on the web: any date range, charts and the accountant pack

**Status: built 7 Dec 2026 (R1–R6).** **1 Dec 2026 decisions** (see [web-plan.md §11](web-plan.md)): the web can now also create orders and record payments, online-only (§5A, chunks WC1–WC7, built right after Owes); all questions in this doc decided 1 Dec 2026 (§9). Order of work: 5th group (after Owes, web create forms and Orders/morning view). Payments recorded on the web count exactly like phone payments (same table, same `RecordedAtUtc`). Part of [web-plan.md](web-plan.md). Builds on the monthly reports (plans step 7b) and expenses (7b-2).

**Built 7 Dec 2026.** `RangeReportCalculator` is the one formula. A full calendar month is one call of it from `MonthlyReportCalculator`, so money in, spent, orders taken, methods and categories cannot drift; monthly "still owed" stays `PaidToDate` (what's left today on orders taken that month). Range "still owed" is the balance at the end of the period, and at each month end. The service reads the indexed order and payment rows up to that end date, expenses for the comparison window, and garment lines for the range, then the calculator does the month points in memory — no new migration (the three indexes were already there). Orders collected and average days stay empty until `CollectedAtUtc` (staff S1). The pack is a download the owner sends herself; NeedleBase never emails it. Payments do not store who recorded them, so that CSV column is blank. `/Reports` keeps the month tab; `/Reports/Range` is Any period. Tests: `RangeReportTests`, the range facts in `ReportsApiTests`, and `ReportsPageTests`. J9 has that automated coverage. It has not been clicked in Chrome, and print preview and opening the ZIP in a spreadsheet were not checked.

Why: the phone and web both show one month today (`GET api/reports/monthly?month=yyyy-MM`, `MonthlyReportCalculator`, six-month trend). Owners preparing for a bank, a loan, tax or an accountant need a quarter, a year or a custom period, a breakdown of what sells, and a tidy document to hand over.

## 1. Scope

**Phone keeps (simple):** this month (and previous months via arrows) — money in, spent, profit, still owed, methods, status breakdown, six-month trend — computed offline by `ReportLocalService`. No change.

**Web adds (rich, Workshop+ via existing `CanReports`):**
- Any date range: presets "This month", "Last month", "This quarter", "Last quarter", "This year", "Last year", "Last 12 months", custom from/to (max 24 months, not before 2020-01-01, Accra dates).
- Month-by-month table and charts across the range (money in, spent, profit/loss, orders taken, still owed at month end).
- Spending by category (range total + per month).
- Best-selling garment types: count and value by `GarmentTemplate` (from order lines of orders taken in the range, cancelled excluded), plus average price per garment.
- Payment methods: totals and share by method; month-by-month.
- Orders: taken, cancelled, collected in the range; average order value; average days from order to collected (needs `CollectedAtUtc`, [web-staff-plan.md](web-staff-plan.md) S1; hidden until it exists).
- Printable report (print stylesheet) and **"Send to my accountant" pack**: one PDF (A4, D1) + a ZIP of CSVs (payments, expenses, orders, summary by month) for the range.

**Out:** VAT/tax calculations or filings (Terms 4.8: records are not tax invoices); emailing the accountant from the server (owner downloads and sends it herself — avoids a new outbound email type and consent questions); budgets/forecasts; staff pay calculations.

## 2. Calculation

- Extract a range-capable core from `MonthlyReportCalculator`: `RangeReportCalculator.Build(from, to, payments, expenses, orders, lines)` returning totals + per-month rows; the monthly report becomes a one-month call of the same core (refactor with the existing `MonthlyReportTests` as the safety net; numbers must not change).
- Money in = non-voided payments by Accra recorded date (same rule as monthly). Spent = non-voided expenses by `SpentOn`. Profit = in − spent ("Loss" wording when negative, never a bare minus).
- Garment stats from `OrderLines` of orders **created** in the range and not cancelled; value = `Quantity × UnitPrice`.
- "Still owed at month end" = balances of orders created up to that month end, minus payments up to that date — computed in SQL per month (12–24 points), indexed.

## 3. API

- `GET api/reports/range?from=yyyy-MM-dd&to=yyyy-MM-dd` → `RangeReportDto(From, To, Label, Totals, Months: MonthRowDto[], ByMethod, SpentByCategory, Garments: GarmentStatDto[], Orders: OrderStatsDto, PreviousPeriod?: totals for the same-length period before, for "up/down" text)`. Owner/Manager (`REPORTS_FORBIDDEN`), plan `ProfitAndMonthlyReports` (`REPORTS_NOT_ALLOWED`), `REPORT_RANGE_INVALID` 400. GET works when read-only.
- `GET api/reports/range.pdf?from&to` (A4, D1): cover (shop name, period, printed date), summary table, month-by-month table, spending by category, payment methods, garments; footer page numbers.
- `GET api/reports/accountant-pack?from&to` → ZIP: `summary.pdf`, `payments.csv` (Date, Order, Customer, Method, Amount, Voided, Recorded by), `expenses.csv`, `orders.csv` (Order, Customer, Created, Status, Total, Paid, Balance), `months.csv`. Row cap 100,000 per file; streamed.
- Audit `document.report_downloaded` (range, type).
- Index check: `Payments (BusinessId, RecordedAtUtc)`, `Expenses (BusinessId, SpentOn)` (exists), `OrderLines (BusinessId, OrderId)` (exists).

## 4. Web UI (`/Reports`)

- Keep the current monthly view as the default tab "Month"; add tab "Any period" (`/Reports/Range`).
- Period bar: preset select + from/to date inputs + "Show"; label "1 Jan 2026 to 31 Mar 2026".
- Tiles: Money in · Spent · Profit/Loss · Still owed (end of period) · Orders taken, each with "GH₵ X more/less than the previous period".
- Charts: server-rendered SVG (CSP-safe, like today's bars): grouped columns money in vs spent per month with a profit line; methods as a horizontal bar list; garments as a ranked bar list. Every chart has a data table beneath (`<details>` "See the numbers") — accessible and printable.
- Tables: month-by-month (Month · Money in · Spent · Profit/Loss · Orders · Still owed), garments (Garment · Pieces · Value · Average price), methods, categories.
- Actions: "Print", "Download PDF", "Accountant pack (ZIP)".
- Breakpoints: ≥ 1200 px tiles in one row + charts side by side; 768–1199 two-column; < 768 stacked, tables scroll horizontally with sticky first column.
- States: empty range "No payments, expenses or orders in this period."; Starter → existing upgrade prompt; Tailor → no nav (existing); error → `_PageState`.

## 5. Copy

| Key | Text |
|-----|------|
| Tabs | "Month", "Any period" |
| Presets | "This month", "Last month", "This quarter", "Last quarter", "This year", "Last year", "Last 12 months", "Choose dates" |
| Range error | "Choose a start date before the end date, up to 24 months apart." |
| Tiles | "Money in", "Spent", "Profit", "Loss", "Still owed at the end", "Orders taken" |
| Compare | "{GH₵ X} more than the previous {n} months" / "less than" / "Same as the previous period" |
| Garments | "What sells" · "Pieces", "Value", "Average price" |
| Pack | "Accountant pack (ZIP)" · help "A PDF summary and spreadsheet files of payments, expenses and orders for this period, to send to your accountant." |
| Note | existing profit note + "These are your shop's records, not a tax return." |

## 6. Tests

| Project | Tests |
|---------|-------|
| Application.Tests | range calculator equals the monthly calculator for one month (all existing `MonthlyReportTests` cases); quarter/year/custom sums; Accra edges; garments (cancelled excluded, quantities); still-owed series; previous-period comparison; range validation |
| Api.Tests | range endpoint gating (Starter 403, Tailor 403, read-only 200), validation 400, PDF text (`PdfText`: GH₵, month rows), ZIP contains 5 files with headers and BOM, other-shop isolation |
| Web.Tests | tabs, presets → query string, SVG present with data table, empty state, download handlers |

## 7. Chunks

1. **R1 Range calculator refactor** (M): extract core, monthly uses it, tests unchanged + new. *Accept:* all existing report tests pass untouched.
2. **R2 Range API** (S): endpoint, DTOs, validation, indexes. *Accept:* Api tests.
3. **R3 Web "Any period" page** (M): period bar, tiles, tables, states. *Accept:* Web tests; Chrome check.
4. **R4 Charts** (S): SVG columns/bars + data tables. *Accept:* CSP clean, readable in print.
5. **R5 PDF + accountant pack** (M, needs D1). *Accept:* PDF/ZIP tests; opens in Excel/LibreOffice.
6. **R6 Docs + J9** (S).

*Likely files:* `Application/Reports/RangeReportCalculator.cs`, `MonthlyReportCalculator.cs`, `Contracts/Reports/ReportDtos.cs`, `Api/Controllers/ReportsController.cs`, `Infrastructure/Reports/*`, `Web/Pages/Reports/Range.cshtml(.cs)`, `Web/Services/*`.

## 8. Journey J9 — Accountant pack

Ama (Owner, Workshop) → Reports → Any period → "Last quarter" → tiles match the sum of the three monthly reports → "What sells" lists Slit & kaba first → Download PDF (GH₵ prints, months table) → Accountant pack ZIP opens; `payments.csv` totals match "Money in" (voided excluded, marked) → Print preview clean → Starter key shows the upgrade prompt; Tailor has no Reports link. **Pass:** numbers identical across month view, range view, PDF and CSV.

## 9. Decisions (all taken 1 Dec 2026)

1. Longest range 24 months.
2. The accountant pack is downloaded by the owner; NeedleBase never emails it.
3. Garment stats count orders taken in the period (not collected).
4. Report PDF is A4; English only for now.
