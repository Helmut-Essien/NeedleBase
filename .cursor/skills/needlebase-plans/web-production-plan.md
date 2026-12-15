# Production on the web: calendar, workload, job sheets and shop display

**Status: P1–P6 built (P1–P5 7 Dec 2026; shop display P6 8 Dec 2026).** Phone production is unchanged. Calendar, workload and job sheets need Workshop `OfficeTools` (a Starter shop sees the upsell). Board pieces, the fitting and overdue badges, the person filter and Show more are on every paid plan. Batch job sheets are a GET so a lapsed shop can still print. `Orders (BusinessId, FittingDate)` was added (`FittingDateIndex`); the existing `(BusinessId, DueDate)` index was left as it is. J10 has automated coverage (including P6) and is not a Chrome pass. **1 Dec 2026 decisions** (see [web-plan.md §11](web-plan.md)): the web can now also create orders and record payments, online-only (§5A, chunks WC1–WC7, built right after Owes); all questions in this doc decided 1 Dec 2026 (§9). Order of work: 6th group. Orders created on the web appear on the board, calendar and workload like phone orders; the calendar and board get a "New order" button (WC3). Part of [web-plan.md](web-plan.md). **P6 UI/UX written 8 Dec 2026** in [web-screens.md § Shop display](../needlebase-uiux/web-screens.md#shop-display-designed-8-dec-2026) (Settings create/revoke + TV page). The bullets in §1, §3 and §4 stay the product sketch; the screen design is the build source. See [web-plan.md](web-plan.md) "Screen design before a chunk".

Why: the web Production page is a status board (one column per active status, earliest due first, 25 per column, "Assigned to me" for Tailors). Owners planning the week need to see *when* work is due, *who* has too much, and to hand a printed job sheet to the person at the machine.

## 1. Scope

**Phone keeps (simple):** Orders list with status and due date, Order detail status change and assignment, Home counts. No change.

**Web adds:**
- **Calendar** (`/Production/Calendar`, Workshop+): month and week views of due dates and fitting dates; each day lists orders (#ref, customer first name, status chip, assignee initials); overdue shown on today with a red "Overdue" label; click → order details.
- **Next week's workload** (`/Production/Workload`, Workshop+, Owner/Manager): table of staff × next 7 days (and "Unassigned"), counts and pieces (sum of line quantities) per day, overdue column; cells link to the filtered order list; highlight a person with more than the shop's daily comfort level (default 5 pieces/day, Q2).
- **Board improvements** (Starter+): show due date and pieces on cards, "Overdue" and "Fitting {date}" badges, filter by assignee, "Show more" beyond 25 per column (paging per column).
- **Job sheets** (Workshop+ `OfficeTools`, print and PDF — decided 1 Dec 2026; Starter sees the upsell): one page per order (A5 portrait, D1) for the person sewing: shop name, order #ref, customer first name (no phone, no money), due date, fitting date, garments with quantity and **measurements** (field names and values with unit), order and line notes, a large empty "Notes" box; batch print for selected orders (from Orders bulk selection or "This week's job sheets").
- **Shop display** (Production only, `ShopDisplay`, built last): full-screen, read-only, auto-refreshing (every 60 s via a nonce'd script file) board for a shop computer or TV: Today due · Overdue · Ready to collect; large text; no money, no phone numbers; customer first name only; requires a signed-in Owner/Manager to open, then runs on a long-lived display token limited to read-only board data (revocable in Settings).
- **Weekly summary**: the Workshop+ Owner email already sends open/overdue/due-in-7/balances owed (`EmailTemplates.WeeklySummary`). Add only a link "See next week's workload" to `/Production/Workload` (no new email).

**Out:** drag-and-drop rescheduling (later; needs JS and conflict rules — Q4); time tracking; capacity in hours; customer-facing display.

## 2. Data and API

- Extend `GET api/orders` (from [web-plan.md §5](web-plan.md)) with `dueFrom/dueTo`, `fittingFrom/fittingTo`, `assignedTo` (exists, plus `unassigned`), `includeLines=pieces` (returns `Pieces`).
- `GET api/production/calendar?from&to` → days with order summaries (due and fitting entries), ≤ 62 days, Tailor sees own only. Indexes: the existing `Orders (BusinessId, DueDate)`, plus `Orders (BusinessId, FittingDate)` added 7 Dec 2026 (`FittingDateIndex`). A filtered DueDate index was not added.
- `GET api/production/workload?from&days=7` → rows per active staff member + Unassigned: per-day counts/pieces, overdue count. Owner/Manager.
- `GET api/orders/{id}/job-sheet`, `GET api/orders/{id}/job-sheet.pdf` and `GET api/orders/job-sheets.pdf?id=` (ids ≤ 50), plus `GET api/production/job-sheets.pdf?from&to` for this week's sheets. Built as GET, not POST, so a lapsed shop can still print (`SubscriptionWriteGuard` blocks POST). Workshop+ (`OFFICE_TOOLS_NOT_ALLOWED`); a Tailor only gets orders assigned to them (anyone else's id is 404). Measurements use the same labels as the order screen. The job-sheet type has no phone and no money fields.
- Shop display: `POST api/production/display-tokens` (Owner/Manager, Production) → token (random 32 bytes, hashed in DB, `DisplayToken` table: BusinessId, Name, CreatedBy, CreatedAt, LastUsedAt, RevokedAt); `GET api/production/display?token=` returns board data only. Rate-limited; revoked or plan-lapsed → 401 and the screen shows "This display has been switched off."
- Read-only shops: calendar/workload/job sheets viewable/printable; display tokens keep working read-only.

## 3. Web UI

- **Calendar:** month grid (7 columns, ≥ 1024 px), each day max 4 entries + "+3 more" link to that day's list; week view (default < 1024 px becomes an agenda list by day). Controls: "Previous", "Today", "Next", Month/Week toggle, filter "Everyone / {staff}". Legend in text: "Due", "Fitting", "Overdue".
- **Workload:** sticky first column (staff names), days as columns (Mon 7 Dec…), cells "3 orders · 5 pieces"; above comfort level the cell gets a bordered warning style plus the text "Busy"; footer totals.
- **Job sheet:** print preview page `/Orders/JobSheet/{id}` (screen = print layout) and "Download PDF".
- **States:** empty week "Nothing due this week."; Starter → calendar/workload/job-sheet upsell "Calendar, workload and job sheets come with the Workshop plan."; Tailor → calendar shows own orders only, no Workload link.
- **Accessibility:** calendar is a table with day headers; each entry is a link with a full label ("Order ABCD1234, Efua, due 7 Dec 2026, Sewing, assigned to Kofi"); colour never the only signal.

## 4. Copy

| Key | Text |
|-----|------|
| Titles | "Calendar", "Next week's workload", "Job sheet", "Shop display" |
| Calendar labels | "Due", "Fitting", "Overdue", "+{n} more" |
| Workload | "{n} orders · {m} pieces", "Busy", "Unassigned" |
| Job sheet | "Job sheet · Order #{ref}", "Customer: {first name}", "Due {dd MMM yyyy}", "Fitting {dd MMM yyyy}", "Measurements ({cm/in})", "Notes" |
| Display | "Due today", "Overdue", "Ready to collect", "Updated {HH:mm}", "This display has been switched off." |
| Display setup | "Show the production board on a shop computer or TV. Anyone who can see the screen will see order numbers, first names and due dates — no money or phone numbers." |

## 5. Tests

- Application: workload aggregation, comfort-level flag, calendar day bucketing (Accra), job-sheet content (no money/phone, measurement formatting).
- Api: filters, Tailor own-only, Starter 403 for calendar/workload/job sheets (print page and PDF), job-sheet PDF text, display token create/revoke/lapse/rate limit, other-shop isolation.
- Web: calendar render month/week/agenda, workload table, job sheet print layout, display page CSP (script file with nonce), upsells.

## 6. Chunks

1. **P1 Order filters for dates/pieces** (S) — shared with web-plan O1. **Built 7 Dec 2026** (`assignedTo=unassigned`, `includeLines=pieces`).
2. **P2 Board improvements** (S): badges, pieces, per-column paging, assignee filter. **Built 7 Dec 2026** (25 per column, Show more loads 50, then See all).
3. **P3 Calendar** (M): API + month/week/agenda views. **Built 7 Dec 2026.**
4. **P4 Workload** (M): API + table + weekly email link. **Built 7 Dec 2026.**
5. **P5 Job sheets** (S–M, needs D1): print page + PDF single/batch. **Built 7 Dec 2026.**
6. **P6 Shop display** (M, Production, last): tokens, display page, revoke UI in Settings. **Built 8 Dec 2026** (`DisplayToken` hash-only, `ShopDisplayService`, `GET|POST api/production/display-tokens`, `POST …/revoke`, anonymous rate-limited `GET api/production/display`, `/Settings/ShopDisplay`, `/Production/Display` + `_DisplayLayout` + `shop-display.js` 60s poll; tests `ShopDisplayRulesTests`, `ShopDisplayApiTests`, `ShopDisplayPageTests`). Screen: [web-screens.md § Shop display](../needlebase-uiux/web-screens.md#shop-display-designed-8-dec-2026).
7. **P7 Docs + J10** (S). Status lines updated 8 Dec 2026 for P6. J10 is automated coverage, not a Chrome pass.

*Likely files:* `Api/Controllers/ProductionController.cs`, `Application/Production/*`, `Web/Pages/Production/Calendar|Workload|Display.cshtml`, `Web/Pages/Orders/JobSheet.cshtml`, `Infrastructure/Persistence` (DisplayToken + indexes migration), `Application/Email/EmailTemplates.cs` (link only).

## 7. Journey J10 — Plan next week

Ama (Owner, Workshop) → Production → Calendar → week view shows due and fitting entries → Workload shows Kofi "Busy" on Wednesday → Orders filtered to Kofi's Wednesday orders → bulk assign two to Akua → Workload updates → select this week's orders → Job sheets PDF (measurements, no money) → print preview. Kofi (Tailor) sees only his orders on the calendar and can print his job sheets. Production key: create a shop display, open it in a second browser (no login), it refreshes; revoke → "switched off". **Pass:** counts match the board, no money or phone on job sheets/display. **P1–P5 automated 7 Dec 2026** (`ProductionPlannerTests`, `ProductionApiTests`, `ProductionPageTests`, `RenderTests`). **P6 automated 8 Dec 2026** (`ShopDisplayRulesTests`, `ShopDisplayApiTests`, `ShopDisplayPageTests`). Not a Chrome pass: the calendar was not clicked, print preview was not opened, the PDF was not opened in a viewer, and a real TV refresh was not watched.

## 8. Legal/privacy

Shop display shows customer first names on a screen others may see → covered by the setup warning; PROPOSED Privacy addition only if the user wants it: "A workshop on the Production plan can show its production board (order numbers, customer first names and due dates) on a shop screen."

## 9. Decisions (all taken 1 Dec 2026)

1. Calendar and workload on Workshop+ (`OfficeTools`); board improvements on Starter.
2. Comfort level fixed at 5 pieces per person per day first; per-shop setting later.
3. Job sheets show measurements but never money or phone numbers; printing and PDF are Workshop+ (`OfficeTools`: printable = office tools).
4. Drag-and-drop rescheduling later.
5. Shop display on Production only (`ShopDisplay`), built last.
