# Staff on the web: who does what, orders finished and workload

**Status: plan written 1 Dec 2026; Team overview screen designed 8 Dec 2026; S1–S4 built 8 Dec 2026 (group complete; J12 not run).** **1 Dec 2026 decisions** (see [web-plan.md §11](web-plan.md)): the web can also create orders and record payments, online-only (§5A, WC1–WC7 built); all questions in this doc decided 1 Dec 2026 (§9). Order of work: 8th group after customers. Orders created and payments recorded on the web are attributed to the signed-in user in the activity log, as on the phone; "finished" figures don't depend on which device made the order. Part of [web-plan.md](web-plan.md). Screen design (no tabs — three links like Regulars) is in [web-screens.md § Team overview](../needlebase-uiux/web-screens.md#team-overview-designed-8-dec-2026).

Why: the web Staff page (Owner) already does invite, role change, deactivate/reactivate and reassign orders — and the phone has the same in More → Staff. What's missing is the *overview*: who has what right now, who finished what, and whether work is spread fairly. That is review work, so it belongs on the big screen.

## 1. What exists (keep)

- Web `/Staff` (Owner): members, pending invitations, invite (email/link), change role, deactivate/reactivate, reassign a person's orders. API `api/staff` (+ invitations, role, deactivate, reactivate, reassign-orders), `api/staff/names`.
- Phone More → Staff: same management (Owner may only have a phone — keep it; no removal).
- Assignment emails (Workshop+): assignment and due-date emails to staff (`IPlanEmailNotifier`).

## 2. Scope

**Phone keeps (simple):** each person sees their own work ("Assigned to me"), Owner manages staff. No change.

**Web adds** (`/Staff/Overview`, Owner/Manager):
- **Right now** (Starter+): per person (and "Unassigned"): active orders, pieces, overdue, due this week, next due date; link to the filtered order list.
- **Finished** (Workshop+ `OfficeTools`): per person for a chosen period (this month / last month / last 3 months / custom ≤ 12 months): orders moved to Ready, orders collected, pieces finished, on-time rate (Ready on or before due date), average days from order to Ready.
- **Workload balance** (Workshop+): bar per person of active pieces vs the shop average, "Busy" flag above 1.5× average; quick action "Reassign…" opens the Orders list filtered to that person with bulk assign ([web-plan.md §5](web-plan.md)).
- **Permissions summary** (Starter+): a plain table of what each role can do (Owner, Manager, Tailor) — read-only help, generated from the role rules so it never drifts.

**Out:** pay, commissions, attendance, time tracking, ranking staff publicly, per-person targets (later idea).

## 3. Data needed (codebase fact)

`Order` has no "finished at" timestamp. Add server-set, synced-read-only fields:
- `Order.ReadyAtUtc` (first time status became Ready; cleared if moved back to an earlier status, set again when Ready again), `Order.CollectedAtUtc` (status became Collected), `Order.ReadyByUserId` (assignee at the time it became Ready — the person who did the work, not who tapped the button).
- Set in the domain `ChangeStatus` path used by API, web and sync (`OrderService` + `SyncService` apply), so phones need no change (server derives from the status change; phone copies ignore the fields — they are not in the push DTO, only in pull DTO as informational, optional).
- Migration `OrderCompletionTimes`: columns + index `(BusinessId, ReadyAtUtc)`; **backfill** from audit events (`order.status_changed` to Ready/Collected, latest per order) where available; orders with no audit history stay null and are excluded from "Finished" figures with a note "Figures start from {date of first record}."
- Also used by: morning view "Ready but not collected" and reports "average days to collected".

## 4. API

- `GET api/staff/overview/now` (Owner/Manager; Starter+).
- `GET api/staff/overview/finished?from&to` (Workshop+, `OFFICE_TOOLS_NOT_ALLOWED`).
- `GET api/staff/permissions` (static from `BusinessRole` rules).
- Indexes: `Orders (BusinessId, AssignedToUserId, Status)`, `(BusinessId, ReadyAtUtc)`.
- Former staff (deactivated) appear in "Finished" for periods they worked, labelled "(no longer on the team)"; not in "Right now".

## 5. Web UI (designed 8 Dec 2026 — no tabs)

Full write-up: [web-screens.md § Team overview](../needlebase-uiux/web-screens.md#team-overview-designed-8-dec-2026).

- Route `/Staff/Overview`. Not a sidebar item. “Team overview” link beside the Staff title for Owner/Manager.
- Three **links** (not tabs): Right now · Finished · Who can do what (`?view=now|finished|permissions`), same pattern as Regulars.
- Right now: cards ≥ 1024 px (3 per row); table under that; cards under 768px. Unassigned first when > 0. Workload balance bars sit under Right now when `OfficeTools`.
- Finished: period bar (this / last / last 3 months / custom ≤ 12 months); table; CSV (Workshop+); “Figures start from…” when history is partial.
- Who can do what: static permissions table from role rules.
- States: no staff yet “It's just you for now. Invite staff from the Staff page.”; Starter → Finished/balance upsell; Tailor → no link (direct URL refused).
- Accessibility: data tables with headers; bars have text values; `aria-current` on the active section link.

## 5A. Backfill check (dev DB, 8 Dec 2026)

Measured on local Postgres `NeedleBase` before S1 code:

| Fact | Count |
|------|------:|
| Orders | 90,887 |
| Status = Ready | 1,198 |
| Status = Collected | 2,252 |
| Ready/Collected with a Ready `order.status_changed` audit | 2,327 |
| Collected with a Collected audit | 2,085 of 2,252 |
| First Ready status audit | 22 Oct 2026 12:23 UTC |

About two thirds of Ready/Collected rows have a Ready event to backfill; Collected coverage is high. Orders without history stay null and drop out of Finished, with “Figures start from 22 Oct 2026” (Accra display) once the migration runs. Production copy should be re-checked the same way before release.

## 6. Copy

| Key | Text |
|-----|------|
| Title | "Team overview" · subtitle "Who is working on what, and what has been finished." |
| Section links | "Right now", "Finished", "Who can do what" |
| Card | "{n} active orders · {m} pieces · {o} overdue · Next due {dd MMM yyyy}" |
| Finished columns | "Ready", "Collected", "Pieces", "On time", "Average days" |
| Note | "Counts orders by the person they were assigned to when they became Ready." · "Figures start from {dd MMM yyyy}." |
| Busy | "Busy" · help "More than one and a half times the team's average." |
| Former | "(no longer on the team)" |
| Tailor | "Only the owner or a manager can see the team overview." |
| Empty Right now | "It's just you for now. Invite staff from the Staff page." |
| Empty Finished | "Nobody finished an order in this period." |
| Back | "Back to staff" |

## 7. Tests

- Domain: `ReadyAtUtc`/`CollectedAtUtc`/`ReadyByUserId` set/cleared on status changes (forward, back, cancel).
- Api: overview now/finished numbers on a seeded shop, Tailor 403, Starter finished 403, former staff labelled, backfill migration on a DB with audit history, sync push of a status change sets the fields.
- Web: tabs, cards/table, upsell, CSV handler.

## 8. Chunks

1. **S1 Completion timestamps + backfill** (M). **Built 8 Dec 2026.** `Order.ReadyAtUtc` / `CollectedAtUtc` / `ReadyByUserId` on `SetStatus`; migration `OrderCompletionTimes` + audit backfill; sync pull optional fields (phone ignores); morning ready list sorts by `ReadyAtUtc`; range reports use `CollectedAtUtc` for collected count and average days. Domain + `OrderCompletionApiTests` + RangeReport tests. Dev DB backfill: ~2,329 ReadyAtUtc, ~2,086 CollectedAtUtc; first Ready 22 Oct 2026; ~1,123 Ready/Collected still null (no audit).
2. **S2 Overview "Right now" + permissions table** (S). **Built 8 Dec 2026.** `GET api/staff/overview/now`, `GET api/staff/permissions`; `/Staff/Overview` (Right now + Who can do what; Finished link shows Workshop upsell or a short stub until S3); "Team overview" beside Staff title; Orders list accepts `assigned=unassigned`.
3. **S3 "Finished" + CSV** (M, needs D1). **Built 8 Dec 2026.** `GET api/staff/overview/finished?from&to` + `GET api/staff/overview/finished.csv` (Workshop+ `OfficeTools`, Owner/Manager); period presets this/last/last 3 months/custom ≤12 months; table Person · Ready · Collected · Pieces · On time · Average days; former staff labelled; “Figures start from…”; UTF-8 BOM CSV. Tests: `StaffApiTests.Overview` finished cases, `StaffTeamRulesTests` period helpers, `RenderTests.Team_overview…` Finished.
4. **S4 Balance + reassign link, docs, J12** (S). **Built 8 Dec 2026.** Right now (Workshop+ `OfficeTools`) shows Workload bars of active pieces vs the shop average (`AveragePieces` / `IsBusy` on `StaffNowOverviewDto`, Busy above 1.5×); SVG bars (CSP-safe); “Reassign…” → `/Orders` filtered to that person (`assigned` + open). Starter: Right now without the balance block. Tests: `StaffTeamRulesTests` balance helpers, `StaffApiTests.Overview` Busy, `RenderTests` balance/Reassign + Starter gate. J12 not run.

*Likely files:* `Domain/Entities/Order.cs`, `Application/Orders/OrderService.cs`, sync apply path, `Infrastructure/Persistence/Migrations/*_OrderCompletionTimes.cs`, `Api/Controllers/StaffController.cs`, `Web/Pages/Staff/Overview.cshtml(.cs)`.

## Journey J12 — Staff review

Ama (Owner, Workshop) → Staff → Team overview → Right now shows Kofi busy (1 overdue) → Reassign… → Orders filtered to Kofi → bulk assign 2 to Akua → Right now updates → Finished "Last month": Kofi 9 ready, 8 collected, on time 78% → CSV opens → Who can do what matches the app. Manager sees the same; Tailor has no link. **Pass:** numbers match order history; deactivated staff labelled.

## Legal/privacy

Staff performance figures are staff personal data. PROPOSED (not applied) Privacy line under staff accounts: "The Owner and Managers can see how many orders each member of staff finished and how many were on time." Lawyer review.

## 9. Decisions (all taken 1 Dec 2026)

1. Finished work is credited to the assignee at the time the order became Ready.
2. Completion times are backfilled from the activity log; "Figures start from…" where history is missing.
3. Managers see the team overview too, not just the Owner.
4. "Right now" and the permissions table on every paid plan; "Finished", CSV and balance need `OfficeTools` (Workshop+).
