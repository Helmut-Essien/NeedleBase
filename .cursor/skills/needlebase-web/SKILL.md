---
name: needlebase-web
description: >-
  NeedleBase Razor Pages web app: cookie sign-in, HTTP-only access to the Api
  (no direct SQL), sidebar shell, landing, legal pages, License, WhatsApp
  settings and account deletion. Use when editing Web pages, layouts,
  dashboard, tables, the production board, or HttpClient auth refresh.
---

# NeedleBase Web

## Standing rules

Follow [standing-rules.md](../standing-rules.md) on every change in this repo: back up the file before you edit it, never touch `.vscode`, commit only when the user says "commit" (locally, no push, no amend or rebase, no `--no-verify`), never commit secrets, use `grep` not `rg`, treat Platform and AssetTag as read-only, and ship a clean Release `--no-incremental` build with 0 warnings and all tests passing. Product copy is plain language for tailors, seamstresses, dressmakers and fashion workshop owners — never "sewing shops".

Oversight tool for owners/managers (and limited tailor views). **No DbContext.** All data via Api HTTP.

UI IA/tokens: [needlebase-uiux](../needlebase-uiux/SKILL.md) (sidebar, tables, production board).

## Hard rules

1. **Api:BaseUrl required** — startup should fail if missing. Never hardcode production API hosts.  
2. **Two HttpClients minimum** — `AuthApi` (login/refresh) and `NeedleBaseApi` (bearer + refresh handler).  
3. **Cookie/session** for browser auth; Secure cookies in Production.  
4. **Role-aware nav** — hide Staff/Payments/Reports per [domain](../needlebase-domain/SKILL.md) + uiux IA.  
5. **Offline parity** — do **not** claim full offline like mobile; protect unsaved edits; show sync/pending if local drafts exist.  
6. **Business scope** — send authenticated context; never display cross-business data.  
7. **Auth layout vs app layout** — separate login/register from shell with sidebar.  
8. **Speed** — Server-side pagination/filter for tables; parallel independent API calls with `Task.WhenAll`; defer non-critical dashboard widgets; never download-all-then-filter; keep HttpClients named with sensible timeouts. Full rules: [code-quality-performance](../needlebase-architecture/code-quality-performance.md).  
9. **Inspect before coding** — Follow [engineering-review](../needlebase-architecture/engineering-review.md): inspect first, fix root cause (no parallel workarounds), remove obsolete code, verify with evidence.  

## Tech choice

**Decided: Razor Pages + Bootstrap 5** [code]. Styling via `wwwroot/css/site.css` `--nb-*` variables (see [design-system token map](../needlebase-uiux/design-system.md)). Don't introduce Blazor without a decision.

Either way: page/components call typed HTTP services; business rules stay on Api/Application.

## Shell (from UI skill)

**Built (Slice 6–7, plus licensing, WhatsApp and account deletion):** persistent left sidebar (Dashboard, Production, Orders, Customers, Payments, Staff [Owner/Manager], WhatsApp [Owner/Manager], Activity, License [Owner]); `/Staff`, `/Account/AcceptInvite`, `/Account/Delete`, `/Profile/Password` (authenticated pages other than `/Account/Delete` must live outside `/Account`, which is anonymous by folder convention — Delete is the exception because it must work signed in and signed out). An invite code is shown once on the page that created it — never TempData/URL. S7b: `/Account/ForgotPassword` → `/Account/ResetPassword?email=…&sent=true` (never the code in a URL); Login shows "Forgot password?" only when `IApiAuthService.EmailEnabledAsync()` (cached 5 min); Staff rows with open orders get a "Move N open orders" form (Owner). Password hints/validation come from `PasswordPolicy`. Reports (`/Reports`, Owner/Manager, upgrade prompt on Starter) built in plan step 7b with Spent/Profit/`ProfitNote` (expenses chunk 8). Expenses web UI built (chunk 8): sidebar Expenses, `/Expenses`, `/Expenses/Create`, `/Expenses/Details/{id}`, order-detail expenses card, activity "Open expense" — [expenses-plan.md](../needlebase-plans/expenses-plan.md) §8. **E1 built 8 Dec 2026:** custom From/To, Print, Download CSV, Spent by month. Still planned: a Measurements hub, global search, SyncChip, and plan-limit / upgrade surfaces (see [needlebase-plans](../needlebase-plans/SKILL.md)). Measurements today live on the customer pages.  
**Today:** `_Layout` sidebar from md up, top bar + collapsible menu below md, user name + Sign out, footer Terms, Privacy and Delete account links. Collapse breakpoint for all nav = `md` (768) + `_AuthLayout` for auth/legal. Shared partials: `_PasswordToggleButton`, `_ValidationScriptsPartial`.  
Responsive, tables→cards, states, copy: [web-screens](../needlebase-uiux/web-screens.md), [content-and-states](../needlebase-uiux/content-and-states.md).

Breakpoints: see [handoff](../needlebase-uiux/handoff.md).

## Page pattern (Razor-style)

```csharp
public class IndexModel : PageModel
{
    private readonly HttpClient _api;
    public IndexModel(IHttpClientFactory factory)
        => _api = factory.CreateClient("NeedleBaseApi");

    public async Task OnGetAsync()
    {
        // illustrative: typed API call; pages go through INeedleBaseApi in real code
        Orders = await _api.GetFromJsonAsync<List<OrderReadDto>>("api/orders");
    }
}
```

## Create forms (WC1–WC7, built 2 Dec 2026)

The web can create customers and orders (with deposit), record and void payments and cancel orders — **online-only**, through the same Api rules as phone sync; **measurements stay phone-only** (the web shows them read-only). Detail: [web-plan §5A](../needlebase-plans/web-plan.md); journey J8b ([journeys.md](../needlebase-uiux/journeys.md)) ran the whole desk flow in Chrome.

Form lessons paid for in J8b — all three were invisible to page-model tests (which skip antiforgery) and GET-only render tests:

- **Every POST form must render its own antiforgery token.** `/Orders/New` shipped without one; a real browser submit got the friendly 400. Verify against served HTML (`RenderTests.Every_post_form_carries_an_antiforgery_token`); never hand-add a token in a curl smoke — a token borrowed from another form on the page (e.g. the layout logout form) validates too, and masks the bug.
- **A form mixing handler buttons with a default submit needs a pinned clean action** (`asp-page="/Orders/New"`): after a Mode/Find post the address bar carries `?handler=…`, and an action-less form posts Save to that URL, where the stale handler swallows it.
- **A handler that changes a bound property must clear ModelState** (`ModelState.Remove(nameof(CustomerMode))`), or `asp-for` re-renders the attempted (old) value and the change silently doesn't stick.

## Services to include

- `ApiAuthService` — login, refresh, current user/business (the `AuthApi` client adds the browser IP as X-Forwarded-For via `ForwardClientIpHandler`, so the Api's per-IP limits and login throttle see each visitor; a 429 `LOGIN_THROTTLED` shows the shared `AuthErrorMessages` copy)  
- `TokenRefreshHandler` — cookie-backed bearer refresh  
- Unauthorized → redirect to login (401 only; a 403 is a role answer shown on the page, never a sign-out)  
- `INeedleBaseApi` / `NeedleBaseApi` (Slice 6) — typed calls returning `ApiResult<T>`: Ok, Fail(ApiProblem) or Offline (network/timeout/garbled body). Paging clamped to `PaginationDefaults`; query values trimmed + escaped; ids path-escaped. Pages derive from `AppPageModel` (`PageError`, `IsOffline`, `Loaded`; `Fail()` → login on 401) and render `_PageState` for loading/empty/error/offline. Independent calls run with `Task.WhenAll`.  
- `TokenRefreshHandler`: read the token from `ctx.User` (never `AuthenticateAsync` per call — pages fetch in parallel); refresh + sign-out only inside the per-user lock; retry only connection-refused (never replay a timed-out PATCH/POST). Bare 502/503/504 → `ApiResult.Offline`.  
- `UnauthorizedRedirectHandler` only logs; the page redirects on 401 via `AppPageModel.Fail`.  
- Signed-in Razor pages get `Cache-Control: no-store` (middleware, pages only). `UseForwardedHeaders` is the first middleware. Status-code pages re-execute `/Error?code=` (400 = expired form copy).  
- Paging query key is `p` (Razor Pages reserves `page`); `_Pager` partial + `PagerModel` via `FilterQuery` (web-plan D2). Query text: `QueryText.Normalize`; Accra dates: `FilterDates` / `ReportRules.TryResolveRange` (max 24 months).  
- Role gating: `User.CanSeePayments()` (Owner/Manager) **and** the Api's answer (e.g. dashboard `Money` null) must both allow money. Nav (`_NavLinks`) lists only built pages.  
- Tables use `nb-table nb-table--cards` with `data-label` on each cell (cards below 768px). Status chips: `_StatusChip` partial.  
- Tests: `tests/NeedleBase.Web.Tests` — `FakeApi` for page models; `RenderTests` boots the real app with a test auth scheme to render pages (no network, no data).  
- Api errors are ProblemDetails: read `code`/`detail`/`errors`, map them to page/field messages ([content-and-states §5](../needlebase-uiux/content-and-states.md#5-api-errors-to-user-copy))  
  [code] `ApiAuthService` reads failures via `ApiProblem.ReadAsync` and exposes `LastErrorMessage` (from `AuthErrorMessages`); Login/Register pages show it.  

## Local

```bash
dotnet run --project src/NeedleBase.Api --launch-profile https
dotnet run --project src/NeedleBase.Web --launch-profile https
```

Run **both** processes for local dev.

## Related

- [needlebase-api](../needlebase-api/SKILL.md)  
- [needlebase-architecture](../needlebase-architecture/SKILL.md)  
- **Web portal extras:** [web-plan.md](../needlebase-plans/web-plan.md) — **D1–D3 built** (documents, filter/query helpers, `CanOfficeTools`/`CanShopDisplay`, `_ShowUpsell`); **Who owes me OW1–OW7 built** (`GET api/money/owed`, `OwedIndexes`, `/Money/Owed` list + filters + Print/upsell, reminder drafts + `POST api/money/reminders` + Reminded column, customer statement `GET api/customers/{id}/statement` + `/Customers/Statement/{id}` screen/print page, statement A4 PDF `…/statement.pdf` + owed CSV `GET api/money/owed.csv` with Download PDF/CSV buttons via D1, dashboard "Top owing" card from `GET api/money/owed/top`; OW7 phone owed line on Customer detail built 2 Dec 2026 — Who owes me OW1–OW7 complete); **Create on the web WC1–WC7 built 2 Dec 2026** (typed write methods on `INeedleBaseApi` — create/update customer, email consent, create order, record/void payment; `ClientIds` hidden-id helper, `ApiProblemExtensions` field errors + `AppPageModel.FailForm`, `WriteAccess` read-only gate; `/Customers/New` + `/Customers/Edit/{id}` forms on shared `CustomerFormModel` with duplicate-phone warning and consent ticks, `/Customers/Details/{id}` is the C2 customer page (built 8 Dec 2026); `/Orders/New` desk form — customer pick or inline create, garment rows (`order-lines.js` enhances add/remove + live totals; server handlers work without it), measurement-profile pick, deposit with on-page retry; all roles create with prices (phone parity), deposit Owner/Manager only; `/Payments/Record?orderId=` record-payment form — balance prefilled, over-balance/future-date copy per web-plan §5A.3, client-id replay-safe, read-only + Tailor gates, success state with WhatsApp receipt (`PaymentReceiptShare` text; shop phone omitted on web) and PDF receipt download via `GET api/payments/{id}/receipt.pdf` — Workshop+ (`PdfReceipts` entitlement, Starter 403), buttons on order details, owed rows and customer page); `/Payments/Void?paymentId=&orderId=` void confirm (WC5 — plan copy, optional reason, stale guard; links from order details and the payments list) and a **Cancel order** confirm card on order details (Cancelled removed from the status picker); WC6 hardening: friendly "changed on another device" conflict copy on every edit surface (void page maps STALE too), `WebCreatedPullTests` prove web-created rows arrive on phone pulls, form posts measured p95 ≤ 40 ms vs the 500 ms budget); WC7 (docs + J8b browser journey) built 2 Dec 2026; **Orders O1–O2 built 3 Dec 2026** (filters and print) and **O3 built 7 Dec 2026** (`/Orders` tick boxes, confirm, then `POST api/orders/bulk/status` and `bulk/assignee`; Workshop+ Owner/Manager; Starter sees the existing print upsell; `order-bulk.js` updates the count only); **O4 built 7 Dec 2026** (Download CSV beside Print on `/Orders`, the current filters, `GET api/orders.csv`, Paid and Balance for Owner/Manager only, a read-only shop can still download); **morning view M1–M2 built 7 Dec 2026** (`/Dashboard` due today, overdue and ready to collect from the one summary call; fittings are not on the page; Starter sees the Workshop note instead of ready to collect; Top owing stays on the summary for Owner/Manager; the same day the money hero moved above the lists and New order was added beside the title); **reports R1–R6 built 7 Dec 2026** (`/Reports` month tab unchanged; `/Reports/Range` any period up to 24 months, SVG charts with a numbers table, Download PDF and Accountant pack ZIP; `CanReports`, Starter sees the existing reports upsell, Tailor sees no numbers); production P1–P6 built (`/Production` board with pieces and fitting badges, `/Production/Calendar`, `/Production/Workload`, `/Orders/JobSheet`; shop display P6 8 Dec 2026: `/Settings/ShopDisplay`, `/Production/Display?token=`); customers C1–C6 built (list, customer page, regulars, import API and wizard, docs/legal flag/J11; import Privacy/Terms still PROPOSED); staff S1–S4 built 8 Dec 2026 (`/Staff/Overview` Right now + Who can do what + Finished + CSV + workload balance; group complete, J12 not run); **expenses extras E1 built 8 Dec 2026** (`/Expenses` custom From/To ≤24 months, Print + Download CSV via `GET api/expenses.csv`, Totals by category for print, Spent by month `<details>`; Workshop+ `OfficeTools` for Print/CSV; Starter stays on the expenses upgrade card). Order photos — [photos-plan.md](../needlebase-plans/photos-plan.md), not started. Don't describe unbuilt features as existing.

## Activity (22 Oct 2026)

- `/Activity` (Owner/Manager; nav link via `User.CanSeeActivity()`): filters person/kind/from/to/words + hidden `order`/`customer`, `p` paging, 50 per page, `_ActivityItem` partial with a no-JS `<details>` for field changes.
- Order detail loads the last 20 entries in parallel (History panel, “See all” → `/Activity?order=`); a failed history call only hides the panel. Customers list has a History link (`/Activity?customer=`).
- Both HttpClients send `X-NeedleBase-Client: web`; the Api client also forwards the browser IP (`ForwardClientIpHandler`).


## Front-end performance and security rules
See `needlebase-uiux/web-screens.md` § "Web front-end rules": same-origin assets only, CSP-safe (no inline script/style), `asp-append-version` + `defer` on every asset, double-submit guard via `site.js` `data-pending-text`, AA contrast tokens. Note: in Development `MapStaticAssets` sends `no-cache` and uncompressed files, so measure page weight on a publish build.

## Web UI v4 (22 Oct 2026)

- Design: Material structure + soft UI, tokens/components in `site.css` (v4 block); spec in `needlebase-uiux/design-system.md` § Web v4 and `web-screens.md` § v4. Desktop layout (decided 7 Dec 2026): white cards, tables, filters and board columns are in `site.css` (`--nb-shadow-card` on `#EEF2EF`). `.nb-main` fills the area beside the sidebar, with 2rem side padding from 1200px, and it is a container: morning lists stay two columns, the board goes to five only at 75rem. From 768px only the search or words field in a filter bar grows. The dashboard money hero spans the page above the two morning columns, and New order is beside the title. On Orders, search, assignee and sort stay on the bar; dates, totals, status and the balance ticks sit under More filters. The customer list, the customer page, Regulars and Import are built (C1–C6, 8 Dec 2026, [web-screens.md § Customers](../needlebase-uiux/web-screens.md#customers-designed-7-dec-2026)). Printed pages and office PDFs leave out the licence banner and status pills; table cells wrap. See design-system.md § Documents and print.
- `_Layout`: one `<aside id="nb-drawer" class="nb-sidebar">` = desktop sidebar (≥768) and mobile off-canvas drawer (<768) opened by the app-bar hamburger (`data-nb-drawer-open`, `href="#nb-drawer"` no-JS fallback). Drawer JS (focus trap, Escape, scrim, scroll lock, focus return) is in `site.js`. **Bootstrap JS removed**; don't add `data-bs-*` components back.
- Dashboard status bar is an SVG (`viewBox="0 0 total 1"`, `<rect width=count>`) because inline `style` is blocked by CSP.
- Keep: read-only except order status and the Owner/Manager order edit (below), tailors don't see payments, no notifications bell, antiforgery, double-submit guard, Terms/Privacy in footer.

- Audit 23 Oct 2026: transparent logo `needlebase-logo-clear.png` is the only web logo (favicon + apple-touch icon derived from its NB mark); error `#B42318`/warning `#9A4406`/focus `#247A2B` tokens for the soft surface; forced-colours + print CSS; drawer makes the page `inert` and pins the body; `AppPageModel.CanRetry` hides "Try again" on 403/404; card tables carry explicit ARIA table roles; dead pre-v4 CSS and `_Layout.cshtml.css` rules removed. Render tests cover drawer markup, no inline `style`, no Bootstrap JS, tailor sees no money copy.

## Order edit + measurement snapshot (23 Oct 2026)

- Product decision changed: Owners/Managers edit orders on the web at `/Orders/Edit/{id}` (`EditModel`, PUT `api/orders/{id}` via `INeedleBaseApi.UpdateOrderAsync`): due date, order notes, each garment's quantity/price/notes, remove a garment (checkbox), add one garment per save. `WebUser.CanEditOrders()` gates the Edit button; the page returns 403 to Tailors and the Api refuses them too (`ORDER_EDIT_FORBIDDEN`).
- Locked (Collected/Cancelled) shows a message instead of the form. Stale (`BaseModified`) reloads the latest order with `EditModel.StaleMessage`. Total below paid → `ORDER_TOTAL_BELOW_PAID` (409) shown as friendly copy. Prices use the phone's cedi rules (`ParseMoney`: "1,250.50", "GH₵ 150", "10,50" = 10.50; "1.000" and minus refused).
- Order details: each garment is a `.nb-line` card with a read-only `.nb-measure` block (values, "Taken {date}" / "Saved with this order (date not recorded)") or "No measurements saved with this order" plus a link to the customer's current measurements. Tailors see measurements (no money added).
