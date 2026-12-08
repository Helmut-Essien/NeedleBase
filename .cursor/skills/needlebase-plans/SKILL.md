---
name: needlebase-plans
description: >-
  Decided NeedleBase pricing, plan limits, PlanCatalog rules, and the
  implementation order. Steps 1–6 are built. Step 7 is in progress:
  PDF receipts and customer email (with PDF receipt attachment) are
  built; profit/monthly reports built (26 Nov 2026); expenses
  (step 7b-2) built (chunks 1–9; expenses-plan.md); then order photos via
  Cloudflare R2 (photos-plan.md, decided, not started). Web portal extras
  (web-plan.md: OfficeTools/ShopDisplay flags, web create forms) decided
  1 Dec 2026; D1–D3, Who owes me, Create on the web, Orders O1–O4, morning view M1–M2
  and reports R1–R6 built; production P1–P6 built (shop display P6 8 Dec 2026);
  customer screens designed 7 Dec 2026, C1–C6 built (group complete; import Privacy/Terms still PROPOSED); team overview designed 8 Dec 2026, S1–S4 built (completion timestamps + Right now + permissions + Finished + CSV + workload balance); expenses extras E1 built 8 Dec 2026 (range + CSV + print + Spent by month).
  A remaining chunk that shows a screen, or feeds one, gets a thorough UI/UX
  write-up in the skills before any code (web-plan.md, Screen design before a chunk). Privacy/Terms updated 26 November 2026 for customer
  email. Use when talking about Free, Starter, Workshop or Production,
  enforcing plan limits, upgrading a shop, or how licence plans from
  Platform are applied. Do not start a new plan step until the user asks.
---

# NeedleBase plans

**Status: decided.** PlanCatalog (step 1), staff-limit enforcement (step 2), Free phone-only mode (step 3), upgrading from Free (step 4), export/usage display (step 5) and paid emails (step 6) are built. **Step 7 (Workshop features) is in progress:** PDF receipts and **customer email channel** (status + receipt with PDF attachment, opt-in) are built; **profit and monthly reports** are built (26 Nov 2026); **expenses (step 7b-2) built (27 Nov 2026)** — Domain + EF + Api + reports/export/owner-email + server sync + Mobile.Data + phone UI + web UI (chunks 1–8) done; UI/UX docs (chunk 9) done 30 Nov 2026; landing and Terms/Privacy expense wording applied 1 Dec 2026 — single source [expenses-plan.md](expenses-plan.md); **order photos (step 7c)** follow and will use **Cloudflare R2** — plan written and decisions accepted 1 Dec 2026 in [photos-plan.md](photos-plan.md), not started. Privacy/Terms describe customer email (26 November 2026; correction email added 1 December 2026) and expense records (1 December 2026; final text still to be reviewed by the user or their lawyer). Do not start photos or a later plan step until the user asks. The public landing page shows the decided prices (updated 18 November 2026). Do not change those public prices or the published Terms again unless the user asks.

Purpose: the decided prices, limits, and how NeedleBase will apply a plan name from Platform.

Follow [standing-rules.md](../standing-rules.md) on every change in this repo.

A short price table also lives in the README section [Pricing (decided; Free + staff caps built)](../../../README.md#pricing-decided-free--staff-caps-built). This skill is the full plan, including PlanCatalog rules, the build order, risks, and how it works with Platform.

## How it works with Platform

Platform is the source of truth for **which plan a shop is on**. NeedleBase only *reads* Platform: it already calls `POST /api/licenses/validate` and stores `Business.LicensePlan` from the signed token's `plan` claim, plus trial and complimentary flags and expiry. That validate contract does not need to change.

Platform already has per-product plan names. They were built and merged to `master` in PR #11 (`9697838`): a `ProductPlan` catalog, a dropdown when issuing or editing a key, a check that the key uses one of the product's active plans, a way to map old names such as "Pro" onto the new codes, and `ServiceProduct.DefaultMaxDevices`. Details are in the Platform repo at `/home/helmut/Documents/My Projects/platform/.cursor/skills/platform-license-hub/product-plans.md`. This repo treats Platform as read-only. Do not change Platform from here.

The admin still has to add the `starter`, `workshop` and `production` plans to the NeedleBase product in Platform, and set that product's default device limit to 1. Until the plans are added, NeedleBase keys can still use free-text plan names.

NeedleBase's job is **what each plan allows**. That lives in a `PlanCatalog` in Application, not in Platform.

Free never touches Platform: it has no account and no licence key.

## Tiers and prices

Prices are in Ghana cedis and **do not include VAT**. A year costs 10 months. There is no free trial of paid features and no founding-shop discount. A referral offer is planned. Starter's monthly price is a launch price and may rise later; existing shops move to the new price after 30 days' notice.

| Plan | Price | Staff (Owner not counted) | What it includes |
|------|-------|---------------------------|------------------|
| **Free** | GH₵0 | Owner only, on the phone | See [Free (phone only)](#free-phone-only). |
| **Starter** (`starter`) | GH₵50 / month, GH₵140 / quarter, GH₵500 / year | Owner + 2 staff | Sync, a cloud backup, the website, unlimited customers and orders, a monthly summary email to the Owner, export, and the shop's phone number on receipts. *Planned, not built ([web-plan.md](web-plan.md)):* on the website, create customers and orders and record payments, import customers from a spreadsheet, "Who owes me" with reminder drafts, and the production board basics. |
| **Workshop** (`workshop`) | GH₵150 / month, GH₵430 / quarter, GH₵1,500 / year | Owner + 8 staff | Everything in Starter (including the monthly summary email), plus assignment and due-date emails, a weekly summary email to the Owner that includes the balances owed, photos, PDF receipts, and profit and monthly reports. *Built so far (office tools):* printable statements and list print, bulk status and assign on the Orders list (O3, 7 Dec 2026), an orders CSV of the current filter (O4, 7 Dec 2026), and the morning view (M1–M2, 7 Dec 2026: due today and overdue on every paid plan, ready to collect on Workshop+; fittings were taken off the dashboard the same day). *Built 7 Dec 2026:* reports for any period and the accountant pack (R1–R6: `/Reports/Range`, PDF and ZIP; phone monthly reports unchanged), and the production calendar, workload and job sheets (P1–P5; the phone board is unchanged). *Built 8 Dec 2026:* regulars and "not seen lately" (`/Customers/Insights`, Workshop+ office tools, Owner/Manager). *Built 8 Dec 2026:* staff Finished figures + CSV (`/Staff/Overview?view=finished`, S3) and workload balance + Reassign on Right now (S4). |
| **Production** (`production`) | GH₵300 / month, GH₵850 / quarter, GH₵3,000 / year | Owner + 20 staff | Everything in Workshop, plus more photo storage and a setup call. *Built 8 Dec 2026:* the **shop display** (`ShopDisplay`) — production board on a shop TV or computer ([web-production-plan.md](web-production-plan.md) P6). Photos still required before selling. |

Staff limits exclude the Owner. Complimentary keys are unlimited (the stored plan is ignored for limits). When a paid shop stops paying, the existing read-only lock applies and the shop can still export.

WhatsApp stays **tap-to-send** on every plan. Automatic WhatsApp template messages exist in code but are **not** a sold plan feature until Meta verifies the business. Paid-plan notifications are **email** (to the Owner and staff, not to customers).

**Customer email channel (26 Nov 2026):** customers may store an optional email (phone stays required). With a separate **email opt-in** (not the same as WhatsApp consent), NeedleBase may send transactional email when SMTP is configured:

- **Order status** updates (same statuses the shop enables for WhatsApp when that is on; otherwise at least Ready / Collected), after the change is on the server (API or sync push — so offline phones send as soon as sync succeeds).
- **Payment receipt** copy (email body matching the share receipt, plus a **PDF attachment** generated on send — not stored in blob; Share text/PDF on the phone remains).
- **Correction email (1 Dec 2026):** when a payment that already had a receipt email is voided (API or sync), one "payment voided" email with the new balance and a VOIDED PDF. Same opt-in and outbox; deduped by `CustomerEmailSent.KindReceiptVoid`. No earlier receipt email → no correction.
- Customer emails greet by first name and sign off with the shop's name ("Sent with NeedleBase" in small print). Receipt PDF redesigned 1 Dec 2026 (A5, embedded Noto Sans so `GH₵` prints, garment lines, VOIDED/CANCELLED banners); see `needlebase-uiux/content-and-states.md`.

Not bulk marketing. Privacy/Terms describe this (updated 26 November 2026); see `docs/legal/README.md`. WhatsApp tap-to-send and (when Meta-verified) automatic WhatsApp stay available.

## PlanCatalog

Built in `Application/Licensing/PlanCatalog.cs` (`PlanCodes`, `PlanEntitlements`, `PlanResolution`, `PlanCatalog.Resolve` / `ForCode`). One table maps a lowercase plan code from Platform to NeedleBase limits and features. Codes are stable: `starter`, `workshop`, `production`.

- Look up the code in lowercase (trim first).
- **Complimentary** keys (`LicenseIsComplimentary`) are unlimited, regardless of the stored plan.
- **Trial** keys (`LicenseIsTrial`) act as **Starter** until expiry, even if the key carries `workshop` or `production`. After the trial ends and Platform clears the trial flag (usually on conversion), the carried plan applies. NeedleBase does not offer a free trial of paid features; this rule is only for a trial key Platform may still issue.
- An **unknown or blank** plan on a licensed shop **fails closed to Starter**, never to unlimited. Invite/accept/reactivate log `WasUnknownPlan` via `StaffService` / `AuthService`.
- **Keyless** shops (created before licensing, or registered without a key when that is allowed) stay **unlimited**. Do not lock them to Free.
- **Free** is phone-only and never touches Platform (see below).
- On **downgrade**, keep the staff the shop already has and block new invites (and accept/reactivate) until the shop is under the new cap (`StaffPlanLimits` + `STAFF_LIMIT`).
- A **lapsed** shop is read-only (existing behaviour) and can still export.
- **Web plan flags (D3 built 1 Dec 2026):** `OfficeTools` (Workshop, Production, Unlimited → `SubscriptionStatusDto.CanOfficeTools`, error `OFFICE_TOOLS_NOT_ALLOWED`) and `ShopDisplay` (Production, Unlimited → `CanShopDisplay`, `SHOP_DISPLAY_NOT_ALLOWED`) from [web-plan.md](web-plan.md). **Still planned:** photo caps `MaxPhotosPerOrder` / `MaxPhotoStorageBytes` replacing the bool `ExtraPhotoStorage` (`Photos` stays the gate) from [photos-plan.md](photos-plan.md). Published prices do not change.

## Free (phone only)

- No account, no licence key, no sync, no website. It never calls Platform.
- Owner only.
- 10 customers and 20 orders **ever created**. Deleting a customer or an order does **not** free a slot.
- WhatsApp by tap-to-send. "Save a copy" export only (no cloud backup).
- When the shop starts paying, the data already on the phone must upload cleanly on the first sync.

## Implementation order

Do not start a new plan step until the user asks. Steps 1–6 are enough to launch Free and Starter. Do not sell Workshop or Production until step 7 (PDF receipts, reports, and photos) works. Step 8 is done for the Terms and the landing prices (18 November 2026); the Play Store privacy form is still pending.

| # | Step | Size | What to build |
|---|------|------|----------------|
| 1 | PlanCatalog | S | **Done (25 Nov 2026).** `Application/Licensing/PlanCatalog.cs` maps `starter` / `workshop` / `production` to staff limits and features. Keyless and complimentary → unlimited; trial → Starter; unknown/blank on a keyed shop → Starter (`WasUnknownPlan` for logging). Tests: `Application.Tests/PlanCatalogTests`. |
| 2 | Staff limits on the server | M | **Done (25 Nov 2026).** `StaffPlanLimits` + `STAFF_LIMIT` on invite, accept-invite and reactivate (Owner not counted; pending invites reserve seats; business row lock). Downgrade keeps existing staff and blocks new seats. Keyless/complimentary stay unlimited. Read-only lock unchanged. Tests: `StaffPlanLimitsTests`, `StaffApiTests.PlanLimits`. |
| 3 | Free mode on the phone | L | **Done (25 Nov 2026).** Welcome offers "Use free on this phone" separate from Sign in / Register with a licence key / Join a shop with an invite (invite is for online staff only). Local ULID shop, Owner session without tokens, `FreeModeStates` lifetime counters, sync skipped via `LocalFreeModeGate`, caps on customer/order create, More → Save a copy, Free banner on Home. Tests: `FreeModeLocalServiceTests`, `FreePlanLimitsTests`. |
| 4 | Upgrading from Free | L | **Done (25 Nov 2026).** More → Go online with a licence key (`FreeUpgradePage`). Registers online shop, remaps local BusinessId (`FreeUpgradeLocalService`), clears Free gate/flags without wiping rows; adoption/first sync uploads them. `free_upgrade_pending` + `TryResumeFreeUpgradeAsync` on startup if killed mid-way. Tests: `FreeUpgradeLocalServiceTests`. |
| 5 | Export and usage display | M | **Done (25 Nov 2026).** `GET /api/export` (Owner, `AllowWhenReadOnly`) + web License download; mobile More → Export for Owner. `SubscriptionStatusDto` carries PlanCatalog display name, staff used/max, `CanExport`. Free Home/More meters (`7/10 customers · 3/20 orders`). Receipts show shop phone when session has `BusinessPhone` and the plan has `ShopPhoneOnReceipts` (wired 1 Dec 2026: Free never shows it; every paid plan does). |
| 6 | Paid emails | M | **Done (26 Nov 2026).** Starter: monthly Owner summary after 06:00 Accra from the 1st (`PlanEmailWorker` + `PlanEmailService`, watermarks `Business.MonthlySummarySentFor`). Workshop/Production/unlimited: that plus weekly Owner summary with balances owed (`WeeklySummarySentFor`), assignment emails on create/update/reassign (`IPlanEmailNotifier`), and day-of due emails to the assignee (`Order.DueEmailSentForDate`). Skips closed and read-only shops; SMTP off → no send. Templates in `EmailTemplates`. Tests: `PlanEmailTests`, `StaffApiTests.PlanEmails`. Landing "coming soon" notes for these emails removed. |
| 7 | Workshop features | L | **In progress (27 Nov 2026).** Build order: (a) **PDF receipts — done** (`CanPdfReceipts`, on-device PDF share). **Customer email channel — done:** optional email + separate opt-in; status emails (Ready/Collected by default, or WhatsApp-enabled statuses when WA is on) and payment-receipt emails with PDF attachment queue on the server after API/sync when SMTP is configured (`CustomerEmailOutbox`). Share text/PDF and WhatsApp remain. Privacy/Terms updated 26 Nov 2026. **1 Dec 2026:** receipt PDF redesigned (A5, Noto Sans with GH₵, garment lines, VOIDED/CANCELLED), garment lines in text/email receipts, first-name greeting and shop sign-off on customer emails, and a once-only correction email when an emailed payment is voided (Privacy/Terms correction-email wording applied 1 Dec 2026 after the user's sign-off; final text still to be reviewed by the user or their lawyer). (b) **Profit and monthly reports — done (26 Nov 2026):** entitlement `ProfitAndMonthlyReports` → `SubscriptionStatusDto.CanReports`; `GET /api/reports/monthly?month=yyyy-MM` (Owner/Manager, `REPORTS_FORBIDDEN` for tailors, `REPORTS_NOT_ALLOWED` on Starter/trial/unknown plan, `REPORT_MONTH_INVALID`; GET so it works while read-only) via `Infrastructure/Reports/MonthlyReportService`; shared maths `Application/Reports/MonthlyReportCalculator` (Accra months; money in = non-voided payments by recorded date; orders taken = created in the month, not cancelled; still owed on those orders; payment methods; status breakdown; six-month comparison). Web `/Reports` (nav for Owner/Manager, upgrade prompt on Starter); phone More → Money → Monthly reports (`ReportsPage`, computed offline from local SQLite by `ReportLocalService`). (b-2) **Expenses — built (27 Nov 2026):** same entitlement (`CanReports`); chunks 1–8 done (Domain through phone + web: `/Expenses` list/create/details, order card, `/Reports` Spent/Profit/`ProfitNote`, activity link; `CostsNote` removed) — [expenses-plan.md](expenses-plan.md); chunk 9 done 30 Nov 2026 (uiux docs, J6 PASS on emulator + browser, gates); landing copy ("Monthly reports with profit after costs") and Terms/Privacy "expense records" wording applied 1 Dec 2026 after the user's sign-off (final text still to be reviewed by the user or their lawyer). (c) **Photos — plan written and decisions accepted 1 Dec 2026, not started** — order photos only (no customer photo), Cloudflare R2, proposed caps 5/10 per order and 2 GB/10 GB per shop: [photos-plan.md](photos-plan.md). Don't sell Workshop or Production until (a), (b), (b-2) and (c) work. |
| 8 | Legal, Play Store and landing page | S | **Done (18 November 2026) for the Terms plan prices and the landing prices** (published prices excluding VAT, 30-day price-change notice, Free-plan rules, export and lapse wording, and landing prices GH₵0 / 50 / 150 / 300 with quarter and year figures). **Customer email** described in Privacy/Terms on **26 November 2026**. **Expense records** added to Terms "Business Data" and the Privacy list, and the Workshop landing highlight changed to "Monthly reports with profit after costs", on **1 December 2026** (prices unchanged; final legal text to be reviewed by the user or their lawyer). **Still pending:** the Play Store privacy form. |

## Risks

- Until the NeedleBase product in Platform has the `starter` / `workshop` / `production` plans, and any old names such as "Pro" are mapped onto them, NeedleBase must fail closed to Starter for a blank or unknown plan, not unlimited. Platform already has the remap tool; the admin still has to add those plans and map old names.
- Platform's server default for `MaxDevices` is still 3. Set NeedleBase's `DefaultMaxDevices` to **1** (one shop per key) in Platform's admin. Until that is set, new NeedleBase keys get 3.
- A plan change on a live key is picked up on the next re-check (within a day, or sooner if the Owner re-enters the key). Edit the same key's plan; do not revoke and issue a new one, which would disconnect the shop.
- The published Terms and the landing page promise Workshop/Production features (photos, PDF receipts, and profit and monthly reports). PDF receipts and reports are built; expenses are built (chunks 1–9; [expenses-plan.md](expenses-plan.md); landing and legal wording applied 1 Dec 2026); photos (Cloudflare R2) are not done yet. Free "Save a copy", paid export and paid emails are built. Do not sell Workshop or Production until step 7 (a)–(c) work. Do not change the public landing-page prices or the published Terms again unless the user asks.

## Web portal extras

**Plan written 1 Dec 2026; all decisions taken 1 Dec 2026; in progress.** Rule: counter/offline work stays on the phone, simple; the web can also create and record, but is online-only; reviewing, chasing, planning and reporting are richer on the web. Free is phone-only. No phone feature is removed. **Decided 1 Dec 2026:** (1) the web can create customers and orders (with deposit), record and void payments and cancel orders, through the same API rules as phone sync, online-only, on every paid plan including Starter; measurements stay phone-only (WC1–WC7, right after Who owes me); (2) customer spreadsheet import on every paid plan, including Starter; (3) email reminder drafts for any customer with an email address — owner-sent only, NeedleBase never sends them; NeedleBase's automatic emails (status, receipt, correction) still need the customer's opt-in; (4) "Regular" = 3 or more orders in 12 months, "Not seen lately" 90, 180 and 365 days; (5) new plan flag `OfficeTools` on Workshop and Production — Starter keeps viewing everything on the web, the create forms, import, Who owes me with reminder drafts and the production board basics, while printable/exportable layouts and the other office extras need `OfficeTools`; (6) `ShopDisplay` on Production only, built last; (7) A4 PDFs for statements and reports (receipts stay A5); (8) "finished at" times on orders, filled from the activity log; (9) English only for now (Twi later); (10) every feature-doc question per its recommendation. Progress: **D1–D3 built 1 Dec 2026** (documents, filter/query helpers, `OfficeTools`/`ShopDisplay` + `_ShowUpsell`); **Who owes me OW1–OW7 built** (complete 2 Dec 2026); **Create on the web WC1–WC7 built 2 Dec 2026 — group complete** (client + form pattern; new/edit customer + minimal customer page; new order with deposit; record payment + receipts; void payment + cancel order; sync/conflict hardening with pull tests and a perf check; docs + journey J8b run in Chrome 24/24, which caught and fixed three browser-only form bugs — see web-plan WC7); **Orders filters O1–O2 built 3 Dec 2026; bulk status and assign O3 built 7 Dec 2026; orders CSV O4 built 7 Dec 2026; morning view M1–M2 built 7 Dec 2026; reports R1–R6 built 7 Dec 2026; production P1–P6 built (P1–P5 7 Dec 2026; shop display P6 8 Dec 2026)**; customer list, customer page, Regulars and Import designed 7 Dec 2026 (web-screens.md); C1–C6 built 7–8 Dec 2026 (group complete; import Privacy/Terms still PROPOSED); staff S1–S4 and expenses E1 built; web portal extras groups through P6 complete for screens. Order of work: shared pieces D1–D3 → Who owes me → web create forms → Orders/morning view → Reports → Production → Customers → Staff → Expenses extras → shop display. Umbrella: [web-plan.md](web-plan.md) (§4 gating, §5A create forms, Screen design before a chunk, §11 decisions and "Still to verify before building": web order-creation role check vs phone, lawyer review of PROPOSED Privacy wording, Excel reader choice, backfill coverage, one PlanCatalog change with photos). Features: [who owes money](web-owes-plan.md), [reports for any period and accountant pack](web-reports-plan.md), [production calendar, workload, job sheets, shop display](web-production-plan.md), [customer history, regulars, spreadsheet import](web-customers-plan.md), [team overview](web-staff-plan.md). Legal wording in these docs is PROPOSED only. Do not start photos until the user asks.

## Screen design before a chunk (7 Dec 2026)

When the user asks for a remaining chunk that shows a screen, or that adds data a screen will show, write the UI/UX into the skills first. Start the code only after that write-up is in the docs. The same request can do both, in that order. Do not start a chunk the user has not asked for. The full rule, and which groups are still a sketch, is [web-plan.md](web-plan.md) under "Screen design before a chunk".

Already written: the customer list, the customer page, Regulars and Import ([web-screens.md](../needlebase-uiux/web-screens.md)). C1–C6 built 7–8 Dec 2026 (group complete; import Privacy/Terms stay PROPOSED). A gap found while building is filled in the skills before the code.

Team overview designed 8 Dec 2026 (no tabs); S1–S4 built (group complete; J12 not run). Expenses extras (E1) built 8 Dec 2026 (range + CSV + print + Spent by month). Shop display (P6) built 8 Dec 2026 ([web-screens.md](../needlebase-uiux/web-screens.md#shop-display-designed-8-dec-2026)). Still a product sketch before first chunk: order photos (before chunk 1).

## Related

| Need | Where |
|------|-------|
| Standing rules | [standing-rules.md](../standing-rules.md) |
| Expenses plan (step 7b-2) | [expenses-plan.md](expenses-plan.md) |
| Order photos plan (step 7c; plan written and decisions accepted 1 Dec 2026, not started) | [photos-plan.md](photos-plan.md) |
| Web portal extras (owes, web create forms, reports, production, customers, staff; plan written and all decisions taken 1 Dec 2026; D1–D3 + Who owes me OW1–OW7 built (group complete), Create on the web WC1–WC7 built (group complete), Orders O1–O4, morning view M1–M2, reports R1–R6 and production P1–P6 built, customers C1–C6 built (group complete; import Privacy/Terms still PROPOSED), staff S1–S4 built (group complete; J12 not run), expenses E1 built; next sell-gate is order photos) | [web-plan.md](web-plan.md) · [owes](web-owes-plan.md) · [reports](web-reports-plan.md) · [production](web-production-plan.md) · [customers](web-customers-plan.md) · [staff](web-staff-plan.md) |
| Slice status and later work | [needlebase-phases](../needlebase-phases/SKILL.md) |
| How shops are licensed today | [docs/platform-licensing.md](../../../docs/platform-licensing.md) |
| Legal notes (plan prices 18 Nov 2026; customer email Privacy/Terms 26 Nov 2026; Play Store privacy form still pending) | [docs/legal/README.md](../../../docs/legal/README.md) |
| Platform product plans (other repo) | `/home/helmut/Documents/My Projects/platform/.cursor/skills/platform-license-hub/product-plans.md` |
