# NeedleBase Information Architecture

How the phone app and the website are organised: tabs, sidebar, roles and main journeys.

## Domain entities (shared)

```
Business (workspace)
├── Staff / Invitations (Owner, Manager, Tailor)
├── Customers
│   ├── Measurement profiles (+ garment templates, history)
│   ├── Reference images & notes
│   └── Orders
│       ├── Garment line items (snapshot measurements, style images, notes)
│       ├── Production status & assignments
│       ├── Fitting / delivery dates
│       └── Payments (deposits, instalments) → Receipts
└── Settings (units, currency GHS, notifications, licence, sync)
```

**Order statuses (main flow):** New → Cutting → Sewing → Fitting → Ready → Collected (UI label for Ready: **Ready to collect**; colours/icons in [content-and-states.md](content-and-states.md#6-status-names-and-colours))  
**Side statuses:** Cancelled, Overdue (flag on due date; do not clutter primary chip set)

---

## Mobile navigation map

### Shell

```
┌─────────────────────────────────────┐
│  Top: greeting / title + SyncChip   │
│  Content                            │
├─────────────────────────────────────┤
│ Home | Customers | Orders | Payments│ More │
└─────────────────────────────────────┘
```

| Tab | Purpose | Primary children | Tab icon (MauiIcons) | Built? |
|-----|---------|------------------|----------------|--------|
| **Home** | “What do I need to do today?” | Due/overdue, ready for collection, balances, recent activity, quick actions | `Home` | ✓ (Slice 2) |
| **Customers** | Find & manage people | List → Profile (Overview, Measurements, Orders, Images/Notes) → Add/Edit | `People` | ✓ |
| **Orders** | Daily production work | List/filter → Detail → Status update; Create multi-step | `ReceiptLong` | ✓ (Slice 3) |
| **Payments** | Money in | Balances, record payment, history, receipt share | `Payments` | [code] Slice 5 (Owner/Manager only) |
| **More** | Secondary | Sync details, Change password, Delete account, Terms, Privacy, Check for updates, Staff*, WhatsApp settings*, **Money**† (Monthly reports, Expenses) | `Menu` | Built as listed. A License / plan-usage page is not built on the phone. Measurements stay under Customers, not as a More shortcut. |

†Money card: Owner/Manager only (Tailors never see it). On Starter, trial or Free the rows stay visible and tapping explains the upgrade ("Expenses come with the Workshop and Production plans…").

Tab icons: MauiIcons.Material on Shell tabs — [tab-icons.md](../needlebase-mobile/tab-icons.md).

\*Staff only if business has staff or Owner/Manager opted in — solo: omit or show “Invite helper” soft entry.

**Primary action:** New order is a page action on Home, Orders and a customer page. There is no FAB.

### Auth & onboarding (pre-shell)

```
Welcome
├── Sign up → Verify → Business profile setup → Offline explainer → Home
├── Log in → Home (or Accept invite → role-limited Home)
└── Password recovery  (Login shows the link when email is configured)
```

There is no free trial. Registering a cloud shop uses a licence key when Platform requires one. A Free phone-only mode with no account is decided but **not built** (see [needlebase-plans](../needlebase-plans/SKILL.md)).

Offline explainer: one screen — “Works without internet. Saves on this device. Syncs when you’re back online.”

**Mobile chrome:** single source is [needlebase-mobile hard rule 14](../needlebase-mobile/SKILL.md).

### Mobile screen inventory

| Area | Screens |
|------|---------|
| Auth | Welcome, Sign up, Login, Forgot password, Invite accept |
| Setup | Business profile, Units/currency, Offline explainer, Free on this phone (not built) |
| Home | Dashboard |
| Customers | List, Add/Edit, Profile tabs |
| Measurements | Template picker, Entry form, History compare, Linked from customer/order |
| Orders | List, Create (steps), Detail, Status sheet, Calendar (fitting/delivery) |
| Payments | List/balances, Record payment, Receipt preview |
| More | Staff list/invite/roles*, Settings, Sync details, Money → Monthly reports, Expenses (list by month or order → Record expense → Expense detail / void), License / plan usage (not built on the phone) |
| System | Empty, loading, error, conflict resolve, licence read-only banner (built) |

### Role-filtered mobile nav

| Item | Owner | Manager | Tailor |
|------|-------|---------|--------|
| Home | ✓ full | ✓ full | ✓ assigned-focused |
| Customers | ✓ | ✓ | ✓ relevant only |
| Orders | ✓ | ✓ | ✓ assigned |
| Payments | ✓ | ✓ | ✗ or view-only if policy allows (default: hide record) |
| More → Staff | ✓ | ✓ | ✗ |
| More → Money (Monthly reports, Expenses) | ✓ | ✓ | ✗ |
| Order detail → Expenses for this order | ✓ | ✓ | ✗ |
| More → Settings / License | ✓ | limited | profile + sync only |
| New order | ✓ | ✓ | per permission (default ✓ if assigned work model allows create) |

Default MVP: Tailor can update production status; cannot manage staff or the License page; payment recording Owner/Manager only unless Owner enables.

---

## Web navigation map

Sidebar **[code]**: Dashboard · Production · Orders · Customers · Payments* · Reports* · Expenses* · Staff* · WhatsApp* · Activity* · License (Owner). Measurements live on the customer pages (no Measurements nav item). Reports and Expenses are Owner/Manager only; on Starter/trial/Free they show the upgrade message. Top bar: business name, user, Sign out (no SyncChip or global search). Staff stays visible for a solo Owner so the invite entry point is reachable. \*Role-filtered.

| Nav item | Purpose |
|----------|---------|
| **Dashboard** | Morning lists (due today, overdue, ready to collect), Left to collect full width, by status. No fittings. The summary cards come off ([web-screens.md § Dashboard](web-screens.md#dashboard-decided-7-dec-2026)). `site.css` still shows the cards |
| **Customers** | List, then one customer page (no tabs). Designed 7 Dec 2026 in [web-screens.md § Customers](web-screens.md#customers-designed-7-dec-2026): title row, short filter bar, Last visit and Orders, Owes for an owner or manager. The page is two columns from 1024px. What is built is the search list and the contact card. No customer photo (decided 1 Dec 2026, [photos-plan.md](../needlebase-plans/photos-plan.md)); order photos are planned on orders |
| **Measurements** | Cross-customer measurement work + templates; deep link from customer |
| **Orders** | Filterable table; detail; bulk useful actions |
| **Production** | Board grouped by status; assignment; fitting/delivery calendar |
| **Payments** | List, balances, receipts; simple outstanding/revenue summary |
| **Staff** | Invite, roles, profiles, assignments |
| **Reports** | Monthly summary: money in, spent, profit or loss (not full accounting); "See expenses" opens the month's expenses |
| **Expenses** | Money out by month, category or order; record an expense; detail with void (kept in the records) |
| **Settings** | Business, units, currency, notifications, licence (usage meters not built on the phone), sync diagnostics |

### Web additions (decided 1 Dec 2026; D1–D3, Who owes me and web create built)

From [web-plan.md](../needlebase-plans/web-plan.md). **Built and planned mix** — only describe built pieces as existing (Who owes me OW1–OW7 and web create WC1–WC7 are built; the remaining rows below are not). Rule: counter/offline work stays on the phone; **the web can create and record, but is online-only; measurements are phone-only** — edited only on the phone, shown read-only on the web. **Activity is web-only on purpose** (a review task). Plan gates: **Starter** = viewing, create forms, import, Who owes me + reminder drafts, board basics; **`OfficeTools`** (Workshop, Production) = printable/exportable layouts and the office extras; **`ShopDisplay`** (Production) = shop TV view.

| Planned item | Where | Who | Plan | Doc |
|--------------|-------|-----|------|-----|
| **Who owes me** (`/Money/Owed`) — **built** (list, reminder drafts, statement at `/Customers/Statement/{id}`, statement PDF, owed CSV, dashboard Top owing, phone owed line) | Sidebar under Payments | Owner/Manager | List Starter+ (Print needs `OfficeTools`); reminder drafts Starter+; statement/CSV `OfficeTools` | [web-owes-plan.md](../needlebase-plans/web-owes-plan.md) |
| **New order** (`/Orders/New`), **New/Edit customer** (`/Customers/New`, `/Customers/Edit/{id}`), **Record payment**, void payment, cancel order — **built (WC1–WC7; journey J8b run 2 Dec 2026)** | Buttons on Orders, Customers, Order details, Who owes me, customer page | Payments: Owner/Manager; orders/customers per API role rules (to verify vs phone) | Every paid plan | [web-plan.md §5A](../needlebase-plans/web-plan.md) |
| **Customer details** (`/Customers/Details/{id}`), Regulars / Not seen lately (`/Customers/Insights`), **Import** (`/Customers/Import`). Screen design 7 Dec 2026. Not tabs. Regulars and Import are not sidebar items | Customers | Details: all (money for Owner/Manager); insights + import Owner/Manager | Details + import Starter+; insights `OfficeTools` | [web-customers-plan.md](../needlebase-plans/web-customers-plan.md) · [web-screens.md § Customers](web-screens.md#customers-designed-7-dec-2026) |
| Orders filters, bulk status/assign, Orders CSV | Orders | Bulk Owner/Manager | Filters Starter+; bulk/CSV `OfficeTools` | web-plan §5 |
| Morning view (Dashboard: due today, overdue, ready not collected, top owing; fittings removed 7 Dec 2026) | Dashboard | All (money blocks Owner/Manager) | Basic Starter; ready list `OfficeTools` | web-plan §6 |
| **Reports — Any period** tab, charts, report PDF, accountant pack | Reports | Owner/Manager | `CanReports` (Workshop+) | [web-reports-plan.md](../needlebase-plans/web-reports-plan.md) |
| **Production calendar** (`/Production/Calendar`), **Workload** (`/Production/Workload`), job sheets, board improvements | Production | Workload Owner/Manager | Board basics Starter; calendar/workload/job sheets `OfficeTools` | [web-production-plan.md](../needlebase-plans/web-production-plan.md) |
| **Shop display** (token link on a TV) — **built 8 Dec 2026** | Sidebar **Shop display** → `/Settings/ShopDisplay`; TV opens `/Production/Display?token=` (no sidebar) | Owner/Manager create & revoke; TV is anonymous with the link | `ShopDisplay` (Production); upsell otherwise | [web-production-plan.md](../needlebase-plans/web-production-plan.md) · [web-screens.md § Shop display](web-screens.md#shop-display-designed-8-dec-2026) |
| **Team overview** (`/Staff/Overview`). Screen design 8 Dec 2026. Not tabs — three links (Right now, Finished, Who can do what). Not a sidebar item; link beside Staff title | Staff | Owner/Manager | Right now + permissions Starter+; Finished/balance `OfficeTools` | [web-staff-plan.md](../needlebase-plans/web-staff-plan.md) · [web-screens.md § Team overview](web-screens.md#team-overview-designed-8-dec-2026) |
| Expenses date range + CSV + print (E1 built 8 Dec 2026) | Expenses | Owner/Manager | Workshop+ (`CanReports` + CSV/Print `OfficeTools`) | web-plan §7.1 · web-screens Expenses |

### Web responsive nav

The sidebar breakpoint stays 768px. `.nb-main` fills the area beside the sidebar, with 2rem side padding from 1200px, and column counts for the morning lists, the board and the report tiles follow that column (in `site.css`). See [design-system.md § Desktop layout](design-system.md#desktop-layout-decided-7-dec-2026).

| Width | Behaviour |
|------------|-----------|
| `.nb-main` content from 75rem | Sidebar 17rem. Two morning columns. Board up to five columns, each at least 14rem. Report tiles in one row. Main column fills the rest of the window, 2rem padding each side |
| `.nb-main` content under 75rem, window at least 768px | Sidebar 15rem until the window is 1200px, then 17rem. Two morning columns. Board in three columns. Report tiles two across |
| Window under 768px | Top app bar + off-canvas drawer. Stacked lists. Tables become cards. No bottom nav on the web |

**Current code:** web `_Layout` has the left sidebar from `md` (768) up (Dashboard, Production, Orders, Customers, Payments, Activity) and below 768 a top app bar whose hamburger opens the same sidebar as an off-canvas drawer (see web-screens.md § App shell); footer links Terms/Privacy. Remaining sidebar items are planned.

### Role-filtered web nav

| Item | Owner | Manager | Tailor |
|------|-------|---------|--------|
| Dashboard | ✓ | ✓ | ✓ limited (own work) |
| Customers | ✓ | ✓ | ✓ relevant |
| Measurements | ✓ | ✓ | ✓ as needed for orders |
| Orders | ✓ | ✓ | ✓ assigned |
| Production | ✓ | ✓ | ✓ own columns/cards |
| Payments | ✓ | ✓ | ✗ (default) |
| Staff | ✓ | ✓ | ✗ |
| Reports | ✓ | ✓ | ✗ |
| Expenses | ✓ | ✓ | ✗ |
| Settings | ✓ full | ops prefs | account + sync |

---

## Cross-links (both platforms)

| From | To |
|------|----|
| Customer | New order, measurements, payment, history |
| Order | Customer, measurement snapshot, payments, assign staff, receipt |
| Payment | Order, customer, receipt |
| Home/Dashboard tiles | Filtered Orders / Payments lists |
| Sync chip | Sync details (pending, retry, conflicts) |
| Licence status banner | Plan / renew (never blocks login). The lapse banner is built; usage meters are not |

## Empty-state destinations

Every list (Customers, Orders, Payments, Staff, Production columns) offers one clear CTA aligned to the workflow (e.g. “Add your first customer”, “Create order”).
