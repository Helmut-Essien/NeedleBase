# Web Key Screens

Oversight and management tool. Persistent sidebar, denser data, keyboard-friendly. Same identity as mobile.

**Built today [code]:** Razor Pages `Account/Login`, `Account/Register`, `Account/Logout`, `Account/Delete` (signed-in form; signed-out instructions to email or WhatsApp), `Account/ForgotPassword` + `Account/ResetPassword` (S7b; the Login link shows only when email is configured), `Index` (marketing landing), `Terms`, `Privacy`, `Error`, plus `Production`, `Orders/Index`, `Orders/Details` (status change is the only web write), `Payments`, `Customers`, `Staff`, `Activity`, `Settings/License`, `Settings/WhatsApp`, with `_AuthLayout` (auth card 448px, system font, no CDN) and `_Layout` (left `.nb-sidebar` from md 768 up; below md a top bar with a collapsible menu; skip link; footer Terms, Privacy and Delete account). Shared partials: `_PageState` (error + Try again), `_StatusChip`, `_Pager`, `_ActivityItem`, `_NavLinks`, `_PasswordToggleButton`. Sections below still marked **[planned]** are not built.

## Desktop layout (decided 7 Dec 2026)

Surfaces, the main-column width, the column counts, the filter field sizes and the dashboard markup are in the code (white cards on `#EEF2EF`; `.nb-main` fills the area beside the sidebar; board and report tiles follow that column; from 768px only search grows; Left to collect spans the dashboard). The measurements are in [design-system.md § Desktop layout](design-system.md#desktop-layout-decided-7-dec-2026). Under 768px nothing changes: top app bar, off-canvas drawer, tables become cards (one card per row, `data-label` on each line).

Column counts follow the width of `.nb-main`, beside the sidebar. They do not follow the window. A 1280px window keeps two morning columns and three board columns.

| `.nb-main` | Layout |
|---|---|
| Under 75rem inside `.nb-main` | Two columns of morning lists. Production board in three columns. Report tiles two across |
| From 75rem inside `.nb-main` | Same two list columns. Board up to five columns, each at least 14rem. Report tiles in one row |

`.nb-main` fills the area beside the sidebar, with 2rem padding on both sides from 1200px (in `site.css`). Cards, tables and filter panels are white on the `#EEF2EF` page, with one small shadow. Search grows; dates, totals and the status group stay about 11rem; Apply stays at the end of the row.

A print or PDF is a plain document: shop name, title, date and the figures. Status is words, not a pill. The licence banner and upgrade notes stay off the page. Table text wraps. See [design-system.md § Documents and print](design-system.md#documents-and-print-7-dec-2026).

Many owners will open the web app **on a phone**, so the layout under 768px stays a first-class case. Money columns are right-aligned, with tabular figures.

Sample business: **Ama Stitches**, Accra. Currency **GH₵**.

---

## App shell

- **Left sidebar:** Dashboard, Customers, Measurements, Orders, Production, Payments, Staff*, Reports, Settings  
- **Top bar:** Business selector (if multi-business later), global search, SyncChip, profile menu  
- **Main:** Page title + primary actions; tables/boards/detail  

\*Staff hidden for solo until invite.

Narrow (<768): sidebar becomes a collapsible drawer; tables → stacked cards.

**Mobile web drawer (<768) [code, v4]:** 64px top app bar (Material shadow `0 2px 6px rgba(32,42,50,.1)`, round 48px menu button, logo). The **same `<aside id="nb-drawer">`** is the desktop sidebar and the mobile off-canvas drawer: slides in from the left over a scrim; closes on the × button, scrim tap, Escape or choosing a link; focus moves into it, is trapped while open and returns to the hamburger; `aria-controls`/`aria-expanded` on the toggle, `role="dialog" aria-modal` while open; `<html>` scroll locked (`nb-drawer-open`). No JS: the toggle is a real `href="#nb-drawer"` link and CSS `:target` opens it (close = `href="#"`). Closed drawer is `visibility:hidden` (out of tab order). While open, the app bar and content are `inert`, the body is pinned (`position:fixed` + saved scroll, so iOS Safari can't scroll behind) and Space activates the link-buttons; crossing to ≥768, `pagehide` and bfcache restore all close it; zero/one focusable keeps focus on the drawer. JS lives in `site.js` (CSP-safe); reduced motion disables the slide.

---

## Dashboard [decided 7 Dec 2026]

The morning lists are the page. There is no second row of 7-day counts.

- **Left to collect** spans the top for an owner or manager, and opens Payments. Recorded today and the last 7 days sit with it, still full width, not inside a narrow column.
- Under that, two columns: due today and overdue; ready to collect. There is no fittings list. A tailor has no money block and no ready list, so due today, overdue and by status are the whole page. They do not sit in a three-column grid with an empty track.
- **By status** stays, with the bar and the counts.
- **Top owing** and **Recent payments** stay for an owner or manager.
- **New order** is on this page.
- The summary cards (Active, Overdue, Due in 7 days) come off. Active and Overdue may stay as two numbers only if each opens the list it names. Due in 7 days duplicates the lists. Fittings are already off the page (7 Dec 2026): the phone has no fitting-date field.

Built 7 Dec 2026 in `Dashboard/Index.cshtml`. New order is beside the title. Left to collect, recorded today and the last 7 days sit above the lists. The morning grid is two columns from 768px. The Active, Overdue and Due in 7 days cards are gone. There is no SyncChip on the web. The web is online-only.

---

## Customers (designed 7 Dec 2026)

The list, the customer page, Regulars and Import follow the same desk as Orders: a title row, a short filter bar, white cards, and one column under 768px. Copy is in [web-customers-plan.md §4](../needlebase-plans/web-customers-plan.md). There are no tabs. Measurements stay on the phone. The word "Regular" is plain text beside the name (C3, 8 Dec 2026), on the list and the customer page. It is not a status chip, and it is not on the phone.

**Built 8 Dec 2026 (C2).** `/Customers` is the title row, search, sort, More filters, and the Last visit, Orders and Owes columns. `/Customers/Details/{id}` is the two-column customer page (contact and figures, then orders). New customer and Edit customer stay as they were. Import is on the title row (C5).

**List (with the list fields).** Title row: "Customers", and New customer when the shop can write. Import sits beside New customer later, not in the sidebar. Search grows. Sort stays on the bar: Name, Last visit. Amount spent is a sort only on Workshop and Production, for an owner or manager. Amount owed is a sort for an owner or manager on every paid plan. More filters holds "Owes money" and "Has an active order", and starts open when one is set. A tailor does not get the owes filter, the owes column or the spend sort.

Columns: Name (opens the customer), Phone, Last visit, Orders, Owes. Owes is right-aligned and only for an owner or manager. Last visit, Orders and Owes show from 768px. Under 768px they are lines on the card. Empty shop: "No customers yet." A search with no rows keeps "No customers match. Try part of the name or the phone number." The "Showing 1–20 of 60" line does not print.

**Customer page (replaces the contact card).** Back link. The title is the person's name. Beside it: New order, then Edit customer, when the shop can write. Under the title, text links rather than a row of buttons: Statement, Record payment (owner or manager), History, Call, WhatsApp. From 1024px, two columns. The left card is the contact and the figures: Customer since (when they were added), Last visit, Orders, and Owes or Spent with you. The right card is the orders table, then a payments card. Under 1024px it is one column, contact first. Email and WhatsApp consent are sentences ("WhatsApp messages: agreed"), not chips. Notes show only for an owner or manager, and only when there are notes. Measurements are a quiet list: garment and date, then "Taken in the app." No empty orders card that is only a heading: "No orders yet." A tailor sees the contact and the orders, with no amounts, no payments, no statement and no notes. Print is the document: shop, name, figures, orders. No buttons and no licence line.

**Regulars (built 8 Dec 2026, C3).** Not a sidebar item. "Regulars" sits beside the Customers title only for an owner or a manager when the plan has office tools. Starter keeps the usual Workshop note. The page title is Regulars. Two links: Regulars, and Not seen lately. The second has one field for 90, 180 or 365 days, default 90, and an Apply button. The table is Name, Phone, Orders, Spent, Last visit, and a WhatsApp link (only when they have agreed). Download CSV sits beside the title when there are rows. Empty: "No regulars yet — customers with 3 or more orders in a year show here." and "Everyone has been back in the last {N} days." A tailor does not see this page: "Only the owner or a manager can see regulars." A regular is someone with 3 or more orders that are not cancelled, in the last 12 Accra months. Not seen lately is a last visit strictly before those days, and at least one order that is not cancelled. The rules are in [web-customers-plan.md](../needlebase-plans/web-customers-plan.md).

**Import (C5–C6, built 8 Dec 2026).** `/Customers/Import`. Owner or manager, every paid plan including Starter. A read-only shop sees "Your plan has ended. You can still view customers, but not import new ones." One white card, four steps, the step announced ("Step 2 of 4: Match columns"). Same form as the rest of the desk: label above the field, one primary button. No marketing wizard. The words for each step are in the customers plan. C6 ran journey J11 and left import Privacy/Terms PROPOSED.

---

## Orders

| View | Behaviour |
|------|-----------|
| Table | Search, assignee and sort stay on the bar. Dates, totals, status and balance sit under More filters, open when one is set. Due from 768px, assignee from 1200px. New order, Print and Download CSV sit beside the title ([Desktop layout](#desktop-layout-decided-7-dec-2026)) |
| Detail | Full order; status; assignment; payment ledger; measurement snapshot read-only with edit link |
| Bulk | Where useful (e.g. assign, status) — confirm first; no silent financial bulk |

Status chips: colour + text + icon.

---

## Production board

- Columns by status: New | Cutting | Sewing | Fitting | Ready (| Collected optional archived). Three columns until `.nb-main` is 75rem, then up to five, each at least 14rem ([Desktop layout](#desktop-layout-decided-7-dec-2026)).
- Cards: ref, customer, garment summary, due, assignee avatar  
- Drag or explicit Move + Assign  
- Toggle: Board | Calendar (fitting/delivery)  
- Overdue: warning marker on card  

Tailor role: see assigned cards primarily.

---

## Payments

- Searchable list: date, customer, order, method, amount, sync state  
- Balance summaries: outstanding total, collected period (simple — not full accounting)  
- Receipt preview panel / print  
- Record payment drawer  

Local pending payments show “On device / waiting to sync” — never provider-confirmed.

Destructive and money actions use a Bootstrap confirm modal naming the record and the consequence ([content-and-states.md §3](content-and-states.md#3-feedback-which-surface)).

---

## Staff

Built today: `/Staff` (Owner) invites, changes roles, turns access off/on and reassigns orders. Owner language stays: “Manager runs the shop day to day. Tailors see work assigned to them.”

## Team overview (designed 8 Dec 2026)

Review work for Owner/Manager. Not a sidebar item. Same desk as Regulars: title row, text links (no tabs), white cards and tables. Phone Staff stays as it is. Copy and fields are in [web-staff-plan.md](../needlebase-plans/web-staff-plan.md). **S1–S4 built 8 Dec 2026** (completion timestamps + Right now + Who can do what + Finished + CSV + workload balance).

**Route and entry.** `/Staff/Overview`. “Team overview” sits beside the Staff title only for Owner or Manager on every paid plan. A Tailor has no link; a direct URL shows “Only the owner or a manager can see the team overview.” A read-only shop can still view. Back link: “Back to staff”.

**Title row.** “Team overview”. Subtitle under the title: “Who is working on what, and what has been finished.” Download CSV sits beside the title only on Finished when there are rows and the plan has office tools. No primary create button.

**Section links (not tabs).** Three links under the title, like Regulars / Not seen lately: **Right now**, **Finished**, **Who can do what**. Query `?view=now` (default), `?view=finished`, `?view=permissions`. `aria-current="page"` on the active link. Starter keeps Finished as a link that opens the Workshop note on that view (same upsell pattern as Regulars on Starter).

**Right now (Starter+).** Everyone currently on the team, plus **Unassigned** first when any active order has no assignee. Per person: name, role, active orders, pieces, overdue count, due this week, next due date (`dd MMM yyyy`). Card text: “{n} active orders · {m} pieces · {o} overdue · Next due {dd MMM yyyy}” (omit “Next due” when none). From **1024px**: cards, three per row. Under 1024px: one table (Person, Role, Active, Pieces, Overdue, Due this week, Next due); under 768px the table becomes cards. Each person (and Unassigned) links to `/Orders` filtered to that assignee. Empty shop: “It's just you for now. Invite staff from the Staff page.” Deactivated people are not on Right now.

**Workload balance (Workshop+ `OfficeTools`, on Right now).** Under the cards/table: one horizontal bar per person of active pieces vs the shop average, with the number on the bar. “Busy” plain text when above 1.5× average; help: “More than one and a half times the team's average.” “Reassign…” opens `/Orders` filtered to that person (bulk assign is already on Orders). Starter: no balance block (Finished/balance need office tools).

**Finished (Workshop+ `OfficeTools`).** Period bar on the filter row: This month (default), Last month, Last 3 months, or Custom (from/to, Accra days, at most 12 months). Apply sits at the end. Table: Person · Ready · Collected · Pieces · On time · Average days. Note under the table: “Counts orders by the person they were assigned to when they became Ready.” When some history is missing: “Figures start from {dd MMM yyyy}.” Former staff appear labelled “(no longer on the team)”. Empty period: “Nobody finished an order in this period.” Starter or no office tools: `_ShowUpsell` Workshop note, no table. CSV: same columns, UTF-8 with BOM, Workshop+.

**Who can do what (Starter+).** Read-only table of Owner, Manager and Tailor permissions, generated from the role rules so it never drifts. No filters. No CSV.

**Out of the page.** Pay, commissions, attendance, time tracking, public ranking, per-person targets. No tabs. No sidebar entry. Phone UI unchanged.

**Print.** Finished prints as the plain document (shop, title, period, table). Right now and permissions may print the visible table; balance bars print their numbers as text. Buttons, links, upsell and the period picker stay off the page.

**Fields the page needs (S1).** `Order.ReadyAtUtc` (set when status becomes Ready; cleared if moved earlier; set again when Ready again), `Order.CollectedAtUtc` (when Collected), `Order.ReadyByUserId` (assignee at Ready — credit for Finished). Server-set; phones ignore on push; pull may carry them as optional. Morning “Ready but not collected” sorts by `ReadyAtUtc` once present.

---

## Expenses (extras designed 8 Dec 2026; E1 built 8 Dec 2026)

The list, create and detail screens are already built (expenses-plan chunks 8–9). **E1 built 8 Dec 2026:** date range, Print, Download CSV and Spent by month on `/Expenses`. Phone Expenses stay month-only. Product sketch: [web-plan.md §7.1](../needlebase-plans/web-plan.md). Expenses themselves need Workshop+ reports (`CanReports`); Print and CSV need office tools (`CanOfficeTools`) like Orders CSV. Starter never reaches this page (upgrade card already).

**Route and entry.** `/Expenses` stays in the sidebar for Owner/Manager. A Tailor has no link; a direct URL shows the forbidden sentence. A read-only shop can still view, print and download; Record and Void stay hidden.

**Title row.** “Expenses”. Subtitle: “Money the shop paid out: fabric, staff pay, rent and other costs (Accra time). Voided expenses stay listed but don't count.” Primary: **Record expense** when the shop can write. Quiet actions beside the title when there are rows and office tools: **Print**, **Download CSV**. No second upsell when Print/CSV are missing — Starter never sees the page; a Workshop shop without office tools is not a real plan combo (Unlimited and Workshop both have both flags). Order-filtered view (`?orderId=`) keeps “All expenses ×” and “Open order”; Print and CSV still follow the current filter (that order).

**Period (in addition to month).** Default remains **this Accra month** with Earlier / Later and the month picker (unchanged). Under the period row, or as a second mode: **Custom dates** — From and To (`yyyy-MM-dd` inputs, Accra days). Rules match reports: from ≤ to, not before January 2020, not after today, at most **24 months** apart (`ReportRules.TryResolveRange`). When `from` and `to` are set, they win over `month`; the Earlier/Later month nav hides and the period label shows e.g. “1 Jan 2026 – 8 Dec 2026”. Clear custom returns to this month. Bad or reversed dates: stay on the page with “Choose a start date before the end date, up to 24 months apart.” Category chips and Include voided stay as they are. Order view still ignores month and range (all months for that order).

**Summary.** Spent total, Recorded count, Biggest cost (when not filtered by category) — for the active period or order. Same money cards as today.

**Totals by category.** Keep the category filter chips. For print and the desk, show a small **Totals by category** table (Category · Amount · Count) under the money cards when more than one category has spend in the period. Voided never count in totals. This table prints; the chip bar does not.

**By month (Workshop+).** Expandable `<details>` under the totals: “Spent by month” — last 12 Accra months (or the months that fall inside a custom range, capped at 12) × category columns (or Category · Month · Amount rows if width is tight). Numbers reuse the same spent maths as reports (voided ignored). Closed by default. Starter never sees expenses; Tailor never sees the page. Phone unchanged (no by-month grid).

**Table.** Same columns: Date, Category, Amount, Note, Order, Recorded by (from 1024px / `d-lg`), Status. Under 768px: cards via `nb-table--cards`. Empty period: keep “No expenses in {period}…” / order empties. Filtered empty by category: keep “No {category} expenses…”.

**CSV (`GET api/expenses.csv`, Workshop+ `OfficeTools`).** Current filter (month or from/to, category, orderId, include voided), not one page, at most 10,000 rows, `X-NeedleBase-Truncated` when cut. Columns: Date (`yyyy-MM-dd`), Category, Amount (plain number), Order (display ref or blank), Note, Recorded by, Voided (Yes/No), Void reason. UTF-8 with BOM, formula guard. Audit `export.csv_downloaded`. Lapsed shop may download. Starter → 403 `EXPENSES_NOT_ALLOWED` (plan gate before OfficeTools). Tailor → 403 expenses forbidden (never reaches CSV). Another shop’s rows never appear.

**Print.** Plain document: shop name, title, period (or order title), money summary, Totals by category, then the expense table (`nb-print-clean`). Status as words (“Voided” / “Counted”), not a chip. Buttons, filters, Record, pager, licence banner and the by-month `<details>` stay off the page (or print only when open — prefer off). Amounts right-aligned.

**Out of the page.** No web edit of an expense (append-only; void and record again). No phone change. No new sidebar item.

**Copy**

| Key | Text |
|-----|------|
| Custom dates | “Custom dates” · labels “From”, “To” · Apply |
| Range error | “Choose a start date before the end date, up to 24 months apart.” |
| Totals heading | “Totals by category” |
| By month | “Spent by month” (summary on `<details>`) |
| Print / CSV | “Print”, “Download CSV” |
| Empty range | “No expenses in this period. Record fabric, staff pay, rent and other costs to see your profit.” |

---

## Settings & licence

- Business profile  
- Units, currency (GHS default)  
- Notification preferences  
- **License (built):** the Owner attaches a licence key and sees status on `Settings/License`. Usage meters and upgrade prompts are decided but **not built** (see [needlebase-plans](../needlebase-plans/SKILL.md)).  
- Sync diagnostics + link to pending/conflicts  
- A lapsed shop becomes read-only and can still export (export itself is not built yet). See [offline-sync.md](offline-sync.md).
- **Shop display (built 8 Dec 2026):** see [Shop display](#shop-display-designed-8-dec-2026) below.

---

## Shop display (designed 8 Dec 2026; built 8 Dec 2026)

Production-plan TV / shop-computer board. Product sketch: [web-production-plan.md](../needlebase-plans/web-production-plan.md) §1–§4. Phone unchanged. No money and no phone numbers on the screen — only order numbers, customer first names and due dates. Plan gate: `ShopDisplay` (Production and Unlimited). Workshop and Starter see the Production upsell (`UpsellModel.ShopDisplay`).

### Settings — create and revoke (`/Settings/ShopDisplay`)

**Who.** Owner or Manager. A Tailor has no nav link; a direct URL shows “Only the owner or a manager can manage the shop display.” Sidebar: **Shop display** under WhatsApp / Activity for Owner and Manager (same money-staff band as WhatsApp). Starter / Workshop / trial / unknown plan: page loads the upsell card (“The shop display comes with the Production plan…”) and no create form. Read-only (lapsed) Production: list and revoke still work; **Create** is hidden (writes blocked) with the usual read-only sentence — existing TV links keep working.

**Title row.** “Shop display”. Subtitle (setup warning, always visible when the plan allows): “Show the production board on a shop computer or TV. Anyone who can see the screen will see order numbers, first names and due dates — no money or phone numbers.”

**Create.** One white card: optional name field (label “Name”, placeholder “Shop TV”, max 40 chars). Primary button **Create display link** (`data-pending-text="Creating…"`). Cap **5** active (non-revoked) displays per shop; at the cap, hide Create and show “You already have 5 display links. Switch one off to make another.” On success: flash success; show a one-time panel **“Copy this link now — it is only shown once.”** with the full absolute URL in a read-only text input (select-all on focus) and a quiet note “Open it on the TV or shop computer. You can switch it off later from this page.” Never show the raw token again after leave/reload. The plaintext token is not stored — only a hash.

**List.** Table (cards under 768px): Name · Created (`dd MMM yyyy`) · Last used (`dd MMM yyyy, HH:mm` Accra, or “Not opened yet”) · **Switch off**. Empty: “No shop display yet. Create a link to show Due today, Overdue and Ready to collect on a TV.” Revoke is a POST with antiforgery and confirm: “Switch off “{name}”? The TV will stop updating.” Success flash: “Display switched off.” Already-revoked rows are not listed.

**Out of Settings.** No edit of the name after create. No QR code in v1. No Tailor access. No phone Settings entry.

### Display page (`/Production/Display?token=…`)

**Layout.** Dedicated full-bleed layout **without** sidebar, top bar, licence banner, or footer links (`_DisplayLayout`). Dark-friendly large type on the existing soft surface is fine; prefer high-contrast text (`--nb-text` on `--nb-surface`) and section titles at least ~1.5rem. CSP: one nonce'd `shop-display.js` (`asp-append-version`), no inline script or styles.

**Auth.** Anonymous. The query `token` is the secret. Cookie sign-in is not required and not used. Bad, missing, revoked, unknown, or plan-no-longer-allows → full-page message **“This display has been switched off.”** with no order data and no retry that re-leaks the token. Rate-limited on the API.

**Header.** Shop name (large). Quiet “Updated {HH:mm}” (Accra) that the script refreshes. No Sign out, no nav.

**Three sections (same Accra “today” as the morning view).** Left to right from **1024px**; stacked under 1024px (Due today → Overdue → Ready to collect):

| Section | Orders | Sort |
|---------|--------|------|
| **Due today** | Open (not Collected/Cancelled), `DueDate == today` | Customer first name, then ref |
| **Overdue** | Open, due before today | Due date ascending, then ref |
| **Ready to collect** | Status Ready | Oldest Ready first (`ReadyAtUtc`, else `DateModifiedUtc`) |

Each section title includes the **total** count for that list (“Due today (12)”). Cap **40** rows per section on the payload; when truncated, a quiet line “and {n} more”. Empty section: “None.” All three empty: one page message “Nothing due today.”

**Row.** Large: `#` + display ref · customer **first name** only (`PersonName.FirstName`; if missing, “Customer”). Quiet second line: due date `dd MMM` when useful (always on Overdue; on Ready when set); never phone, never money, never full name, never notes. Rows are **not** links (TV is read-only). Colour is never the only signal: Overdue section title carries the word Overdue; optional warning border on that column only.

**Refresh.** Every **60 seconds** the script fetches `GET api/production/display?token=` (same token) and replaces the three lists + “Updated” time. On 401/403: replace the page body with the switched-off message and stop polling. `prefers-reduced-motion`: still refresh; no animated transitions. Visible focus not required for TV, but keep semantic headings and a live region for “Updated” (`aria-live="polite"`).

**Print.** Not a print target. No Print button.

**Out of the display.** Status board columns, calendar, workload, job sheets, money, phones, assignee management, create order. Production nav does not link here (token URL only). Phone unchanged.

### API (for the screens)

- `POST api/production/display-tokens` — Owner/Manager + `ShopDisplay`; body optional `{ "name": "…" }`; 201 `{ id, name, token, urlPath, createdAtUtc }` (`token` once). Cap 5 → 400. Read-only shop → existing write guard. Audit `production.display_created` (no plaintext token in the summary).
- `GET api/production/display-tokens` — Owner/Manager + `ShopDisplay`; active tokens only (id, name, created, lastUsed — **never** the secret).
- `POST api/production/display-tokens/{id}/revoke` — Owner/Manager + `ShopDisplay`; idempotent; `[AllowWhenReadOnly]` so a lapsed shop can still switch a TV off. Audit `production.display_revoked`.
- `GET api/production/display?token=` — anonymous, rate-limited; board DTO (shop name, today, updatedAt, three lists of `{ displayRef, customerFirstName, dueDate }`, totals, truncated flags). Revoked / unknown / no `ShopDisplay` → 401. Updates `LastUsedAt`. Lapsed Production still serves (GET).

### Copy

| Key | Text |
|-----|------|
| Settings title | “Shop display” |
| Setup warning | “Show the production board on a shop computer or TV. Anyone who can see the screen will see order numbers, first names and due dates — no money or phone numbers.” |
| Create | “Create display link” · Name placeholder “Shop TV” |
| One-time | “Copy this link now — it is only shown once.” |
| Empty settings | “No shop display yet. Create a link to show Due today, Overdue and Ready to collect on a TV.” |
| Revoke confirm | “Switch off “{name}”? The TV will stop updating.” |
| Sections | “Due today”, “Overdue”, “Ready to collect” |
| Updated | “Updated {HH:mm}” |
| Switched off | “This display has been switched off.” |
| Empty board | “Nothing due today.” · per section “None.” |
| Upsell | `OfficeToolsRules.ShopDisplayNotAllowedMessage` (+ ask-owner for Manager) |

**Privacy.** PROPOSED only (do not publish until sign-off): “A workshop on the Production plan can show its production board (order numbers, customer first names and due dates) on a shop screen.”

---

## Planned screens (web portal extras — decided 1 Dec 2026; Who owes me group built)

See [web-plan.md](../needlebase-plans/web-plan.md) and [information-architecture.md](information-architecture.md#planned-web-additions-decided-1-dec-2026-d1d3--who-owes-me-list-built). **The whole Who-owes-me group is built** (OW1–OW6, 2 Dec 2026): `/Money/Owed` list + filters + Print (OW2), reminder drafts with the "Reminded" column (OW3), the customer statement screen/print page (OW4), statement A4 PDF + owed CSV downloads (OW5), and the dashboard "Top owing" card (OW6) — a "Top owing" list on `/Dashboard` (Owner/Manager only) with name, order count, age bucket in words, "Collected, not paid" chip and amount, each row opening Who owes me filtered to that customer, plus "See all who owes me". The other rows below stay planned. Each follows the rules below (server-rendered, strict CSP, nonce'd script files only, SVG charts, print stylesheet, ≥ 1024 / 768 / < 768 px layouts).

| Screen | Key states and copy source |
|--------|----------------------------|
| Who owes me + customer statement + dashboard Top owing (all built) | [web-owes-plan.md](../needlebase-plans/web-owes-plan.md) §5–§6 |
| New order, New/Edit customer, Record payment, Void payment, Cancel order (online-only) | [web-plan.md](../needlebase-plans/web-plan.md) §5A.2–§5A.3 |
| Orders filters + bulk bar (built); morning view on Dashboard (M1–M2 built 7 Dec 2026: due today, overdue, ready but not collected, top owing; full-width money hero and New order the same day) | web-plan §5–§6 |
| Reports → Any period (R1–R6 built 7 Dec 2026: charts, PDF, accountant pack) | [web-reports-plan.md](../needlebase-plans/web-reports-plan.md) |
| Production calendar, workload, job sheets, shop display (P1–P6 built; P6 8 Dec 2026) | [web-production-plan.md](../needlebase-plans/web-production-plan.md) · [Shop display](#shop-display-designed-8-dec-2026) |
| Customer details (C2 built 8 Dec 2026), Regulars / Not seen lately (C3 built 8 Dec 2026), Import wizard (C5 built 8 Dec 2026 in [Customers](#customers-designed-7-dec-2026)) | [web-customers-plan.md](../needlebase-plans/web-customers-plan.md) |
| Team overview (S1–S4 built 8 Dec 2026; group complete; J12 not run) | [web-staff-plan.md](../needlebase-plans/web-staff-plan.md) · [Team overview](#team-overview-designed-8-dec-2026) |
| Expenses extras (E1 built 8 Dec 2026) | [web-plan.md §7.1](../needlebase-plans/web-plan.md) · [Expenses](#expenses-extras-designed-8-dec-2026) |
| Order photos on Order details (view + delete only; no web upload in 7c) | [photos-plan.md](../needlebase-plans/photos-plan.md) D14 |

## Web patterns

| Pattern | Use |
|---------|-----|
| Table + filters | Primary lists |
| Right drawer | Quick edit / record payment / assign |
| Tabs | Customer & order detail sections |
| Board | Production only |
| Confirm modal | Destructive / bulk / conflict |

Do not claim full offline parity with mobile; show local-save and sync protection for edits.


## Web front-end rules [code, Oct 2026 UX pass]
- **Same origin only.** No CDN fonts/scripts; system font stack everywhere (auth included). A CSP (`default-src 'self'`, `script-src 'self'`, `style-src 'self'`, `frame-ancestors 'none'`, `form-action 'self'`; dev adds `ws:` for hot reload) is set in `Program.cs`, so **no inline `<script>`, `style=""` or `on*=` handlers**: add a class in `site.css` or code in `wwwroot/js/site.js`.
- **Every `<link>`/`<script>` uses `asp-append-version="true"`** so `MapStaticAssets` serves fingerprinted, immutable, br/gzip assets in production. Scripts are `defer`. jQuery + validation load only on forms that need them (`_ValidationScriptsPartial` includes jQuery); Bootstrap JS only on `_Layout` (mobile menu collapse).
- **Click feedback:** `site.js` disables the clicked submit button once a form actually submits (after client validation), sets `aria-busy`, and swaps to `data-pending-text` ("Signing in…", "Saving…"). Restored on back/forward (pageshow). Give every POST button a `data-pending-text`.
- **Empty states:** one message, no empty scaffolding (e.g. Production hides the empty board columns when there are no active orders). Pluralise counts ("1 order", "2 orders").
- **Contrast:** web `--nb-text-tertiary` is `#69737A` (4.7:1) and `--nb-warning` text `#B45309` (5:1); links use PrimaryDark `#247A2B`, never Primary `#2E9E36` on white for text (3.4:1).
- **Images:** ship at ≤2× display size (logo 680×376, ~24 KB palette PNG).
- `prefers-reduced-motion` disables transitions.

## v4 visual design (Material + soft UI) [code, approved 22 Oct 2026]

Reference: box mockup `/workspace/mockup/dashboard.html` (v4) and `/workspace/web-v4-shots/`. Tokens/components: [design-system.md § Web v4](design-system.md#web-v4). Applies to **every** page via `site.css` (no per-page styles, no inline styles).

| Page | v4 treatment |
|------|--------------|
| Layout | Soft sidebar: logo, inset business tile, inset nav tray with 24px outlined icons, raised user card (initials avatar + Sign out); mobile drawer as above |
| Login/Register | `_AuthLayout`: raised soft card on the same surface, inset inputs, filled green submit |
| Dashboard | [Dashboard](#dashboard-decided-7-dec-2026): New order, full-width Left to collect, two columns of work lists. The October summary cards are gone |
| Production | Segmented control (Everyone / Assigned to me); columns with inset wells holding cards; overdue = warning left border. Column count follows [Desktop layout](#desktop-layout-decided-7-dec-2026), not a 1200px window |
| Orders | Title row: New order, Print, Download CSV. Search, assignee and sort on the bar; the rest under More filters. Due and assignee columns on a wide table. Cards under 768px |
| Customers | List, customer page and Regulars built 8 Dec 2026 (C2–C3): title row, sort on the bar, More filters, Last visit, Orders, Owes, the two-column customer page, and `/Customers/Insights` ([Customers](#customers-designed-7-dec-2026)). Payments stays a white filter panel and table; under 768px each row is a card |
| Order details | Back link, title + status chip; 1.4fr/1fr grid of raised cards (Details + View customer, Garments as `.nb-line` cards with inset `.nb-measure` snapshot · Status form, Payments incl. voided struck-through, History); Edit order button (Owner/Manager) |
| Order edit | Same grid: Garments card with one `.nb-edit-line` fieldset per garment + Add a garment; Details card (due date, notes), Total card (current total, already paid); filled Save + outline Cancel |
| Activity | Filter panel; raised list; `<details>` opens as an inset well |
| Terms/Privacy | Raised reading card, 52rem max |
| Error/404/403 | Centred raised card with icon chip and one primary action |
