# NeedleBase Design System

Colour, type, spacing and component tokens for the phone app and the website. The source of truth is the code (`Colors.xaml` and `wwwroot/css/site.css`).

Parent brand: HelmutCode. Product: NeedleBase. Use supplied logo unchanged.

## Colour tokens

### Brand

| Token | Hex | Use |
|-------|-----|-----|
| `color.brand.primary` | `#2E9E36` | Primary buttons, active nav, positive states, key highlights |
| `color.brand.primaryDark` | `#247A2B` | Hover / pressed |
| `color.brand.primaryLight` | `#E8F5E9` | Soft backgrounds, selected rows/chips |
| `color.brand.charcoal` | `#202A32` | Headings, primary text, strong nav |
| `color.brand.charcoalSoft` | `#2D3A43` | Secondary dark elements |

### Neutrals & surfaces

| Token | Hex | Use |
|-------|-----|-----|
| `color.bg.app` | `#F4F6F5` | App / page background |
| `color.bg.surface` | `#FFFFFF` | Cards, sheets, panels |
| `color.border.default` | `#DDE3DF` | Dividers, card borders, inputs |
| `color.border.strong` | `#C5CDC8` | Emphasised borders |
| `color.text.primary` | `#202A32` | Body / titles |
| `color.text.secondary` | `#5B656B` | Supporting copy |
| `color.text.tertiary` | `#8A949A` | Placeholders, meta |
| `color.text.onPrimary` | `#FFFFFF` | Text on green buttons |

### Semantic

| Token | Hex | Use |
|-------|-----|-----|
| `color.semantic.success` | `#2E9E36` | Success (same as primary) |
| `color.semantic.warning` | `#D97706` | Warning, Fitting stage |
| `color.semantic.error` | `#DC2626` | Errors, destructive |
| `color.semantic.info` | `#2563EB` | Informational |
| `color.semantic.errorLight` | `#FEE2E2` | Error/overdue tint background (`SemanticErrorLight`) |
| `color.semantic.overdue` | `#B91C1C` | Overdue badge text/icon (`SemanticOverdue`) |

### States

| Token | Value | Use |
|-------|-------|-----|
| `color.focus.ring` | `#2E9E36` | Focus outline |
| `color.disabled.bg` | `#E8ECEA` | Disabled controls |
| `color.disabled.text` | `#5B656B` | Disabled labels (was `#A0A8AD` — 2.4:1 on white, unreadable; code uses `Gray600`) |
| `color.overlay` | `rgba(32, 42, 50, 0.5)` | Modal scrim |

### Token to code map

The source of truth is the code. Keep this table in sync with it.

| Token | Mobile `Resources/Styles/Colors.xaml` | Web `wwwroot/css/site.css` |
|-------|----------------------------------------|----------------------------|
| brand.primary `#2E9E36` | `Primary` | `--nb-brand-primary` |
| brand.primaryDark `#247A2B` | `PrimaryDark` | `--nb-brand-primary-dark` |
| brand.primaryPressed `#1D6B23` | `PrimaryPressed` | `--nb-brand-primary-pressed` |
| brand.primaryLight `#E8F5E9` | `PrimaryLight` | `--nb-brand-primary-light` |
| charcoal / text.primary `#202A32` | `Charcoal` (= `Gray950`) | `--nb-charcoal` |
| charcoalSoft `#2D3A43` | `Gray900` | — |
| bg.app `#F4F6F5` | `AppBackground` (= `Gray100`) | `--nb-bg-app` |
| disabled.bg `#E8ECEA` | `Gray200` | — |
| border.default `#DDE3DF` | `Gray300` | `--nb-border` |
| border.strong `#C5CDC8` | `Gray400` | — |
| text.tertiary `#8A949A` | `Gray500` | `--nb-text-tertiary` |
| text.secondary `#5B656B` | `Gray600` | `--nb-text-secondary` |
| semantic.warning / error / info | `SemanticWarning` / `SemanticError` / `SemanticInfo` | `--nb-warning` / `--nb-error` / — |

Never invent keys (`Ink`, `Slate`, `Brand` do **not** exist). Add a token in Colors.xaml/site.css first, then here.

### Contrast (measured, WCAG 2.x)

| Pair | Ratio | Verdict |
|------|-------|---------|
| `#202A32` / `#5B656B` on white | ≥5.9:1 | Body, secondary, placeholder, disabled text ✅ |
| `#247A2B` (PrimaryDark) on white | 5.39:1 | **Use for text links** ✅ |
| `#DC2626` on white | 4.83:1 | Error text ✅ |
| White on `#247A2B` (filled button) | 5.39:1 | **Primary button fill** ✅ |
| White on `#1D6B23` (pressed/hover) | 6.6:1 | Pressed/hover fill ✅ |
| `#2E9E36` on white / white on `#2E9E36` | 3.47:1 | Icons, selected tab, checkbox, accents, borders only — **not** text, links or button fills |
| `#8A949A` (Gray500) on white | 3.1:1 | Non-text UI only (unselected tab icon, meta ≥18px); never body text or placeholder. Web uses `#69737A` (4.7:1) for `--nb-text-tertiary` because it carries meta/footer text |
| `#DDE3DF` on white | 1.3:1 | Decorative borders only — never text, never sole state signal |

Decision (resolved): filled primary buttons use `PrimaryDark`, with pressed/hover `PrimaryPressed`. Mobile: global `Button` style in Styles.xaml (Pressed VisualState); buttons must **not** set `BackgroundColor="{StaticResource Primary}"`. Web: `.nb-btn-primary` / `.btn-primary` in site.css.

**Rules:** Green = primary actions + positive feedback. Charcoal = hierarchy. White cards on `#F4F6F5`. Always pair colour with text or icons. Maintain WCAG AA.

---

## Typography

**Family:** system UI sans on web (no web-font download: patchy networks, CSP same-origin). Mobile: Inter/OpenSans as bundled.

| Token | Size / line | Weight | Use |
|-------|-------------|--------|-----|
| `type.display` | 28 / 34 | 700 | Rare hero (Welcome) |
| `type.h1` | 24 / 32 | 700 | Page titles (web) |
| `type.h2` | 20 / 28 | 600 | Section titles |
| `type.h3` | 17 / 24 | 600 | Card titles, mobile titles |
| `type.body` | 15 / 22 | 400 | Default body (mobile 16 / 24 ok) |
| `type.bodyStrong` | 15 / 22 | 600 | Emphasised body |
| `type.caption` | 13 / 18 | 400 | Meta, timestamps |
| `type.overline` | 11 / 14 | 600 | Uppercase labels (use sparingly) |
| `type.numeric` | tabular nums | 500–600 | Measurements, money |

Currency format (GHS): `GHS 150.00` or `GH₵150.00` — pick one and stay consistent (prefer `GH₵` in UI, `GHS` in receipts if needed).

---

## Spacing & layout

**Base unit:** 4px.

| Token | Value |
|-------|-------|
| `space.1` | 4 |
| `space.2` | 8 |
| `space.3` | 12 |
| `space.4` | 16 |
| `space.5` | 20 |
| `space.6` | 24 |
| `space.8` | 32 |
| `space.10` | 40 |
| `space.12` | 48 |

| Context | Padding |
|---------|---------|
| Mobile screen horizontal | 16 |
| Mobile card padding | 16 |
| Web content width | `.nb-main` fills the area beside the sidebar (7 Dec 2026). See [Desktop layout](#desktop-layout-decided-7-dec-2026) |
| Web page padding | 2rem each side from 1200px. 768–1199px stays 1.5rem. Under 768px stays 1rem |
| Form field gap | 12–16 |
| Section gap | 24 |

---

## Radii & elevation

| Token | Value | Use |
|-------|-------|-----|
| `radius.sm` | 8 | Inputs (mobile `RoundRectangle 8`, web inputs 8px), chips |
| `radius.md` | 10–12 | Buttons 10 (mobile `CornerRadius="10"`, `.nb-auth-submit`); cards 12 (Home cards, web auth card) |
| `radius.lg` | 14 | Sheets, modals |
| `radius.full` | 999 | Avatars only — avoid pill-everything |

**Elevation:** Prefer 1 subtle shadow or 1px border — not stacked shadows.

| Token | Value |
|-------|-------|
| `shadow.card` | `0 1px 2px rgba(32,42,50,0.06)` |
| `shadow.sheet` | `0 8px 24px rgba(32,42,50,0.12)` |

Avoid: neon glow, heavy multi-layer shadows, excessive gradients, decorative clutter.

---

## Iconography

- Style: outlined, 1.5–2px stroke, rounded joins; 20–24px default tap icon.
- Status icons required with colour (sync, order status, payment method, warning).
- Do not rely on colour alone.

Suggested set (Lucide / Material equivalents): Home, Users, ClipboardList, Wallet, MoreHorizontal, Plus, Search, Cloud/CloudOff, RefreshCw, Check, AlertTriangle, X, Chevron, Calendar, Scissors, Shirt, UserPlus, Settings, Receipt.

### Mobile icons (implementation)

MauiIcons.Material only, always sized (tabs 22 · in-field 21 · actions 24 · empty states 48). Single source: [tab-icons.md](../needlebase-mobile/tab-icons.md).

---

## Component library

### Buttons

| Variant | Style | When |
|---------|-------|------|
| Primary | Fill `#247A2B` (`PrimaryDark`), pressed `#1D6B23`, text white | Main CTA (Save, Create order, Record payment) |
| Secondary | White + 1.5 border `#DDE3DF` (`Gray300`), text charcoal; pressed/disabled `Gray100` | Secondary actions. Mobile [code]: `Style="{StaticResource SecondaryButton}"` |
| Tertiary / ghost | Text green or charcoal | Inline, low emphasis |
| Destructive | Fill or text `#DC2626` | Delete, cancel order (confirm first) |
| Disabled | `#E8ECEA` / `#5B656B` (`Gray200` / `Gray600`) | Unavailable |

Heights: mobile 48; web 48 for auth/primary form submit (`.nb-auth-submit`), 40 for dense in-app toolbar buttons. Min tap target 44×44. Focus: 2px ring `#2E9E36` offset 2 (non-text UI, 3:1 is enough).

### Inputs & forms

- Label above field; helper/error below.
- Border `#DDE3DF`; focus border/ring primary green.
- Error: border + text `#DC2626` + icon.
- Measurement fields: numeric keyboard (mobile); tabular figures; clear unit suffix (in / cm).
- Group related measurement sections with section headers, not nested cards.

### Status chips (order)

Always: icon + label (+ optional colour).

Exact token + icon per status (single source): [content-and-states.md §6](content-and-states.md#6-status-names-and-colours). Summary: New neutral · Cutting info · Sewing green tint · Fitting amber · Ready to collect solid `PrimaryDark` · Collected muted · Cancelled error muted · Overdue amber badge alongside status.

### Sync chip (persistent)

Compact: icon + short label. Opens Sync details.

See [offline-sync.md](offline-sync.md) for full state copy.

### Cards

White surface, `radius.md`, light border or `shadow.card`, on `#F4F6F5`.  
Home: few strong cards — not a metric wall.  
No cards in marketing-style heroes if any; product UI cards only when they group a task.

### Lists & tables

| Mobile | Web |
|--------|-----|
| Rows with primary + secondary + trailing status/amount | Tables with filters, sort, pagination |
| Swipe sparingly; prefer explicit actions | Row click → detail or drawer |
| Search sticky under title | Search + filter bar above table |

### Navigation

- Mobile bottom nav: 5 items; active = green-tinted icon + label; inactive = tertiary text + untinted/grey icon. Each tab must have its **own** glyph (see Iconography → Mobile icons (implementation)).
- New order is a page action on Home, Orders and a customer page, not a FAB.
- Web sidebar (v4): items 44px in an inset tray; active = filled `#247A2B` pill with white text (5.4:1) + soft green glow; inactive = `t2` text. Below 768 the sidebar is an off-canvas drawer (see web-screens.md).

### Dialogs & sheets

- Mobile: bottom sheets for status change, quick payment, filters.
- Web: modal or right drawer for detail/edit without leaving list.
- Destructive: confirm with clear consequence. Feedback surface rules (toast vs dialog vs inline): [content-and-states.md §3](content-and-states.md#3-feedback-which-surface).

### Empty / loading / error

| State | Pattern |
|-------|---------|
| Empty | Illustration sparingly or simple icon + 1 sentence + 1 CTA |
| Loading | Skeleton matching layout (prefer over spinner-only) |
| Error | Icon + plain language + Retry / Go back |
| Offline save success | Toast/banner: “Saved on this device” |

### Receipts

Clean printable layout: business name, customer, order ref, line items, paid/outstanding, method, date, and VOIDED / ORDER CANCELLED banners. No sync caveat on anything the customer gets: "Recorded on this device" is a staff badge on the phone's receipt screen only (see content-and-states.md "Receipts and customer emails").

### Documents and print (7 Dec 2026)

A printed page and a downloaded PDF are documents for the shop or the customer. They are black text on white, with the shop name, the document title and the printed date. Tables use plain rules. Status is the words ("Ready to collect", "Overdue"), not a pill, a coloured chip or a dot.

Leave off the page: the licence banner (expiry, plan, renew, "Open the Licence page"), upgrade notes, buttons, filters, the sidebar, the footer links, the "Showing 1–20 of 60" line, and success or error banners.

The footer of a printed page and a downloaded PDF is "HelmutCode Solutions" and https://helmutcode.com. The browser's own address line (such as localhost:5272/Orders) is not on the page: the print sheet has no page margin, and the edge comes from padding on the body. Page numbers stay on a downloaded PDF. A receipt still says "Thank you — {shop}" above that line.

Table cells wrap. A long name or status uses another line so the words are all there. Columns stay on the page. Money stays right-aligned and may wrap. A single word that is wider than its cell may end with "…". Browser print follows this in `print.css`. Office PDF tables (`A4Document`) and the garment names on a receipt wrap the same way. A very long shop name on a receipt header may still be shortened on one line.

---

## Motion

Minimal. 150–200ms ease for sheets/toasts. No decorative looping animation. Sync spinner only while syncing.

## Accessibility checklist

- [ ] WCAG AA contrast for text and critical UI
- [ ] Focus visible on all interactive elements
- [ ] Status = colour + text + icon
- [ ] Form errors associated with fields
- [ ] Touch targets ≥ 44px on mobile
- [ ] Do not convey meaning by colour alone
- [ ] Icon-only buttons have `SemanticProperties.Description` (mobile) / `aria-label` (web) and a stable `AutomationId`
- [ ] One h1 per screen (no duplicate titles — e.g. logo + "Sign in" twice)
- [ ] Large-font setting doesn't clip primary actions (WordWrap, no fixed-height text rows)

Pre-merge gate: [review-checklist.md](review-checklist.md).

## Web v4

Approved 22 Oct 2026 (mockup v4). Web only; the MAUI app keeps the flat tokens above. Implemented in `src/NeedleBase.Web/wwwroot/css/site.css` (v4 block) on top of Bootstrap 5 CSS (grid/utilities/forms only; **Bootstrap JS is no longer loaded**).

| Token (`--nb-*`) | Value | Use |
|---|---|---|
| `base` | `#EEF2EF` | Page, inputs, auth card and wells. Cards, tables, filter panels and board columns are `#FFFFFF` |
| `hi` / `lo` | `#FFFFFF` / `#C9D1CC` | Light / dark shadow |
| `edge` | `rgba(32,42,50,.08)` | Hairline on every raised element (shapes stay visible without relying on shadow) |
| `raise` | `-6px -6px 14px hi, 6px 6px 14px lo` (mobile 4/10) | Lists, legal pages and the error detail box. Cards, tables, filters and board columns use `--nb-shadow-card`. Keep `raise-sm` on buttons, the user card and board cards |
| `raise-sm` | 3px/8px | Buttons, user card, board cards |
| `inset` | `inset 3px 3px 6px lo, inset -3px -3px 6px hi` | Nav tray, inputs, empty states, icon chips, bar tracks, open `<details>` |
| `radius` | 18 (cards), 12–14 (controls), 99 (chips) | |
| text | ink `#202A32` 12.9:1 · t2 `#4F5A61` 6.3:1 · t3 `#5F6A71` 4.9:1 · link `#247A2B` 4.8:1 · warning `#9A4406` 5.8:1 · error `#B42318` 5.8:1 · focus ring `#247A2B` (all on base; the flat-token `#DC2626`/`#B45309`/`#2E9E36` fail on the soft surface) | |

Type: Roboto/system 14/20; h1 32/40 w400; section titles 14 w500 `t2`; figures tabular. Icons: 24px outlined SVG, stroke 1.5, `aria-hidden`.

Material behaviours: state layer `::after` currentColor .08 hover / .12 focus / .16 active; `:active` scale .98; focus ring `2px solid #247A2B`, offset 3. Primary button = filled `#247A2B` (never `#2E9E36` behind white text: 3.4:1). Outline button = raised; pressed = inset. Chips: tinted bg + dark text ≥5.8:1 with a dot. `prefers-reduced-motion` removes transitions.

Rules: never put text on shadows alone; keep blurs small (≤14px) for paint cost; no inline `style` (CSP) — use classes or SVG attributes (status bar); no gradients beyond the flat surface. Cards, tables and filter panels use `shadow.card` instead of `--nb-raise`. See Desktop layout.

### Desktop layout (decided 7 Dec 2026)

Surfaces, the main-column width, the column counts, the filter field sizes and the dashboard markup are in the code (7 Dec 2026). The layout under 768px stays as built: drawer, stacked lists, tables as cards.

`.nb-main` fills the area beside the sidebar. Morning lists stay two columns. The board and the report tiles follow the main column.

**Surfaces (in `site.css`, 7 Dec 2026).** The page stays `--nb-base` `#EEF2EF`. These are white `#FFFFFF`: `.nb-card`, `.nb-stat`, `.nb-hero`, `.nb-table`, `.nb-filters`, `.nb-board__col`. Their shadow is `--nb-shadow-card` (`0 1px 2px rgba(32,42,50,0.06)`) plus the hairline `--nb-edge`. `--nb-raise` stays on lists, legal pages and the error detail box. `--nb-inset` stays on the nav tray, inputs, empty wells and icon chips. The auth card stays on `--nb-base`. A hovered stat or money hero uses a slightly deeper card shadow. The status-bar gaps are white, matching the card they sit on. Phone table rows keep the page colour and `--nb-raise`. Text tokens stay as they are; they already pass on white.

**Width (in `site.css`, 7 Dec 2026).** `.nb-main` has no max-width. It fills the area beside the sidebar, so a wide monitor has no empty band on the right. From 1200px the horizontal padding is 2rem on both sides, and the footer uses the same side padding. From 768px to 1199px the side padding stays 1.5rem. Under 768px it stays 1rem. The earlier 90rem cap was removed the same day: a left-aligned cap left the spare width as an empty band.

**Columns (in `site.css`, 7 Dec 2026).** `.nb-main` is a container named `nb-main`. Morning lists are one column under 768px and two from 768px up. The board is one column under 768px and three from there. Report tiles are one column under 768px and two from there. Once the main column's content box is `75rem` (five columns of `14rem` plus the four `1.25rem` gaps), the board uses up to five columns at `minmax(14rem, 1fr)` and the report tiles sit in one row. A browser without container queries uses a `1440px` window rule for those two grids. They do not switch at a `1200px` window.

**Filters (in `site.css`, 7 Dec 2026).** From 768px, only a search or words field grows (`name="search"` or `name="q"`). Dates, totals, the status group and the other fields stay at about 11rem. Apply sits at the end of the row. Under 768px the fields still share the row, as before. A filter that is one Bootstrap `.row` (Who owes me, the statement dates) still fills the panel.

**Orders list (in `Orders/Index.cshtml`, 7 Dec 2026).** New order sits beside the title. Print and Download CSV sit there too when the list has rows. The filter bar shows search, who the order is assigned to, and sort. Dates, totals, status and the balance ticks sit under More filters, which starts open when one of them is set. Status ticks wrap across the row. The table shows the due date from 768px and who it is assigned to from 1200px. A phone still shows those as lines on the card.

**Dashboard (in `Dashboard/Index.cshtml`, 7 Dec 2026).** **New order** sits beside the title. "Left to collect" is full width above the lists for an owner or manager, with recorded today and the last 7 days beside it, and it opens Payments. It is not inside `.nb-morning`. Under it, two columns: due today, overdue and due next on the left; ready to collect (or the Workshop note) and by status on the right. Top owing and recent payments fill the next row for an owner or manager. A tailor has no money block and no ready list, so the grid is due today and overdue beside by status. The Active, Overdue and Due in 7 days cards are gone. The overdue list's "See all" opens `/Orders?overdue=true`. There is no fittings count and no "Fittings today" list.

**Customers (designed 7 Dec 2026; C1–C5 built 8 Dec 2026).** Same title row, short filter bar and white table as Orders. Search grows. Sort stays on the bar. "Owes money" and "Has an active order" sit under More filters. The customer page is two columns from 1024px: contact and figures on the left, orders then payments on the right. One column under that. No tabs. Regulars and Import use the same card and the same form, and they are not sidebar items. The full screen notes are in [web-screens.md § Customers](web-screens.md#customers-designed-7-dec-2026).

**Team overview (designed 8 Dec 2026).** Same title row and white cards/table as Regulars. Three section links, not tabs. Right now: cards three-across from 1024px, table under that, cards under 768px. Finished: period on the filter bar, table, CSV beside the title. Workload bars sit under Right now when the plan has office tools. Not a sidebar item. Full notes: [web-screens.md § Team overview](web-screens.md#team-overview-designed-8-dec-2026).

### Implementing the desktop layout

One slice, after the fittings removal. `site.css` plus the dashboard markup. No new API. The phone, the calendar, job sheets, the optional fitting date on New order, and the weekly email stay as they are.

1. **Surfaces. Done 7 Dec 2026.** Page stays `#EEF2EF`. `.nb-card`, `.nb-stat`, `.nb-hero`, `.nb-table`, `.nb-filters` and `.nb-board__col` are white with `--nb-shadow-card` and the hairline. `--nb-inset` stays on the nav tray, inputs, empty wells and icon chips. The auth card stays on `#EEF2EF`.
2. **Width. Done 7 Dec 2026.** `.nb-main` fills the area beside the sidebar. There is no max-width. From 1200px the horizontal padding is `2rem` on both sides. The 768–1199px side padding stays `1.5rem`. Under 768px it stays `1rem`.
3. **Columns. Done 7 Dec 2026.** The `1200px` switches on `.nb-morning`, `.nb-board` and `.nb-range-tiles` are gone. Morning lists are two columns from 768px up. A container query on `.nb-main` switches the board to five columns of at least `14rem`, and the report tiles to one row, at `75rem`. The fallback is a `1440px` window rule.
4. **Filters. Done 7 Dec 2026.** From 768px only the search or words field grows. Dates, totals and the status group stay about `11rem`. Apply stays at the end of the row. Under 768px the fields still share the row.
5. **Dashboard markup. Done 7 Dec 2026.** The money hero sits above `.nb-morning` and spans the page. The morning grid is two columns: work lists, then ready to collect and by status. **New order** is beside the title. The Active, Overdue and Due in 7 days cards are gone. The overdue list opens `/Orders?overdue=true`.
6. **Check.** Render tests for the dashboard (no fittings copy, hero not inside a morning column, New order present). Then look at Dashboard, Orders and Payments at 1280px and at a wide window. The phone layout under 768px stays.

### Web v4 hardening (audit 23 Oct 2026)

- **Logo:** `images/needlebase-logo-clear.png` (transparent, trimmed, 480px) in the sidebar (104px), app bar (68px) and auth card (200px) — the only web logo file (the old boxed `needlebase-logo.png` was removed; it's in git history). Favicon (`favicon.ico`, 16/32/48) and `images/apple-touch-icon.png` (180px, white padding) are cut from its NB mark and linked from both layouts. No web manifest. No `mix-blend-mode` tricks.
- **Forced colours (Windows high contrast):** shadows disappear, so every raised element and inset well gets a `CanvasText` border; active nav/segment = `Highlight` border; status dots/bar keep their colours (`forced-color-adjust: none`).
- **Print:** sidebar, app bar, filters, pager, buttons, the licence banner and upgrade notes are hidden. Status prints as words. Table cells wrap. See [Documents and print](#documents-and-print-7-dec-2026).
- **Long content:** money figures and names wrap (`overflow-wrap:anywhere`), hero figure uses `clamp()`, list rows wrap on phones, money cards stack below 420px.
- **Tables as cards:** cards keep table semantics with explicit `role="table|rowgroup|row|columnheader|cell"` (CSS `display:block` would otherwise drop them).
