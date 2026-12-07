# Web Key Screens

Oversight and management tool. Persistent sidebar, denser data, keyboard-friendly. Same identity as mobile.

**Built today [code]:** Razor Pages `Account/Login`, `Account/Register`, `Account/Logout`, `Account/Delete` (signed-in form; signed-out instructions to email or WhatsApp), `Account/ForgotPassword` + `Account/ResetPassword` (S7b; the Login link shows only when email is configured), `Index` (marketing landing), `Terms`, `Privacy`, `Error`, plus `Production`, `Orders/Index`, `Orders/Details` (status change is the only web write), `Payments`, `Customers`, `Staff`, `Activity`, `Settings/License`, `Settings/WhatsApp`, with `_AuthLayout` (auth card 448px, system font, no CDN) and `_Layout` (left `.nb-sidebar` from md 768 up; below md a top bar with a collapsible menu; skip link; footer Terms, Privacy and Delete account). Shared partials: `_PageState` (error + Try again), `_StatusChip`, `_Pager`, `_ActivityItem`, `_NavLinks`, `_PasswordToggleButton`. Sections below still marked **[planned]** are not built.

## Responsive rules [rec]

| Width | Layout |
|-------|--------|
| <768 | Top app bar + collapsible off-canvas drawer nav; **tables become cards** (one card per row: primary line, secondary line, trailing status/amount, tap → detail); filters in an offcanvas; sticky primary action at the bottom |
| 768–1199 | Persistent 240px sidebar (labels kept); tables keep 4–5 key columns (hide secondary columns with `d-none d-lg-table-cell`) |
| ≥1200 | Full sidebar + full tables; optional split detail |

Many owners will open the web app **on a phone**, so the <768 layout is a first-class case. Money columns right-aligned, tabular figures. Page `max-width` 1200–1440.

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

## Dashboard

Operational focus (no vanity metrics):

- Active & overdue orders  
- Upcoming fittings/deliveries (calendar strip)  
- Outstanding balances  
- Recent payments  
- Production workload by status (counts + link to board)  
- Recent activity  
- Quick actions: New order, Add customer, Record payment  

SyncChip always visible in top bar.

---

## Customers & measurements

| View | Behaviour |
|------|-----------|
| Customers table | Search, phone, open orders, balance; pagination |
| Customer detail | Tabs: Overview · Measurements · Orders · Payments · Notes & Images |
| Measurements | Large-screen form: multi-column sections; history compare side-by-side; templates |
| Actions | Create order, record payment, invite-related n/a |

---

## Orders

| View | Behaviour |
|------|-----------|
| Table | Filters: status, due date, customer, staff; sort; pagination |
| Detail | Full order; status; assignment; payment ledger; measurement snapshot read-only with edit link |
| Bulk | Where useful (e.g. assign, status) — confirm first; no silent financial bulk |

Status chips: colour + text + icon.

---

## Production board

- Columns by status: New | Cutting | Sewing | Fitting | Ready (| Collected optional archived)  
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

- Invitations (pending/accepted)  
- Role assignment with plain-language permission summary  
- Profiles; order assignment counts  
- Owner language: “Manager runs the shop day to day. Tailors see work assigned to them.”

---

## Settings & licence

- Business profile  
- Units, currency (GHS default)  
- Notification preferences  
- **License (built):** the Owner attaches a licence key and sees status on `Settings/License`. Usage meters and upgrade prompts are decided but **not built** (see [needlebase-plans](../needlebase-plans/SKILL.md)).  
- Sync diagnostics + link to pending/conflicts  
- A lapsed shop becomes read-only and can still export (export itself is not built yet). See [offline-sync.md](offline-sync.md).

---

## Planned screens (web portal extras — decided 1 Dec 2026; Who owes me group built)

See [web-plan.md](../needlebase-plans/web-plan.md) and [information-architecture.md](information-architecture.md#planned-web-additions-decided-1-dec-2026-d1d3--who-owes-me-list-built). **The whole Who-owes-me group is built** (OW1–OW6, 2 Dec 2026): `/Money/Owed` list + filters + Print (OW2), reminder drafts with the "Reminded" column (OW3), the customer statement screen/print page (OW4), statement A4 PDF + owed CSV downloads (OW5), and the dashboard "Top owing" card (OW6) — a "Top owing" list on `/Dashboard` (Owner/Manager only) with name, order count, age bucket in words, "Collected, not paid" chip and amount, each row opening Who owes me filtered to that customer, plus "See all who owes me". The other rows below stay planned. Each follows the rules below (server-rendered, strict CSP, nonce'd script files only, SVG charts, print stylesheet, ≥ 1024 / 768 / < 768 px layouts).

| Screen | Key states and copy source |
|--------|----------------------------|
| Who owes me + customer statement + dashboard Top owing (all built) | [web-owes-plan.md](../needlebase-plans/web-owes-plan.md) §5–§6 |
| New order, New/Edit customer, Record payment, Void payment, Cancel order (online-only) | [web-plan.md](../needlebase-plans/web-plan.md) §5A.2–§5A.3 |
| Orders filters + bulk bar (built); morning view on Dashboard (M1–M2 built 7 Dec 2026: due today, overdue, fittings today, ready but not collected, top owing) | web-plan §5–§6 |
| Reports → Any period (R1–R6 built 7 Dec 2026: charts, PDF, accountant pack) | [web-reports-plan.md](../needlebase-plans/web-reports-plan.md) |
| Production calendar, workload, job sheets (P1–P5 built 7 Dec 2026); shop display not started | [web-production-plan.md](../needlebase-plans/web-production-plan.md) |
| Customer details, Regulars / Not seen lately, Import wizard | [web-customers-plan.md](../needlebase-plans/web-customers-plan.md) |
| Team overview | [web-staff-plan.md](../needlebase-plans/web-staff-plan.md) |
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
| Dashboard | 4 raised metric cards with inset icon chips (Active, Overdue → warning colour, Due 7d, Fittings 7d); Money grid 1.4fr/1fr/1fr with the **Left to collect** hero (green left bar, 40px green figure, "View payments →"); Due next list or inset empty state; By status card with inset segmented bar (SVG, CSP-safe) + dot rows (non-zero rows inset, bold green count); Recent payments with inset icon chips (owner/manager only) |
| Production | Segmented control (Everyone / Assigned to me); raised columns with inset wells holding raised cards; overdue = warning left border |
| Orders / Customers / Payments | Raised filter panel with inset inputs; raised table; <768 each row is a raised card with `data-label` captions |
| Order details | Back link, title + status chip; 1.4fr/1fr grid of raised cards (Details + View customer, Garments as `.nb-line` cards with inset `.nb-measure` snapshot · Status form, Payments incl. voided struck-through, History); Edit order button (Owner/Manager) |
| Order edit | Same grid: Garments card with one `.nb-edit-line` fieldset per garment + Add a garment; Details card (due date, notes), Total card (current total, already paid); filled Save + outline Cancel |
| Activity | Filter panel; raised list; `<details>` opens as an inset well |
| Terms/Privacy | Raised reading card, 52rem max |
| Error/404/403 | Centred raised card with icon chip and one primary action |
