# Slice 3 Ralph review log

## Iteration 1 — 20 Oct 2026

### Reviews run
Bugbot, Security Review, Senior Developer, UI/UX.

### Findings fixed
| Severity | Finding | Fix |
|----------|---------|-----|
| High | CreateOrder `customerId` prefill race | Mirror CustomerEdit `InitializeIfPendingAsync` + Yield |
| High | Customer change left prior garment lines | Clear `Lines` when customer changes |
| High | Status chip missing colour+text+icon | `OrderStatusPresentation` + list/detail chips |
| High | Local `SearchAsync` loaded all orders | Filter status/search in SQL before materialize |
| Medium | Terminal orders still editable via UpdateHeader | Domain guard + API tests |
| Medium | `MeasurementFields` null → NRE | Null-coalesce before serialize |
| Medium | N+1 measurement profile loads | Prefetch profiles once per create |
| Medium | Missing `(BusinessId, CreatedAtUtc)` index | EF + local V2 index |
| Medium | Remove button 40px | Height 48 |
| Medium | Raw `#FEF3C7` overdue tint | `SemanticWarningLight` / `SemanticInfoLight` tokens |
| Medium | No status filter / due+amount on list | Status picker + secondary line |
| Medium | Empty CTA under error | `ShowEmptyAdd` requires `!HasError`; keep cache on load fail |
| Medium | Create lacked client ULID | `_clientOrderId` for idempotent retry |
| Low | FAB text "Order" | "New order" |
| Low | `LoadMeasurementsAsync` uncaught | try/catch + user copy |

### Findings dismissed (with evidence)
| Finding | Reason |
|---------|--------|
| Enforce strict New→…→Collected only | Product: free transitions among non-terminal are intentional for busy tailor shops; terminal lock remains |
| Raw `MeasurementFields` without profile = cross-customer leak | Same-business staff already see all customers; manual fields required when no profile; profile path already CustomerId-bound |
| AssignedToUserId not validated as staff | Deferred Slice 7 (staff invites) |
| Missing dedicated CreateOrder VM unit tests | Covered by local service + API + domain; prefill race fixed by shared CustomerEdit pattern |

### Remaining open
None from iteration 1 verified set. Re-running suite for iteration 2.

### Residual notes
- XamlC XC0022 picker binding warnings (compiled-binding x:DataType on ItemDisplayBinding) — pre-existing style, non-blocking
- On-device visual QA of status chips still recommended

## Iteration 2 — 20 Oct 2026

### Reviews run
Bugbot, Security Review, Senior Developer, UI/UX.

### Findings fixed
| Severity | Finding | Fix |
|----------|---------|-----|
| High | SearchAsync Where on projected DTO not EF-translatable | Filter on entities; OrderBy Id desc + Take in SQL |
| High | Prefill failed outside first 50 customers | GetByIdAsync for PrefillCustomerId then merge list |
| Medium | CreateOrder VM N+1 profile fetch | Rely on OrderLocalService prefetch |
| Medium | Home AttentionItems always empty | Populate overdue/Ready from SearchAsync |
| Medium | Detail line "snapshot cm" | SnapshotLabel: Measurements snapped / No measurements |
| Medium | Update status on terminal orders | CanUpdateStatus hides control |
| Medium | KPI cards not tappable | TapGesture → ViewAllOrders |
| Medium | FAB overlays list | CollectionView Margin bottom 72 |
| Low | Duplicate New header button | Removed; FAB + empty CTA remain |
| Low | Home stage purple/orange mismatch | Align with OrderStatusPresentation tokens |
| Medium | Home overdue chip raw hex | SemanticWarningLight |

### Findings dismissed
| Finding | Reason |
|---------|--------|
| Security: no new issues | Confirmed clean on re-check |

### Remaining open
Re-running suite for iteration 3.

### Residual notes
- Same XamlC XC0022 warnings

## Iteration 3 — 20 Oct 2026

### Reviews run
Bugbot, Security Review, Senior Developer, UI/UX.

### Findings fixed
| Severity | Finding | Fix |
|----------|---------|-----|
| Medium | Attention missed older Ready/overdue | `ListAttentionAsync` SQL filter + Take(5) |
| Medium | Update status visible after failed load | `CanUpdateStatus` requires OrderId + Status |
| Medium | Attention rows not tappable | `OpenCommand` → OrderDetailPage |
| Medium | Attention chip missing icon | StatusIconImage on HomeAttentionItem |

### Findings dismissed
| Finding | Reason |
|---------|--------|
| Security: clean | Explicit no issues |

### Remaining open
Re-running final clean check (iteration 4).

## Iteration 4 — 20 Oct 2026 (clean)

### Reviews run
Bugbot, Security Review, Senior Developer, UI/UX.

### Findings fixed
| Severity | Finding | Fix |
|----------|---------|-----|
| Medium | Ready attention chip white-on-PrimaryLight (~1.1:1) | Bind `StatusBackground` from `OrderStatusPresentation` |

### Findings dismissed
None actionable remaining.

### Final verdict
- Bugbot: no bugs
- Security Review: no issues
- Senior Developer Review: clean
- UI/UX Review: clean

### Residual notes for humans
- XamlC XC0022 on picker `ItemDisplayBinding` (compiled bindings) — cosmetic warnings only
- On-device visual QA of status chips / Home attention still recommended
- Tailor assigned-order limits and `AssignedToUserId` validation remain Slice 7

---

# PlanCatalog (plans step 1) Ralph review log

## Iteration 1 — 25 Nov 2026

### Reviews run
1. Bugbot (subagent) 2. Edge cases & boundaries 3. Security Review (subagent) 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| Medium | Edge-input coverage gap for Resolve/ForCode (Unicode lookalikes, ZWSP/NUL, whitespace-only plan, keyless+plan fields, whitespace protected key) | `PlanCatalog.cs:104-172` normalised switch; prior tests only ASCII blanks/`Pro`/`enterprise` (`PlanCatalogTests` before edge cases) | Added tests in `PlanCatalogTests.cs`: lookalike/ZWSP/NUL/emoji fail closed; whitespace plan; keyless ignores plan for entitlements; whitespace protected key stays fail-closed (aligned with `SubscriptionRules.cs:19` `IsNullOrEmpty`) |

### Findings dismissed (with evidence)
| Finding | Severity considered | Why dismissed |
|---------|---------------------|---------------|
| Bugbot: “no bugs” but listed PlanCatalog as unreviwed | — | Untracked files omitted from git-diff-based Bugbot; Security Review + manual Bugbot-equivalent pass covered `PlanCatalog.cs` end-to-end. No logic defects found. |
| Change `IsNullOrEmpty(licenseKeyProtected)` → `IsNullOrWhiteSpace` | Low→Medium (privilege) | Whitespace would become **unlimited** (more privileged). Current `IsNullOrEmpty` matches `SubscriptionRules.cs:19`; `AttachLicense` rejects whitespace (`Business.cs:79`). Test locks the fail-closed behaviour. |
| Wire `WasUnknownPlan` logging now | Low | Skill defers logging to step 2 (`needlebase-plans` PlanCatalog section). Flag exists for callers. |
| Rename README `#pricing-decided-not-built` | Low | Body updated; changing heading would break deep links in `docs/platform-licensing.md` and README TOC. |
| UI/UX issues | — | No UI in this slice (pure Application mapper + unit tests). N/A with evidence. |
| Keyless → unlimited is a bypass | High (security) | Documented product rule; `LicensePlan`/`trial`/`complimentary` only set from ES256-verified Platform checks (`Business.cs:95-101`, Security Review). `"unlimited"` string cannot escalate via `ForCode` (returns null; test). |
| Shared static `PlanEntitlements` instances | Low | Immutable records; O(1) resolve; thread-safe. |

### Remaining open
None verified for iteration 1. Re-run five passes (iteration 2).

## Iteration 2 — 25 Nov 2026 (clean)

### Reviews run
1. Bugbot (subagent, post-commit) 2. Edge cases 3. Security Review (subagent) 4. Senior developer 5. UI/UX

### Findings fixed
None — no verified defects.

### Findings dismissed
| Finding | Evidence |
|---------|----------|
| Bugbot / Security notes on `.cursor/file-backups/` and `.cursor/ralph/scratchpad.md` | Untracked local noise; not in commit `4824e72`; ignored by design |
| Step-2 misuse of `ForCode` alone | Not callable in production today; residual note retained |

### Final verdict
- Bugbot: no bugs
- Edge cases: covered (32 PlanCatalog tests pass)
- Security Review: no medium+ issues
- Senior developer: clean (pure mapper, immutable catalog rows, fail-closed)
- UI/UX: N/A (no UI in slice)

### Residual notes for humans
- Step 2 must call `PlanCatalog.Resolve` (not `ForCode` alone) and combine with `SubscriptionRules` / read-only / `IsClosed`.
- Full `NeedleBase.sln` Release still fails Android **XA0033** (OpenJDK `17.0.21.0.3` version parse) — pre-existing, unrelated.
- Do not commit `.cursor/file-backups/` or `.cursor/ralph/scratchpad.md`.

## Iteration 3 — 25 Nov 2026 (clean)

### Reviews run
1. Bugbot 2. Edge cases 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
None.

### Findings dismissed
| Finding | Evidence |
|---------|----------|
| Untracked `.cursor/file-backups/` / `.cursor/ralph/` | Not in branch commits; local only; ignored |
| No production callers of PlanCatalog | Intentional for step 1; grep shows only `PlanCatalog.cs` + tests |

### Final verdict
- Bugbot: no bugs
- Edge cases: 32 PlanCatalog tests pass
- Security: no medium+ issues (fail-closed, precedence, no secrets)
- Senior: clean (immutable catalog, O(1), no IO/concurrency surface)
- UI/UX: N/A (no UI)

Working tree: clean aside from untracked backups/scratchpad. Slice commits: `4824e72`, `0173f3e` (+ this log).

---

# Staff limits (plans step 2) Ralph review log

## Iteration 1 — 25 Nov 2026

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| High | Accept-invite resolved plan from pre-transaction `Business` snapshot while counting staff after `FOR UPDATE` | Bugbot + Security: `AuthService.cs` previously loaded business at ~614 then `PlanCatalog.Resolve(business)` after lock without reload; invite/reactivate already reload (`StaffService.cs` 141–143, 274–275). Race: keyless load → attach Starter → accept could still see unlimited | Reload `Business` after business `FOR UPDATE` before `PlanCatalog.Resolve`; use locked entity for tokens (`AuthService.AcceptInviteAsync`) |

### Findings dismissed (with evidence)
| Finding | Why |
|---------|-----|
| Keyless/complimentary unlimited | Product rule; Platform-controlled complimentary; `AttachLicense` only path for keyed plans |
| Owner counted in cap | `CountActiveNonOwnerAsync` / accept count exclude `BusinessRole.Owner` |
| STAFF_LIMIT leaks plan internals | Detail is generic copy only (`StaffErrorMessages.cs`); web `ApiResult.Message` uses Problem detail; mobile `ForProblem` |
| Staff usage meter / upgrade CTA on Staff UI | Step 5 (export and usage display); existing error banner shows STAFF_LIMIT copy (`StaffPage` / web `ActionError` + `role="alert"`) |
| Concurrent race test for stale-plan accept | Existing `Accept_invite_refused_when_plan_staff_cap_already_full` covers post-attach refuse; true interleaving needs timing harness — residual |

### Remaining open
Re-run five passes (iteration 2) after the accept-invite reload fix.

## Iteration 2 — 25 Nov 2026 (clean)

### Reviews run
1. Bugbot 2. Edge cases 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
None — no verified defects after accept-invite reload.

### Findings dismissed
| Finding | Evidence |
|---------|----------|
| Interleaved race harness for attach-during-accept | Row locks + post-lock reload; residual test polish only (Security Review) |
| `.cursor/ralph/done` deleted locally | Not part of staff-limits slice |

### Final verdict
- Bugbot: no bugs
- Edge cases: StaffPlanLimits + 6 PlanLimits API tests + full StaffApiTests (28) pass
- Security: no medium+ issues; accept/invite/reactivate all resolve plan after business `FOR UPDATE`
- Senior: consistent lock + Resolve pattern; Owner-only mutations; O(1) counts under lock
- UI/UX: STAFF_LIMIT detail surfaces via web `ActionError` / mobile `ForProblem`; alert semantics already present; usage meters deferred to step 5

### Residual notes for humans
- Step 5 can show staff usage (e.g. “2/2 staff”) on License/Staff screens
- Optional: timing test for attach-vs-accept interleaving
- Next plan step: Free mode on the phone
- Do not commit `.cursor/ralph/` scratch state

## Iteration 3 — 25 Nov 2026 (clean)

### Reviews run
1. Bugbot 2. Edge cases 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
None.

### Findings dismissed
Same residual notes as iteration 2; no new verified defects.

### Final verdict
All five passes clean. Accept-invite post-lock Business reload confirmed (`AuthService.cs` ~657–672). Plan-limit API tests 6/6 and StaffPlanLimits 9/9 pass.

---

# Unpushed range Ralph (`origin/main..HEAD`) — 25 Nov 2026

Scope: 6 local commits not on origin — PlanCatalog (step 1) + staff caps (step 2).

Commits: `4824e72`, `0173f3e`, `d3dd6bb`, `a9830f7`, `66ec415`, `15ba850` (+ this log).

## Iteration 1 — clean

### Reviews run
1. Bugbot 2. Edge cases 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
None — prior High (stale Business on accept-invite) already fixed in `a9830f7`.

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Keyless/complimentary unlimited | Product rule; Platform-only complimentary (`Business.AttachLicense`) |
| Same-email re-invite blocked at cap | Intentional; invite tx rolls back so no partial revoke (Bugbot) |
| Staff UI usage meters | Step 5; `STAFF_LIMIT` already shown via web `ActionError` / mobile `ForProblem` |
| Attach-vs-accept timing harness | Residual polish; locks + post-lock reload close the bug |

### Final verdict
- Bugbot: no bugs on unpushed implementation
- Edge: PlanCatalog + StaffPlanLimits unit tests (41 filtered) and 6 PlanLimits API tests pass
- Security: no medium+; fail-closed PlanCatalog; invite/accept/reactivate resolve after `FOR UPDATE`
- Senior: shared `StaffPlanLimits` / `PlanCatalog.Resolve`; Owner-only staff mutations; O(1) counts under lock
- UI/UX: no new screens; error copy + existing alert banners adequate for this slice

### Residual notes
- Do not push until you ask
- Next product step: Free mode on the phone
- Do not commit `.cursor/ralph/scratchpad.md`

---

# Free mode (plans step 3) Ralph — 25 Nov 2026

Scope: uncommitted Free phone-only mode (welcome diction, local session, lifetime caps, Save a copy, sync skip).

## Iteration 1

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Fix |
|----------|---------|-----|
| Critical | Failed wipe cleared `LocalFreeModeGate` while Free SecureStorage keys remained (`LocalDatabaseService.WipeAsync` finally) | Clear Free gate only when wipe succeeds |
| High | Missing `FreeModeStates` row fail-open (unlimited creates) | `TryReserve*` fails closed when gate active and row missing; AppStartup recreates row from shop name |
| High | Check-then-increment not atomic (crash/TOCTOU undercount) | Atomic SQL `UPDATE … + 1 WHERE count < Max` reserve; release on create failure |
| Medium | More Free usage meters stale on re-appear | Refresh `_freeUsageLabel` when returning to More in Free |
| Medium | Cap path ran for every online create (`_freeMode != null`) | Reserve no-ops unless `LocalFreeModeGate.IsFreeBusiness` |
| Low | FreeSetup Start lacked SR description | `SemanticProperties.Description` on Start button |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security: Save a copy PII in JSON | User-initiated backup; UI discloses; sanitized cache filename (Security Review) |
| Security: Free/online session confusion | `StartFreeMode` clears tokens; `StoreSession` clears Free; mutually exclusive (Security Review) |
| Double Start Free | `IsBusy` + `IsFreeModeAsync` reject (`FreeSetupViewModel`, `AuthService`) |
| Save a copy large payload | Bounded by 10/20 Free caps |
| Login Free vs invite confusion | Copy separates Free from "Join a shop with an invite" (`LoginPage.xaml`) |
| Shop name max 200 via CustomerName | Matches EF; grapheme vs UTF-16 polish only |

### Tests added/updated
- `FreeModeLocalServiceTests`: missing-row fail-closed, failed-wipe keeps gate, reserve/release
- Migrator latest = 11 (`PaymentSyncTests`)
- Mobile.Tests 333 green; FreePlanLimits 5 green

### Remaining open
Re-run five passes (iteration 2) after these fixes.

### Residual notes
- Pre-existing XA0033 OpenJDK parse warning on full Android Release
- Occasional flaky Api WhatsApp/email timing tests (unrelated; pass on retry)
- Do not push until asked

## Iteration 2

### Reviews run
1. Bugbot 2. Edge cases 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Fix |
|----------|---------|-----|
| High | AppStartup `CreateAsync` after missing `FreeModeStates` reset counters to 0 | `EnsureAsync` seeds from current local customer/order counts (lower bound of lifetime) |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| True lifetime after FreeModeStates loss when rows were deleted | Unknowable without the counter row; seed from remaining rows is the tightest recoverable floor; deletes still never free slots afterward |
| Security medium+ | None (Security Review); wipe gate / TryReserve SQL / Save a copy / session transitions clean |
| Bugbot validator-removed finding | No surviving medium+ after Ensure seed |

### Tests
- `Ensure_SeedsCountersFromExistingRows_NotZero`
- FreeMode filter: 8/8; Mobile.Tests build green

### Remaining open
None verified. Iteration 3 = confirm clean.

### Residual notes
- Same XA0033 / unrelated Api flakes as iteration 1

## Iteration 3 — clean

### Reviews run
1. Bugbot 2. Edge (Ensure seed verified) 3. Security (iter2 clean held) 4. Senior 5. UI/UX

### Findings fixed
None — Ensure seed from iteration 2 held.

### Findings dismissed
| Finding | Evidence |
|---------|----------|
| Lifetime undercount after deleted rows + lost FreeModeStates | Residual; unknowable; Ensure floors at remaining rows (`EnsureAsync` + test) |

### Final verdict
- Bugbot: CLEAN on Free mode (715b2ee + bf83799)
- Edge: wipe gate, fail-closed, reserve/release, Ensure seed — 8 FreeMode tests green
- Security: no medium+
- Senior: atomic reserve; AppStartup Ensure; DI registered
- UI/UX: welcome diction; More usage refresh; FreeSetup SR description; prior Low closed

### Residual notes
- Do not push until asked
- Next product step: upgrading from Free (plans step 4)
- Pre-existing XA0033 OpenJDK warning; unrelated Api flakes

---

# Unpushed range Ralph (`origin/PlanNameCatalogue..HEAD`) — 25 Nov 2026

Scope: 3 local commits ahead of upstream — Free phone-only mode (plans step 3) + prior Free Ralph hardening/verdict.

Commits: `715b2ee`, `bf83799`, `2caf5bd` (+ this log).

## Iteration 1 — clean

### Reviews run
1. Bugbot 2. Edge cases 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
None — Free Ralph iterations 1–3 already closed wipe-gate, fail-closed reserve, Ensure seed, More usage refresh, diction.

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Lifetime undercount after deletes + lost FreeModeStates | Residual; Ensure floors at remaining rows (`EnsureAsync` + `Ensure_SeedsCountersFromExistingRows_NotZero`) |
| Sync gate vs SecureStorage before startup | Cold start restores gate before `ShowMainAsync`; Free has no tokens for push (Security) |
| PlanCatalog/staff interaction with Free | Free never calls Platform/API; no cross-path defect (Bugbot/Security) |

### Final verdict
- Bugbot: CLEAN on unpushed Free range
- Edge: FreeMode 8/8; FreePlanLimits 5/5; PlanCatalog+StaffPlanLimits filter 46 green
- Security: no medium+
- Senior: priors hold (atomic reserve, Ensure seed, DI)
- UI/UX: welcome diction + Free banner / More Save a copy / Leave Free confirm adequate

### Residual notes
- Do not push until you ask
- Next product step: upgrading from Free (plans step 4)

---

# Free → online upgrade (plans step 4) Ralph — 25 Nov 2026

Scope: working-tree Free upgrade slice (`FreeUpgradeLocalService`, `UpgradeFromFreeAsync` / resume, `FreeUpgradePage`, startup, docs).

## Iteration 1

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| High | Retry Go online re-calls `register-business` after pending exists | Bugbot; server `FindByEmail` fails (`Infrastructure/Identity/AuthService.cs:85-88`); `UpgradeFromFreeAsync` always POSTed | Short-circuit to `CompleteFreeUpgradeAsync` when pending+tokens (`AuthService.cs`); test `UpgradeFromFree_WhenPendingAndTokens_CompletesWithoutRegisterCall` |
| High | Failed resume falls into Free + re-arms gate despite tokens | Bugbot; `AppStartupService` after `TryResume` false → `IsFreeModeAsync` | `HasPendingFreeUpgradeAsync`; alert+retry while pending remains |
| Medium | Multi-table remap not transactional | Security optional; kill mid-UPDATE leaves mixed BusinessIds | `BeginTransaction` around remap UPDATEs |
| Medium | Password fields lacked show/hide + MaxLength | UI vs `PasswordField` / RegisterPage | `PasswordField` + MaxLength; Remask on disappear |
| Low | Empty `{}` pending treated as valid | Deserialize without JsonException | Validate FromBusinessId/User ids; clear poison blob |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security medium+ | Security review: parameterized SQL, no secrets in pending, JWT sync tenancy |
| Remap JWT ↔ pending cross-check | Local SecureStorage only; sync uses JWT business (Security) |
| Normal Register from Free could wipe | Pre-existing path; More Go online is the Free path (Security) |

### Remaining open
None from iteration 1 — continued in iteration 2.

## Iteration 2

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| High | Free flag cleared blocks in-app resume | Bugbot; `UpgradeFromFreeAsync` checked `IsFreeMode` before pending short-circuit; `Complete` clears FreeModeKey after remap | Pending completion first via `TryCompletePendingFreeUpgradeAsync`; Free gate only for new register |
| High | Tokens without pending strands upgrade | Bugbot; StoreTokens then WritePending race; Security residual | Pending blob includes access+refresh; write pending first; restore tokens from blob on resume; tests |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security medium+ | Security CLEAN on post-iter1 paths; tokens in pending are same-device session secrets already in SecureStorage |
| JWT ↔ pending business_id cross-check | Same-device SecureStorage; sync JWT-scoped (Security residual) |

### Remaining open
Continued in iteration 3.

## Iteration 3

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| High | Orphan shop before pending write | Bugbot; kill/fail between register-business success and WritePending; normal Login wipes via AcceptOwnerChange | `FreeUpgradeIntentKey` before POST; on `REGISTER_FAILED` + matching intent, login then Complete without wipe; test |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security: tokens in pending blob | CLEAN — same SecureStorage trust boundary as access/refresh keys |
| JWT ↔ pending cross-check | Same-device; Security residual |

### Remaining open
Continued in iteration 4.

## Iteration 4

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| Medium | Welcome Sign in with intent still wiped Free rows | Bugbot residual (validator removed as High); `LoginAsync`→`AcceptOwnerChangeAsync` wipe; REGISTER_FAILED copy says sign in | `LoginAsync` remaps via intent+Free without wipe; test `Login_WithFreeUpgradeIntent_RemapsWithoutWipe` |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security medium+ | CLEAN — intent same-device; login recovery requires valid credentials; sync JWT-scoped |
| Bugbot orphan via Welcome Sign in as High | Validator removed; still closed as Medium above for defense in depth |
| Edge: REGISTER_FAILED for weak password also tries login | Login fails without credentials; no tenancy escape (Security) |
| UI: PasswordField + MaxLength + Remask | Already fixed iter1; terms SemanticProperties; busy/CanSubmit |
| Senior: transactional remap + pending tokens | In place; intent before network is correct crash model |

### Remaining open
None — continued in iteration 5.

## Iteration 5 — clean

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
None — no new verified High/Medium findings.

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Bugbot new High/Medium | CLEAN — no bugs on upgrade/intent/pending/Login remap/AppStartup/Remap |
| Security medium+ | CLEAN — Login intent remap same-device; JWT sync tenancy |
| Edge: double-submit / concurrent Upgrade | `IsBusy` + pending short-circuit; register email uniqueness |
| Edge: poison pending `{}` | Cleared by validation; tested |
| Senior: crash recovery model | Intent → pending(+tokens) → Complete; transactional remap |
| UI/UX: a11y password / MaxLength / terms | `PasswordField`, MaxLength, SemanticProperties, Remask; busy disable |

### Final verdict
- Bugbot: CLEAN
- Edge: FreeUpgrade 9 tests + Mobile.Tests 343 green; Application Free 5 green
- Security: CLEAN
- Senior: priors hold (intent, pending tokens, transactional remap, no wipe on upgrade)
- UI/UX: Go online form matches code-only auth patterns

### Residual notes
- XA0033 OpenJDK parse warning on Mobile Android build (environment)
- Do not push until asked
- Normal Register (not Go online / not intent login) while Free can still wipe — documented alternate path; More → Go online is the Free upgrade path
- Commits this slice: `85518ae`, `acb3a9f`, `4cb323b`, `1aceb1e` (+ this log)

---

# Unpushed Free-upgrade range Ralph (`origin/PlanNameCatalogue..HEAD`) — 25 Nov 2026

Scope: 5 local commits ahead of upstream (Free→online upgrade + prior Free-upgrade Ralph hardening/verdict).

## Iteration 1

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| Medium | Stale upgrade intent remaps Free rows into a different signed-in shop | Edge/Senior; Security residual; `LoginAsync` remapped on any Free+intent; bad licence left sticky intent | `FreeUpgradeIntentEmailKey`; Login remap only when email matches; clear intent on non-`REGISTER_FAILED`; tests |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Bugbot High/Medium | CLEAN on AuthService/AppStartup/Remap paths |
| Security medium+ | CLEAN — same-device SecureStorage; JWT sync tenancy |
| UI PasswordField / MaxLength / terms | Already present on `FreeUpgradePage` |
| Normal Register while Free wipe | Documented alternate path |

### Remaining open
None — continued in iteration 2.

## Iteration 2 — clean

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
None — no new verified High/Medium findings.

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Bugbot High/Medium | CLEAN after intent-email binding |
| Security medium+ | CLEAN; email match closes wrong-shop remap |
| Optional: clear intent on email-mismatch login | Low polish; remap already blocked; cleared on logout/`ClearTokensAsync` (Security residual) |
| Optional: intent == GetBusinessIdAsync on login | Low same-device consistency; Free BusinessId is the intent source |
| Edge: FreeUpgrade 11 + Mobile 345 green | Tests pass |
| UI/UX | Unchanged; prior PasswordField/MaxLength/terms adequate |

### Final verdict
- Bugbot: CLEAN
- Edge: FreeUpgrade 11; Mobile.Tests 345; Application Free 5
- Security: CLEAN
- Senior: intent+email, pending tokens, transactional remap hold
- UI/UX: Go online / More paths unchanged and adequate

### Residual notes
- Do not push until asked
- XA0033 OpenJDK parse warning (environment)
- Normal Register while Free can still wipe — documented alternate path
- Commits this unpushed Ralph: `e10b5f7` (+ this log); prior Free-upgrade commits unchanged

## Export / usage display (plans step 5) — Iteration 1 — 25 Nov 2026

### Slice
Working-tree export/usage: `GET /api/export`, `BusinessExportService`, subscription plan/staff meters, Free Home/More meters, receipt shop phone, web License download, mobile More export.

### Reviews run
1. Bugbot 2. Edge cases & boundaries 3. Security Review 4. Senior developer 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| Medium | More online plan/usage never refreshes on re-appear | Bugbot; `MorePage.OnAppearing` early-return only refreshed Free meters | Keep `_planUsageLabel`; refresh `PlanUsageLine()` on re-appear |
| Medium | Staff meter ignored pending invites (seat reservations) | Bugbot; `StaffPlanLimits.CanAddOne` vs `LicenseService` active-only count | `PendingInviteCount` on DTO; count open invites; web/mobile copy; invalidate license cache on invite/revoke/accept/deactivate/reactivate |
| Medium | Home Free meters showed `0/10` on load failure | Edge/UI; `HomePage.FillFreeMetersAsync` catch | Honest "Usage unavailable right now" + SR description |
| Medium | No API/web tests for export authz/read-only/plan fields | Senior/Security test gap | `LicensingApiTests` export + pending; `LicensePageTests` export; receipt phone share; `ShopExportApi.SafeFileName` |
| Low | Mobile export shown without `CanExport` UI gate | Security residual (server still enforces) | Hide More export when `CanExport == false` |
| Low | Content-Disposition path segment → cache file | Security residual / edge | `ShopExportApi.SafeFileName` + web `SafeExportFileName` |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security medium+ (authz/tenancy/PII/CSV) | Owner-only + `AllowWhenReadOnly`; JWT business id; JSON not CSV; no license secrets in payload |
| Manager sees export | `StaffRoles.CanManage` is Owner-only |
| `ShopPhoneOnReceipts` not checked on receipt VM | All paid entitlements set `ShopPhoneOnReceipts = true`; Free has no online receipts path |
| Export loads all orders into memory | Acceptable for v1 shop sizes; residual note if Production shops grow huge |
| BusinessExportService in Infrastructure (not Application) | Matches `LicenseService` controller pattern |
| Unicode shop name → stem "shop" | Sanitised stem; Content-Disposition still unique by date |

### Remaining open
None verified High/Medium after fixes. Re-run five passes as iteration 2.

### Residual notes
- Full `NeedleBase.sln` Android TFM still hits XA0033 OpenJDK parse (environment); verify with `-f net9.0` / non-android projects
- Do not push until asked
- On-device QA: More plan line after sync; Free meters; export share sheet

## Export / usage display — Iteration 2 — clean

### Reviews run
1. Bugbot (recheck) 2. Edge 3. Security 4. Senior 5. UI/UX

### Findings fixed
None — no new verified High/Medium findings.

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Bugbot High/Medium | CLEAN on recheck of Ralph fixes |
| Security medium+ | Prior review holds; SafeFileName + CanExport UI are defense-in-depth only |
| Edge: pending cache after invite | Covered by Invalidate + `Subscription_CountsPendingInvites_AsReservedSeats` |
| UI: Home failure meters | Honest copy; More Free path unchanged |

### Final verdict
- Bugbot: CLEAN
- Edge: Application Free/PlanCatalog 39; LicensingApi 24; StaffApi 28; LicensePage 11; Mobile ShopExport+receipt 9
- Security: CLEAN (Owner export, tenancy, no secrets)
- Senior: cache invalidation on seat changes; export tests landed
- UI/UX: plan refresh + pending copy + Free failure honesty

### Residual notes
- XA0033 OpenJDK on full Android TFM (environment)
- Do not push until asked
- On-device QA still recommended for More/Home meters and export share

## Unpushed e96be2a re-review — Iteration 1 — 25 Nov 2026

### Slice
`origin/PlanNameCatalogue..HEAD` = `e96be2a` (export/usage) plus follow-up fix commit.

### Reviews run
1. Bugbot 2. Edge 3. Security 4. Senior 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| Medium | Restored pre-step-5 subscription JSON defaults `CanExport=false`, hiding More export; re-appear did not rebuild License card after sync | Bugbot; `SubscriptionStatusStore` + `bool` default; `MorePage` early-return | `ShouldOfferExport` requires enriched `PlanCode` to deny; `PlanUsageLine` waits when `PlanCode` null; rebuild online slot on every More appear; LicenseGate tests |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security medium+ | CLEAN — Owner export, tenancy, SafeFileName, no secrets |
| Full-shop export memory | Residual v1; Owner-only self-scoped |
| Web `CanExport` UI | Server always returns enriched DTO (no SecureStorage restore) |
| Receipt phone SR label | Phone is visible companion to shop name; not a blocker |

### Remaining open
None — iteration 2 clean recheck.

## Unpushed e96be2a re-review — Iteration 2 — clean

### Reviews run
Bugbot recheck of CanExport/PlanUsageLine/rebuild; Security residual; Edge tests green; Senior; UI/UX.

### Findings fixed
None.

### Final verdict
- Bugbot: CLEAN
- Edge: LicenseGate 11; LicensingApi 24; ShopExport covered
- Security: CLEAN
- Senior: rebuild + PlanCode sentinel for schema drift
- UI/UX: Export/plan meters honest with stale cache

### Residual notes
- XA0033 OpenJDK on Android TFM (environment)
- Do not push until asked
- On-device: upgrade from pre-export app build, open More before first sync, confirm Export still shown then after sync

## Unpushed e96be2a..0bdebc7 re-review — Iteration 1 — clean — 25 Nov 2026

### Slice
`origin/PlanNameCatalogue..HEAD`: export/usage (`e96be2a`) + CanExport cache fix (`0bdebc7`). Working tree clean aside from Ralph state.

### Reviews run
1. Bugbot (branch + focused MorePage/export files) 2. Edge 3. Security 4. Senior 5. UI/UX

### Findings fixed
None — no new verified High/Medium.

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Bugbot High/Medium | Focused re-read of MorePage/Home/ShopExportApi/BusinessExport/LicenseService/Staff Invalidate: CLEAN; earlier validator-dropped candidate not reproduced |
| Security medium+ | CLEAN — Owner export, tenancy, SafeFileName, CanExport UI fail-open only with API enforcement |
| Uri `new Uri(base, "api/export")` | Same pattern as `StaffApi`/`HttpSyncApi`; `ApiSettings.BaseUrl` defaults with trailing `/` |
| Full-shop export memory | Residual v1 Owner-scoped |
| Home Free meters `0/10` when businessId missing | Broken Free session; catch path already honest; rare |
| Online More rebuild every appear | Intentional for gate refresh; cheap UI |
| Receipt phone without extra SR description | Visible under shop name; not a11y blocker |

### Final verdict
- Bugbot: CLEAN
- Edge: LicenseGate+ShopExport+receipt 20; LicensingApi 24; LicensePage 11; Free/PlanCatalog 39
- Security: CLEAN
- Senior: Invalidate on seat changes; PlanCode sentinel for schema drift hold
- UI/UX: ShouldOfferExport + rebuild + Free failure copy adequate

### Residual notes
- XA0033 OpenJDK on Android TFM (environment)
- Do not push until asked
- On-device: pre-export app → upgrade → More before first sync still shows Export

---

# Paid emails (plans step 6) — Ralph review log

## Iteration 1 — 26 Nov 2026

### Slice
Working-tree diff: PlanEmailService/Worker, OrderService + StaffService hooks, EmailTemplates, Domain watermarks, migration `PaidPlanEmails`, landing copy, tests.

### Reviews run
1. Bugbot (subagent + code re-read) 2. Edge 3. Security (subagent + code re-read) 4. Senior 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| High | Bulk reassign queued up to 2000 `order_assigned` mails; `EmailQueue.Capacity=200` DropWrite → most lost | `StaffService.cs` post-commit loop; `EmailQueue.cs` Capacity=200; Bugbot | `NotifyBulkAssignmentAsync` + `OrdersAssignedBulk` digest (one mail); single-order path unchanged |
| Medium | Insider SMTP / inbox flood via reassign | Security review; same loop | Same digest (also caps volume to 1 mail per reassign) |
| Medium | Queue-then-mark: crash after `TryQueue` before watermark → double-send next pass | `PlanEmailService` due/monthly/weekly paths | Claim watermark first; restore/clear if `TryQueue` fails |
| Low | Assignment queue-full only logged at Debug | `PlanEmailService.NotifyAssignmentAsync` | `LogWarning` when not queued |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| HTML/header injection in paid templates | `H()` / `OneLine` / http(s)-only `Link`; `PlanEmailTests` asserts escaping for monthly/weekly/assigned/due/bulk |
| Tenant leak via `IgnoreQueryFilters` | Predicates always include `BusinessId`; assignee join requires active membership for that shop |
| PII/secrets in logs | Debug/Warning log order/business ids only; `EmailSendingService` already masks recipients; bodies never logged |
| Per-order assignment on create/update | Product: “emails when an order is assigned”; one mail per intentional assign is required; abuse volume is low vs reassign |
| Customer join on `CustomerId` only (due query) | Order/Customer ids are global ULIDs; corrupt cross-tenant id not reachable via API |
| Starter due rows marked without send | Prevents hot re-scan; upgrade same day may miss due mail — accepted tradeoff (documented) |
| Due worker N+1 assignee lookups | Capped by `DueBatchSize=80`; same style as dashboard multi-count; OK for current shop sizes |
| Multi-instance claim race | Deploy is single Api process (MonsterASP); claim-first is sufficient |
| UI/UX a11y on app screens | No new MAUI/Razor interactive screens; landing highlight text only; email HTML is transactional plain layout |
| Landing “coming soon” removal | Covered by `LandingPageTests` |

### Remaining open
None verified High/Medium left in slice.

### Residual notes (humans)
- **Legal:** Privacy/Terms still emphasise invite + password-reset email; paid summaries/assignment/due are now live — update copy when ready (do not invent clauses in this loop).
- Full `NeedleBase.sln` Release can fail XA0033 (OpenJDK version parse) on this machine; non-Android projects build 0 warnings.
- Standing rules: no git commit until the user says `commit`.
- On-device: not applicable for email worker; staging SMTP smoke (monthly/weekly after 06:00 Accra) still recommended.

### Tests re-run
- `PlanEmailTests` (Application): passed
- `StaffApiTests` Assignment / DueMonthly / Reassign bulk digest: passed
- Domain/Application/Infrastructure/Api/Web/Mobile.Data Release `-warnaserror`: passed

### Final verdict (iteration 1)
- Bugbot: CLEAN (after digest + claim-first)
- Edge: CLEAN for verified axes; Starter-upgrade miss dismissed
- Security: CLEAN (after digest)
- Senior: CLEAN for slice scope
- UI/UX: CLEAN (N/A app UI; landing + email templates OK)


## Iteration 2 — 26 Nov 2026

### Reviews run
1. Bugbot (subagent re-review) 2. Edge 3. Security (subagent re-review: CLEAN medium+) 4. Senior 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| High | `DueEmailSentForDate` cleared only when `DueDate` changes, not when assignee changes → new tailor misses day-of due email after reassign/update | `Order.ApplyHeader` lines 217–220; Bugbot; path: mark due sent → `Reassign`/`UpdateHeader` same due → watermark stuck | Clear watermark when assignee changes too; domain + API tests |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security medium+ after digest | Security re-review CLEAN: one digest per reassign, templates escaped, Owner-only reassign, tenant-scoped memberships, masked logs |
| Owner repeat-reassign digests | Authorized Owner, one mail/call, plan-gated — not cross-tenant escalation |
| UI/UX | Still no new interactive screens in slice |

### Remaining open
None verified High/Medium.

### Residual notes
- Legal Privacy/Terms under-describe paid emails (human)
- No commit until user says `commit`
- XA0033 Android JDK env issue

### Tests re-run
- PlanEmailTests: passed (incl. reassign clears watermark)
- StaffApiTests PlanEmails (5): passed incl. `Reassign_clears_due_watermark_so_new_assignee_gets_due_email`

### Final verdict (iteration 2)
- Bugbot: CLEAN
- Edge: CLEAN (assignee/due watermark axis covered)
- Security: CLEAN
- Senior: CLEAN
- UI/UX: CLEAN


## Iteration 3 — 26 Nov 2026

### Reviews run
1. Bugbot 2. Edge 3. Security (CLEAN medium+) 4. Senior 5. UI/UX  
Prompt step 4 (commit) executed after clean verdict.

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| Medium | Assignment email queued inside sync `InTransactionAsync` before status step; Failed → rollback but SMTP queue kept the mail | `SyncService.PushAsync` + `OrderService.CreateAsync` Notify after SaveChanges; Bugbot | `PlanEmailAssignmentBuffer`: defer when `HasActiveTransaction`; flush after commit in SyncService + OrderService.UpdateAsync; clear on rollback |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security medium+ | Re-review CLEAN: digest, watermark clear, tenancy, Owner-only reassign |
| UI/UX interactive | Landing highlight strings only; email HTML transactional |
| Edge: empty bulk | `NotifyBulkAssignmentAsync` no-ops on empty; single → NotifyAssignment |
| Edge: email off | `IsConfigured` gates; worker skips |
| Senior: additive migration | Nullable columns + indexes; safe |

### Remaining open
None verified High/Medium.

### Residual notes
- Legal Privacy/Terms still under-describe paid emails
- XA0033 Android JDK on full sln build (env)
- Do not push until asked

### Tests
- PlanEmail* Application: 8 passed (buffer Clear/Flush)
- StaffApiTests PlanEmails: 5 passed
- Commit: local only after this iteration

### Final verdict
Five passes CLEAN after buffer fix; committing slice.


---

# Unpushed commits Ralph review (origin/PlanNameCatalogue..HEAD)

## Iteration 1 — 26 Nov 2026

### Scope
Unpushed: `203f866` Ship paid-plan emails with Ralph hardening (+ follow-up fix commit).

### Reviews run
1. Bugbot (×2, scoped to paid emails) 2. Edge 3. Security 4. Senior 5. UI/UX

### Findings fixed
| Severity | Finding | Evidence | Fix |
|----------|---------|----------|-----|
| Medium | Read-only shops advanced monthly/weekly/due watermarks via `Mark*`, so renewal in the same period never got that summary/due mail | `PlanEmailService` `!MaySendPlanEmails \|\| !Entitlement` → Mark; Bugbot | Skip read-only without marking; only mark when plan lacks entitlement; test `ReadOnly_does_not_advance_monthly_watermark` |

### Findings dismissed (with evidence)
| Finding | Evidence |
|---------|----------|
| Security medium+ on unpushed paid-emails | CLEAN: digest, deferral buffer, tenancy predicates, Owner reassign, template escape |
| Starter due mark-without-send | Still correct — no entitlement; upgrade same-day miss accepted |
| UI/UX | No new interactive UI in unpushed commit |
| Due N+1 assignee lookups | Batch-capped; residual scale only |
| Read-only re-scan every 15m | Correctness over skip; few read-only shops |

### Remaining open
None verified High/Medium.

### Residual notes
- Legal Privacy/Terms under-describe paid emails
- XA0033 Android JDK env
- Do not push until asked

### Tests
PlanEmails Api filter: 6 passed (incl. read-only watermark)

### Final verdict
Five passes CLEAN after read-only watermark fix. Committing follow-up.


# Ralph Loop v4 — Unpushed commits (origin/PlanNameCatalogue..HEAD)

## Iteration 1 — 2026-11-26T08:05:42Z (run_id=20261126T080542Z-285c23)

### Snapshot
```
cmd: git status --porcelain
out:
?? .cursor/ralph/
?? .ralph-20261126T080542Z-285c23/

cmd: git diff --stat origin/PlanNameCatalogue...HEAD
out: 31 files changed, 3352 insertions(+), 37 deletions(-)
```
Dirty outside slice (not owned by this run): `?? .cursor/ralph/` — not stashed/modified (G6). Proceeded with read-only review of committed unpushed range.

### Discovery
- Root: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead of `origin/PlanNameCatalogue` by 2: `e52d98a`, `203f866`
- Slice: `origin/PlanNameCatalogue...HEAD` (paid-plan emails)
- Commit authorization: none (`git config ralph.commit-authorization` unset; `RALPH_COMMIT_AUTHORIZED` unset; prompt does not authorize)
- Postgres: `needlebase-postgres-1` Up on `0.0.0.0:5435->5432/tcp`
- Canonical gates (CI): `dotnet build … -c Release -warnaserror`; `dotnet test … -c Release`; no separate lint tool
- Full solution / Android: XA0033 OpenJDK risk → not used; per-project builds matching CI jobs
- Perf harness: no BenchmarkDotNet in repo for email worker
- Browser/a11y/mobile emulator: not used this iteration

### Gate state table
| gate | state | command | output tail |
|------|-------|---------|-------------|
| build | PASS | `dotnet build tests/NeedleBase.{Application,Api,Web}.Tests/*.csproj -c Release -warnaserror --no-incremental` | `Build succeeded. 0 Warning(s) 0 Error(s)` (each) |
| lint | PASS | same builds with `-warnaserror` (CI has no separate lint) | `0 Warning(s) 0 Error(s)` |
| test | PASS | `dotnet test … --filter PlanEmail\|AssignmentEmail_\|…` + Landing | App 8 passed; Api PlanEmails 6 passed; Web Landing 2 passed; Skipped 0 |
| performance | N/A | classification **B** (background PlanEmailWorker/queries); no email bench harness | `grep BenchmarkDotNet` → no harness; evidence recorded |

Optional:
| gate | state | evidence |
|------|-------|----------|
| a11y (axe/pa11y) | N/A | slice UI change is marketing copy strings only; no axe/pa11y harness in repo |
| security scanner | N/A | Security Review subagent CLEAN medium+; no npm/pip surface in slice |

### Pass ledger
| pass | gate state | tools invoked | findings cited | dismissed with evidence |
|------|------------|---------------|----------------|-------------------------|
| 1 Bugs/control flow | PASS | Bugbot Task; `grep`/`sed` PlanEmailService, Order.ApplyHeader, Sync/OrderService flush | none new | claim-first + restore, buffer flush/clear, due clear on reassign present in e52d98a/203f866 |
| 2 Edge/boundaries | PASS | `sed` PlanEmailService read-only + entitlement paths; buffer source | none | read-only skip-without-mark intentional; Starter mark-without-send accepted product tradeoff |
| 3 Security | PASS | Security Review Task | none medium+ | tenancy, Owner bulk, template escape, MaySendPlanEmails, buffer honesty |
| 4 Senior | PASS | migration Up sed; consumer grep; CI workflow grep; LocalDb Ignore | none blocking | additive nullable columns + indexes; Down present; mobile ignores server-only watermark |
| 5 UI/UX | PASS | LandingSalesInfo sed; LandingPageTests grep | none | copy-only highlights; Landing asserts present; no interactive UI |

### Findings
#### Fixed
None this iteration (no autonomous-fix candidates; Bugbot/Security clean after prior e52d98a).

#### Dismissed
| id | severity | confidence | citation | evidence |
|----|----------|------------|----------|----------|
| D1 read-only watermark abuse | P1 candidate triaged | High | PlanEmailService:216-220,310-314 | Security Review: not abusable; Api test `ReadOnly_does_not_advance_monthly_watermark` |
| D2 Starter mark-without-send same-day upgrade miss | P3 | High | PlanEmailService:223-227 | intentional; endless re-scan avoidance |
| D3 read-only rescans every poll | P4 | Medium | PlanEmailService continue without mark | correctness; batch-capped; not SMTP flood |

#### Open items
None [UNVERIFIED] blocking.

#### Out-of-scope (noted)
- Legal Privacy/Terms under-describe paid emails (docs residual)
- Android full build XA0033 in this environment
- Pre-existing untracked `.cursor/ralph/` (unknown ownership; not touched)

### Commit
Not performed — no commit authorization; no code changes in this iteration.

### Self-audit
- All Fixed/Dismissed have citations
- Pass ledger 5/5 with tools
- Gate states recorded
- Perf N/A with classification B + no harness evidence
- No "Fixed" without citation


### Teardown
```
cmd: hash-verify + unlink owned files under .ralph-20261126T080542Z-285c23/; rmdir namespace
out: (see below)
```
.ralph-20261126T080542Z-285c23/snapshot.txt: deleted
.ralph-20261126T080542Z-285c23/gate_build_app.txt: deleted
.ralph-20261126T080542Z-285c23/gate_build_api.txt: deleted
.ralph-20261126T080542Z-285c23/gate_build_web.txt: deleted
.ralph-20261126T080542Z-285c23/gate_test_app.txt: deleted
.ralph-20261126T080542Z-285c23/gate_test_api_plan.txt: deleted
.ralph-20261126T080542Z-285c23/gate_test_web.txt: deleted
.ralph-20261126T080542Z-285c23/manifest.json: deleted-ns-content
.ralph-20261126T080542Z-285c23/.ralph-owned-20261126T080542Z-285c23: deleted-ns-content
.ralph-20261126T080542Z-285c23: deleted

```
cmd: git status --porcelain (post-teardown)
out:
 M REVIEW_LOG.md
?? .cursor/ralph/
```
- Owned namespace deleted (hash-matched files).
- `.cursor/ralph/` unknown ownership — not deleted (G6).
- `REVIEW_LOG.md` modified by this loop for operator review; commit not authorized.

### Status
**COMPLETE WITH NOTES** — mandatory gates PASS; no blocking findings; optional a11y N/A; residual notes documented; no commit authorization (no code changes).



---

## Ralph v4 — iteration 1 — Workshop step 7a (PDF + customer email + PDF attachment + legal)

**run_id:** `20261126T094025Z-f3852a`  
**slice:** working-tree diff on `PlanNameCatalogue` @ `e52d98a` (PDF receipts, optional Customer.Email, customer email channel, receipt PDF attachment, Privacy/Terms)  
**commit authorization:** none (`ralph.commit-authorization` unset; `RALPH_COMMIT_AUTHORIZED` unset; prompt did not authorize)

### Snapshot
```
cmd: git status --porcelain | head
out: (56 modified tracked + untracked customer-email/receipt/legal files; see discovery)
cmd: git diff --stat HEAD | tail
out: 56 files changed, ~933 insertions(+), 136 deletions(-) (tracked only; untracked extra)
```

### Discovery
- Root: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue`
- Solution: `NeedleBase.sln`; projects Api/Application/Domain/Infrastructure/Web/Mobile/Mobile.Data + 5 test projects
- Canonical verify: CI builds per test project `-c Release --no-incremental -warnaserror`; full `dotnet test NeedleBase.sln -c Release`; Android `net9.0-android` in CI (local JDK parse BLOCKED)
- Runtime: TestDatabase PostgreSQL available for Api.Tests; no mobile emulator; no browser a11y harness; no SMTP real send (CapturingTransport)
- Dependency graph (touched): `EmailMessage` → EmailQueue/SmtpTransport/all templates; `CustomerEmailOutbox` ← SaveChanges interceptor (REST+sync); consent API ← Mobile StaffApi; legal pages ×3 copies

### Pass ledger

| pass | gate state | tools invoked | findings cited | dismissed |
|------|------------|---------------|----------------|-----------|
| 1 Bugs | PASS | Read CustomerEmailOutbox/Interceptor; `dotnet test …CustomerEmailChannelTests` | F1 SMTP-off marks Sent; F2 multi-pay paid sum | — |
| 2 Edge | PASS | Read Outbox paid maps; channel tests TwoPayments/SmtpOff | (same F1/F2) | Queue-full after Sent recorded — P3 residual |
| 3 Security | PASS | Read SmtpTransport/EmailAddresses/Controller auth; diff attachments | F3 MIME name/content-type hardening | Tenancy via query filters — OK |
| 4 Senior | PASS | Read migrations/DI; build/test gates; classify perf B | F1/F2; paid-sum query batch | No EF rollback of Sent without SMTP — fixed by skip Collect |
| 5 UI/UX | PASS | Read CustomerDetailPage/VM; Privacy/Terms pages | — | Emulator screenshots N/A; SemanticProperties present |

### Findings — Fixed

**F1 — P1 High — SMTP off still wrote `CustomerEmailSent` (never queued)**  
`CustomerEmailSaveInterceptor.cs:24-46` — Collect ran whenever SaveChanges ran; Flush skipped when `!IsConfigured`, leaving permanent “sent” rows.  
cmd: `dotnet test …CustomerEmailChannelTests.SmtpOff_DoesNotMarkSent_WhenPaymentRecorded`  
out: `Passed! … Total: 3`  
Fix: skip Collect unless `_email.IsConfigured`.

**F2 — P1 High — multi-payment SaveChanges under-counted paid-so-far**  
`CustomerEmailOutbox.cs` (pre-fix) added only the current Added payment to the DB sum; sync batch of 2 payments → each receipt missed the sibling.  
cmd: `…TwoPaymentsSameSave_PaidSoFarIncludesBoth`  
out: Passed; asserts `Paid so far: GH₵ 500.00` on both.  
Fix: one GroupBy DB sum + sum of all new payments per order.

**F3 — P3 Low — attachment MIME name/type hardening**  
`SmtpTransport.cs` — basename-only filename; reject odd ContentType before `ContentType.Parse`.

### Findings — Dismissed
- Cross-tenant consent: global query filters + RequireManagerOrOwner — OK (code review).
- PDF bytes in EmailQueue: small on-demand PDFs; Capacity 200 — acceptable (P4 note).

### Open / residual
- [UNVERIFIED] TryQueue false (queue full) after Sent committed — rare; no re-send.
- Android `net9.0-android` local build BLOCKED (XA0033 OpenJDK version string) — CI has separate job; Mobile.Tests net9.0 PASS.
- No device/emulator UI proof for consent toggle (code+semantics reviewed).
- No commit (authorization absent).

### Gate state table

| gate | state | command | output tail |
|------|-------|---------|-------------|
| Build (Api.Tests) | PASS | `dotnet build tests/NeedleBase.Api.Tests/… -c Release --no-incremental -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Build (Web.Tests) | PASS | same pattern Web.Tests | succeeded 0/0 |
| Build (Application.Tests) | PASS | same | succeeded 0/0 |
| Build (Mobile.Tests) | PASS | same | succeeded 0/0 |
| Build (sln + android) | BLOCKED | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `XA0033: Failed to get the Java SDK version… openjdk version "17.0.21.0.3"` |
| Lint | PASS | `-warnaserror` on project builds (no separate linter) | 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` | all Passed; Api 335, Mobile 355, Web 205, App 311, Domain 86; Failed!: 0 |
| Performance | N/A | class **B** (SaveChanges interceptor / sync); no bench harness | reduced N+1 SumAsync → single GroupBy (correctness-driven) |

### Commit
Not performed — no commit authorization.

### Self-audit
- Fixed entries have citations + tests
- Pass ledger 5/5 with tools
- Gate states recorded
- Perf N/A with class B evidence
- Unauthorized scope expansions: none

### Teardown
(see following block after ownership-safe cleanup)

### Status
**COMPLETE WITH NOTES** — runnable mandatory gates PASS; android TFM BLOCKED (env); residual notes; working tree dirty for operator; no commit.


#### Teardown outcomes (iteration 1)
```
cmd: ownership-safe delete of .ralph-20261126T094025Z-f3852a/ (marker match)
out: .ralph-20261126T094025Z-f3852a: deleted
cmd: ls -d .ralph-* 
out: no .ralph-* namespaces
cmd: git status --porcelain (post-teardown)
out: dirty slice remains (PDF/email/legal + REVIEW_LOG); ?? .cursor/ralph/ unknown ownership — not touched (G6)
```


---

## Ralph v4 — iteration 2 — Workshop step 7a (post-fix re-review)

**run_id:** `20261126T105342Z-1ca7be`  
**slice:** same working-tree as iteration 1 (PDF receipts + customer email channel + PDF attachment + legal) on `PlanNameCatalogue` @ `e52d98a`  
**commit authorization:** none

### Snapshot
```
cmd: git status --porcelain | wc -l
out: 74
cmd: git diff --stat HEAD | tail -1
out: 56 files changed, 1035 insertions(+), 136 deletions(-)
```
Extra paths outside product slice: `.cursor/ralph/` (unknown ownership — not touched).

### Discovery
Carried-forward from iteration 1 (no build/lint/CI/dependency config changes; auth still unset). Refreshed snapshot above. Canonical builds remain CI per-test-project `-c Release --no-incremental -warnaserror`; `net9.0-android` still BLOCKED locally (XA0033). No benchmark harness (`find *Bench*` empty).

### Pass ledger

| pass | gate state | tools invoked | findings cited | dismissed |
|------|------------|---------------|----------------|-----------|
| 1 Bugs | PASS | Read Outbox/Interceptor post-F1/F2; `dotnet test …CustomerEmailChannelTests` (4 passed) | — | F1/F2 remain fixed |
| 2 Edge | PASS | Read SyncService SameCustomer/IsStale; Outbox paid maps | — | Old-app Email null wipe — P2 Medium residual (stale-guarded) |
| 3 Security | PASS | Read SmtpTransport hardening; AuditCapture Email mask; Controller policies | — | Tenancy/consent OK |
| 4 Senior | PASS | Migrations list; CI build cmds; class B perf; test integrity | F4 stale XML docs | Queue-full after Sent — residual P3 |
| 5 UI/UX | PASS | Read CustomerEditPage.xaml Email Keyboard+semantics; legal Last updated grep | — | Emulator N/A |

### Findings — Fixed

**F4 — P3 Low High — stale “does not email customers yet” comments**  
`Customer.cs:11`, `CustomerDtos.cs:88/131`, `LocalSchemaMigrator.cs:237` still claimed email was contact-only after the channel shipped.  
cmd: `grep -n "does not email\|Not used to email\|not used for sending" …`  
out: matched those four sites before edit; comments updated to mention opt-in transactional email.

### Findings — Dismissed
- Iter1 F1/F2/F3: re-verified by CustomerEmailChannelTests + template PDF tests (Passed).
- Cross-tenant consent: query filters + RequireManagerOrOwner (code).
- Email Entry a11y: `Keyboard="Email"`, SemanticProperties present (`CustomerEditPage.xaml:75-93`).

### Open / residual
- [UNVERIFIED product] Mixed old/new mobile: Lenient sync with `Email: null` can clear server email if BaseModified allows (SameCustomer + IsStale normally conflict). P2 Medium — no autonomous fix without product rule for “omit vs clear”.
- TryQueue false after Sent committed — rare P3.
- Out-of-scope flakes under parallel Api suite: `EmailQueueTests.FailingMessage…` (695ms > 250ms) and `TailorOfflineCreate_PastNew…` (“order not in pull”); each passes alone; full Api suite green on re-run (335/335).
- Android TFM BLOCKED (XA0033).
- No commit.

### Gate state table

| gate | state | command | output tail |
|------|-------|---------|-------------|
| Build Api/Web/App/Mobile/Domain.Tests | PASS | `dotnet build tests/… -c Release --no-incremental -warnaserror` | `0 Error(s)` each; exits 0 |
| Build net9.0-android | BLOCKED | `dotnet build src/NeedleBase.Mobile/… -f net9.0-android -c Debug -warnaserror` | `XA0033: … openjdk version "17.0.21.0.3"` |
| Lint | PASS | `-warnaserror` on above | 0 warnings |
| Test | PASS | Domain/App/Web/Mobile all green; Api `Passed! … 335` after flake re-run (`/tmp/r2-api-full2.txt`) | Failed!: 0 on final Api run |
| Performance | N/A | class **B**; no harness | evidence: no Bench projects |

### Commit
Not performed — no commit authorization.

### Self-audit
- Fixed/Dismissed cited
- Pass ledger 5/5 with tools
- Gate states recorded
- Perf N/A evidenced
- No unauthorized scope expansion (flake tests not edited)

### Teardown
(see next)

### Status
**COMPLETE WITH NOTES** — mandatory runnable gates PASS; android BLOCKED; residuals documented; no commit.


#### Teardown outcomes (iteration 2)
```
cmd: ownership-safe delete .ralph-20261126T105342Z-1ca7be/
out: .ralph-20261126T105342Z-1ca7be: deleted
cmd: ls -d .ralph-*
out: no .ralph-*
cmd: git status --porcelain | wc -l
out: dirty slice remains; ?? .cursor/ralph/ not touched (G6)
```


---

## Ralph v4 — iteration 3 — full command run (no skipped gates)

**run_id:** `20261126T110239Z-d339f3`  
**slice:** working-tree Workshop 7a (PDF + customer email + attachment + legal)  
**commit authorization:** none (`git config ralph.commit-authorization` exit 1; `RALPH_COMMIT_AUTHORIZED=unset`; prompt does not authorize)

### Snapshot (verbatim commands)
```
cmd: git status --porcelain
out: (74 paths) includes M skills/legal/src/tests + ?? customer-email/receipt files + ?? .cursor/ralph/
cmd: git diff --stat HEAD
out: 56 files changed, 1122 insertions(+), 136 deletions(-)
```
Outside-slice path (not modified by loop): `?? .cursor/ralph/` — unknown ownership; left alone (G6).

### Discovery (full re-run this iteration)
```
cmd: pwd; git rev-parse --show-toplevel; git branch --show-current; git rev-parse HEAD
out: /home/helmut/Documents/My Projects/NeedleBase
     PlanNameCatalogue
     e52d98a498a5d60678dba5fb0b6ec8afb8880b7c
cmd: ls -1 NeedleBase.sln src tests
out: NeedleBase.sln; Api Application Domain Infrastructure Mobile Mobile.Data Web; 5 test projects
cmd: grep standing-rules / CI build lines
out: standing-rules: `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`
     CI: per-test-project build+test; also `dotnet build …Mobile.csproj -f net9.0-android -c Debug -warnaserror`
cmd: find …*bench*
out: bench_count=0
cmd: java -version
out: openjdk version "17.0.21.0.3" 2026-10-24 …
cmd: env ConnectionStrings__DefaultConnection
out: unset (Api.Tests uses TestDatabase from factory)
Runtime: TestDatabase available via Api.Tests; no emulator; no browser a11y; no real SMTP.
Dep graph: EmailAttachment/EmailMessage → SmtpTransport/EmailQueue/templates; CustomerEmailOutbox ← SaveChanges interceptor (REST+sync); consent API ← StaffApi; 52 code refs counted.
```

### Pass ledger

| pass | gate state | tools invoked | findings | dismissed |
|------|------------|---------------|----------|-----------|
| 1 Bugs | PASS | `sed` interceptor/outbox; `dotnet test …CustomerEmailChannelTests` | none new | F1/F2 still present in code; tests Passed 3 |
| 2 Edge | PASS | `sed` SameCustomer + Flush; Application template/PDF tests | none new | TryQueue ignore return — residual; sync Email null — residual |
| 3 Security | PASS | `sed` Controller/SmtpTransport/AuditCapture; Domain EmailAddresses tests | none new | RequireStaff/ManagerOrOwner; basename ContentType; Email masked |
| 4 Senior | PASS | `ls` migrations; `find` bench=0; `sed` DI; `grep Skip` on new tests | none new | class B → perf N/A; migrations present; no Skip in new tests |
| 5 UI/UX | PASS | `sed` CustomerDetail/Edit XAML; `grep` legal sync; LegalPagesTests | none new | Keyboard=Email; semantics; legal Last updated 26 Nov; Legal 4 passed |

### Findings — Fixed
None this iteration (no new P0–P2 High).

### Findings — Dismissed (with evidence)
- SMTP-off Collect skip still in place: `CustomerEmailSaveInterceptor.cs:26-44` + channel tests Passed 3.
- Multi-pay paid map still in place: `CustomerEmailOutbox.cs:142-171` + `TwoPaymentsSameSave` covered in channel suite.
- Attachment MIME hardening: `SmtpTransport.cs:44-59`.

### Open items
- Standing-rules / CI android **Build BLOCKED** by XA0033 (OpenJDK version string `17.0.21.0.3` not parsed). Operator must fix JDK tooling or exclude android TFM locally.
- Residual: Lenient sync `Email:null` clear risk (P2 Medium); TryQueue-full after Sent (P3).
- No commit authorization.

### Out-of-scope
- `?? .cursor/ralph/` unknown ownership.

### Gate state table

| gate | state | command | output tail |
|------|-------|---------|-------------|
| Build (standing-rules sln) | **BLOCKED** | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `Build FAILED.` `error XA0033: … openjdk version "17.0.21.0.3"` `SLN_EXIT:1` |
| Build (CI Api/Web/Mobile/App/Domain.Tests) | PASS | per-project `--no-incremental -warnaserror` | each `0 Warning(s) 0 Error(s)` exit 0 |
| Build (CI android) | **BLOCKED** | `dotnet build src/NeedleBase.Mobile/… -f net9.0-android -c Debug -warnaserror` | `XA0033` `AND:1` |
| Lint | PASS | `-warnaserror` on CI project builds that executed | 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` | Domain 86, App 311, Web 205, Mobile 355, Api 335; Failed!: 0; TEST_PIPE:0 |
| Performance | N/A | class **B**; `find *bench*` → 0 | no harness |

**Overall status rule:** mandatory Build from standing-rules is BLOCKED → loop status **BLOCKED** (not COMPLETE).

### Commit
Not performed — no commit authorization.

### Self-audit
- 5/5 passes with tool invocations
- No Fixed claims without citations (none Fixed)
- Perf N/A evidenced
- Gate states recorded including BLOCKED build
- Did not invent substitute build as the sole “PASS”

### Teardown
(see following)

### Status
**BLOCKED** — standing-rules solution build and CI android build cannot execute successfully in this environment (XA0033). Tests and non-android CI project builds PASS. No new code fixes this iteration.


#### Teardown outcomes (iteration 3)
```
cmd: ownership-safe delete .ralph-20261126T110239Z-d339f3/
out: manifest_ok 20261126T110239Z-d339f3
     .ralph-20261126T110239Z-d339f3: deleted
cmd: ls -d .ralph-*
out: ls: cannot access '.ralph-*': No such file or directory
cmd: git status --porcelain | wc -l
out: dirty slice remains (product + REVIEW_LOG); ?? .cursor/ralph/ not touched
```

---

## Ralph Balanced — iteration 1 (2026-11-26)

### Discovery
- Root: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` @ `e52d98a`
- Slice: customer email channel (optional Email, consent, outbox+PDF receipt, legal sync, mobile UI) — 74 dirty paths
- Canonical build (standing-rules): `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`
- Canonical CI builds: per test project `-warnaserror`; android TFM `dotnet build … -f net9.0-android -c Debug -warnaserror`
- Bench harnesses: 0 (`find *bench*` empty) → perf N/A for class B
- Runtime: default OpenJDK `17.0.21.0.3` breaks XA version parse; Android Studio JBR `/opt/android-studio/jbr` (`21.0.10`) unblocks android/sln
- Commit authorization: **this prompt** (`commit: authorized`)

### Snapshot
```
cmd: git status --porcelain | wc -l
out: 74
cmd: git diff --stat (tracked)
out: 56 files changed, 1228 insertions(+), 136 deletions(-)  (+ untracked email channel files)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | grep outbox/interceptor; read CustomerEmailOutbox/SaveInterceptor | none new | SMTP-off Collect skip; multi-pay paid map |
| 2 Edge | PASS | grep Sync Email; Customer.Update; TryQueue | Open: Email null clear (P2 Med); TryQueue ignore (P3) | multi-pay GroupBy DB+Added |
| 3 Security | PASS | Authorize policies; AuditMask; Path.GetFileName; ContentType guard | none | consent authz; PII mask; MIME harden |
| 4 Senior | PASS | migrations Up; perf class B; warnaserror builds; tests | none | migrations additive; legal 26 Nov synced |
| 5 UI/UX | PASS | CustomerEdit/Detail XAML SemanticProperties | none | email Entry + consent UI present |

### Gate state table
| gate | state | command | output tail |
|------|-------|---------|-------------|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` on sln + CI project builds | 0 Warning(s) |
| Test | PASS | `dotnet test` Domain/App/Web/Mobile/Api `-c Release --no-build` | Domain 86, App 311, Web 205, Mobile 355, Api 335; Failed 0 |
| Perf | N/A | class B; `find *bench*` → 0 | no harness |

Note: default system JDK yields XA0033; gate PASS requires `JAVA_HOME=/opt/android-studio/jbr` in this environment.

### Findings
**Fixed:** none this iteration (prior slice fixes already in tree).

**Dismissed (with evidence):**
- SMTP-off skips Collect — `CustomerEmailSaveInterceptor.cs:40-44` `"Skip when SMTP is off…"` + `_email.IsConfigured`
- Multi-pay paid-so-far — `CustomerEmailOutbox.cs:142-171` DB GroupBy + paidNewMap
- MIME basename/ContentType — `SmtpTransport.cs:46-62`
- Consent policies — `CustomerEmailController.cs:25,39` RequireStaff / RequireManagerOrOwner
- Legal sync 26 Nov 2026 — Privacy/Terms docs + Web + MAUI

**Open:**
- [UNVERIFIED product] Sync/REST `Email: null` clears stored email via `Customer.Update` (`Customer.cs:46-48`, `CustomerService.cs:221-227`). P2 Medium — needs omit-vs-clear product rule.
- TryQueue return ignored after Sent row (`CustomerEmailOutbox.cs:201`). P3 Low.

**Out-of-scope:** `.cursor/ralph/` unknown ownership — not touched; not committed.

### Teardown
No loop-owned artifacts created this run (no `.ralph-*` namespace). Left working tree for commit.

### Commit
Authorized by Ralph Balanced prompt. Performed after gates PASS and no P0/P1 open.

### Status
**COMPLETE WITH NOTES** — mandatory gates PASS; residual P2/P3 recorded; JDK note for local android builds.

---

## Ralph Balanced — iteration 1 (empty working-tree re-verify) 2026-11-26

### Discovery
- Root: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` @ `46bac03` (ahead of origin by 3)
- Working-tree product slice: **empty** (`git diff` empty; only `?? .cursor/ralph/` sentinel)
- Canonical build: `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (JBR when needed)
- Bench: 0 harnesses
- Commit authorization: this prompt (`commit: authorized`)

### Snapshot
```
cmd: git status --porcelain
out: ?? .cursor/ralph/   (pre-teardown)
cmd: git diff --stat
out: (empty)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | sed interceptor/outbox @ HEAD | none new | SMTP-off Collect skip still present |
| 2 Edge | PASS | sed Customer.Update + CustomerService email | Open carried: Email null clear (P2 Med); TryQueue ignore (P3) — same as prior; not re-fixed (G8/product) | — |
| 3 Security | PASS | CustomerEmailController Authorize; SmtpTransport Path.GetFileName; AuditCapture Email | none | policies + MIME + PII field list |
| 4 Senior | PASS | ls migrations; find bench=0; HEAD already shipped | none | perf N/A (empty WT class C; HEAD class B no harness) |
| 5 UI/UX | N/A | `git diff HEAD -- Views/Pages \| wc -l` → 0 | — | no UI in working-tree diff |

### Gate state table
| gate | state | command | output tail |
|------|-------|---------|-------------|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` on sln build | 0 Warning(s) |
| Test | PASS | Domain/App/Web/Mobile/Api `-c Release --no-build` | 86 / 311 / 205 / 355 / 335; Failed 0 |
| Perf | N/A | empty WT class C; bench count 0 | — |

### Findings
**Fixed:** none (no product diff).
**Dismissed:** prior hardening still at HEAD (SMTP-off Collect; MIME basename).
**Open (carried, not expanded):** Email null omit-vs-clear (P2 Medium); TryQueue after Sent (P3).
**Out-of-scope:** none.

### Teardown
```
cmd: rm -f .cursor/ralph/done && rmdir .cursor/ralph
out: ralph dir removed
cmd: git status --porcelain (post-teardown, pre-REVIEW_LOG append)
out: (clean except REVIEW_LOG append below)
```

### Commit
REVIEW_LOG-only commit if gates PASS (no product changes).

### Status
**COMPLETE WITH NOTES** — empty product slice; HEAD re-verified green; residuals carried; sentinel cleaned.

---

## Ralph Balanced — Reports slice (plan step 7b) 2026-11-26

### Discovery
- Root: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` @ `88b9d14` (tracking origin, in sync at start)
- Slice: profit/monthly reports — 33 dirty paths (Api/App/Infra/Mobile/Web + tests + skills)
- Canonical build: `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (JAVA_HOME JBR)
- Bench: 0 → perf N/A for class B
- Commit authorization: this prompt

### Snapshot
```
cmd: git status --porcelain | wc -l
out: 33
cmd: git diff --stat (tracked)
out: 21 files changed, 96 insertions(+), 22 deletions(-) (+ untracked Reports*)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | read MonthlyReportService/Calculator/ViewModel/Web Index | none High | shared calculator; voided payments excluded; BusinessId filter |
| 2 Edge | PASS | ReportRules.TryResolveMonth; Api tests invalid month; mobile Gate | Open P3: mobile invalid month soft-falls to current (`ReportsViewModel.cs:81-85`) | empty report; EarliestMonth; future month rejected |
| 3 Security | PASS | Authorize RequireStaff + role/plan gates; EscapeDataString month; tenancy test | none | REPORTS_FORBIDDEN/NOT_ALLOWED; no secrets in slice |
| 4 Senior | PASS | PlanCatalog CanReports; migrations N/A (no schema); tests +39 App etc.; perf class B | Open P4: mobile loads all biz orders/payments then filters (`ReportLocalService.cs:35-42`) | additive entitlement only |
| 5 UI/UX | PASS | Reports Index.cshtml a11y; ReportsPage SemanticProperties | none | upgrade prompt; month nav; costs note |

### Gate state table
| gate | state | command | output tail |
|------|-------|---------|-------------|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` | 0 warnings |
| Test | PASS | Domain/App/Web/Mobile/Api Release --no-build | 86 / 350 / 214 / 365 / 352; Failed 0 |
| Perf | N/A | class B (report queries); bench count 0 | — |

### Findings
**Fixed:** none (no autonomy-eligible defects).
**Dismissed:** role/plan gating + tenancy isolation evidenced by `ReportsApiTests`; calculator empty/trend/voided behaviour by `MonthlyReportTests`.
**Open:** mobile invalid-month soft-fallback (P3); phone full-table load (P4).
**Out-of-scope:** prior email-channel residuals (Email null clear, TryQueue).

### Teardown
No `.cursor/ralph/` present; nothing created by this run to delete.
`git status --porcelain` after commit should be clean of loop artifacts.

### Commit
Authorized; ship reports slice after gates PASS.

### Status
**COMPLETE WITH NOTES** — mandatory gates PASS; P3/P4 residuals only.

---

## Ralph Balanced — unpushed `5de3a78` re-review 2026-11-26

### Discovery
- Slice: `origin/PlanNameCatalogue..HEAD` = `5de3a78` (reports 7b); working tree was clean at start
- Commit authorization: continued Ralph Balanced series (user: “run the loop again on unpushed commits”)

### Snapshot
```
cmd: git status --porcelain
out: (empty at start)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 5de3a78 Ship profit and monthly reports (plan step 7b).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | read calculator/service/VM | Fixed P3 soft-fallback (2nd appearance / G8) | voided excluded; BusinessId filter |
| 2 Edge | PASS | TryResolveMonth; Accra Window; tests | Fixed invalid month | empty/future/earliest covered |
| 3 Security | PASS | Authorize + role/plan; EscapeDataString | none | FORBIDDEN/NOT_ALLOWED/tenancy tests |
| 4 Senior | PASS | PlanCatalog reports; no schema; class B | Open P4 phone full-table load (unchanged) | — |
| 5 UI/UX | PASS | Index.cshtml aria; ReportsPage Semantic | none | upgrade + costs note |

### Gate state table
| gate | state | output tail |
|------|-------|-------------|
| Build | PASS | `0 Warning(s) 0 Error(s)` (JBR) |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 350 / 214 / **366** / 352; Failed 0 |
| Perf | N/A | class B; bench 0 |

### Findings
**Fixed:** `ReportsViewModel.cs:81-88` — invalid month → `MonthInvalidMessage`, no silent current-month load; test `Load_invalid_month_shows_message_without_building`.
**Dismissed:** authz/tenancy/calculator behaviours already covered by unpushed tests.
**Open:** P4 `ReportLocalService.cs:35-42` full-table load (no harness; not auto-fixed).
**Out-of-scope:** email-channel residuals.

### Teardown
No `.cursor/ralph/` present.

### Status
**COMPLETE WITH NOTES** — P3 closed; P4 residual; gates PASS.

---

## Ralph Balanced — unpushed re-review #2 (`5de3a78`+`4b42d6a`) 2026-11-26

### Discovery
- Slice: `origin/PlanNameCatalogue..HEAD` (ahead 2); working tree clean
- Auth: continued balanced series (“run the loop again on unpushed commits”)

### Snapshot
```
cmd: git status --porcelain
out: (empty)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 4b42d6a Reject invalid report months…
     5de3a78 Ship profit and monthly reports…
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | sed VM + MonthlyReportService | none new | P3 invalid-month fix verified at VM:81-88 |
| 2 Edge | PASS | month input; StillOwed `left > 0` | Open P3 Low: web `<input type=month>` has min, no max (Index.cshtml:44) — future picks redirect | overpay excluded from StillOwed |
| 3 Security | PASS | Authorize/BusinessId; EscapeDataString month | none | — |
| 4 Senior | PASS | ReportLocalService load path | **G8 STOP**: P4 full-table load 3rd appearance (`ReportLocalService.cs:35-42`) — not re-fixed; operator decision needed for optimization | class B perf N/A |
| 5 UI/UX | PASS | aria/Semantic hit count 20 | none | — |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 350 / 214 / 366 / 352; `Load_invalid_month` Passed 1 |
| Perf | N/A | class B; bench 0 |

### Findings
**Fixed:** none this iteration (P3 already in `4b42d6a`).
**Dismissed:** prior authz/calculator coverage; invalid-month path confirmed.
**Open:** P4 phone full-table load (G8 stop — same finding unresolved across loops). P3 Low: month input missing `max` (server still rejects).
**Out-of-scope:** email-channel residuals.

### Teardown
No `.cursor/ralph/`.

### Operator note (G8)
Further Ralph loops on this unpushed range will keep seeing P4 unless you choose to:
1. Accept as-is (SQLite DateTimeOffset limits; documented), or
2. Authorize a scoped optimization (e.g. fetch window in memory after coarser SQL filter, or accept current).

### Status
**COMPLETE WITH NOTES** — gates PASS; G8 stop on P4; no product commit.

---

## Ralph Balanced — unpushed re-review #3 2026-11-26

### Discovery
- Slice: `origin/PlanNameCatalogue..HEAD` (was ahead 3: 5de3a78, 4b42d6a, 7d3b800); WT clean at start
- Auth: balanced series continued

### Snapshot
```
cmd: git status --porcelain
out: (empty at start; then Index.cshtml(+max) + Index.cshtml.cs + ReportsPageTests)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD (pre-fix)
out: 7d3b800 / 4b42d6a / 5de3a78
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | sed VM invalid-month; ReportLocalService | none new | P3 month fix still present |
| 2 Edge | PASS | Index.cshtml month input | **Fixed** P3 Low: add `max=@Model.LatestMonthKey` | — |
| 3 Security | PASS | name-only Reports* in unpushed | none | authz unchanged |
| 4 Senior | PASS | ReportLocalService lines | P4 full-table **G8 carried** (not re-opened for fix) | class B N/A |
| 5 UI/UX | PASS | aria counts; max on picker | Fixed picker upper bound | — |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 350 / 214 / 366 / 352 |
| Perf | N/A | class B; bench 0 |

### Findings
**Fixed:** `Index.cshtml` month `max` + `IndexModel.LatestMonthKey` (Accra this month); render test asserts max.
**Dismissed:** prior reports authz/math.
**Open:** P4 phone full-table load (G8 — accept unless operator authorizes optimize).
**Out-of-scope:** email residuals.

### Teardown
No `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — P3 max fixed; P4 residual; gates PASS.

---

## Ralph Balanced — unpushed re-review #4 2026-11-26

### Discovery
- Slice: ahead 4 (`5de3a78`…`ddae3fd`); WT clean at start
- Auth: balanced series

### Snapshot
```
cmd: git status --porcelain
out: (empty → then ReportsController audit CT)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD (pre-fix)
out: ddae3fd / 7d3b800 / 4b42d6a / 5de3a78
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | OnAppearing/Go; audit WriteAsync | **Fixed** P3: pass `cancellationToken` to audit (match SyncController) | LoadAsync already sets Message |
| 2 Edge | PASS | max/LatestMonthKey; IsBusy | none new | prior month max present |
| 3 Security | PASS | Authorize/BusinessId/Escape | none | — |
| 4 Senior | PASS | ReportLocalService | P4 G8 carried (no optimize) | class B N/A |
| 5 UI/UX | PASS | aria + max= | none | — |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` (post-fix rebuild) |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 350 / 214 / 366 / 352 |
| Perf | N/A | class B; bench 0 |

### Findings
**Fixed:** `ReportsController.cs:50-52` — `cancellationToken` on audit WriteAsync.
**Dismissed:** prior P3 invalid-month + month max still present.
**Open:** P4 phone full-table load (G8 — not re-fixed).
**Out-of-scope:** email residuals; OnAppearing silent Debug catch (P4, matches other pages).

### Teardown
No `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — gates PASS; audit CT fixed; P4 residual.

---

## Ralph Balanced — unpushed re-review #5 2026-11-26

### Discovery
- Slice: ahead 5 (`5de3a78`…`b346ee9`); WT clean
- Auth: balanced series

### Snapshot
```
cmd: git status --porcelain
out: (empty)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: b346ee9 / ddae3fd / 7d3b800 / 4b42d6a / 5de3a78
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | PaidToDate server vs phone | none new | semantics aligned |
| 2 Edge | PASS | month parse InlineData; entitlement keyless | none new | prior fixes present |
| 3 Security | PASS | Authorize/CanView/CT/Escape | none | — |
| 4 Senior | PASS | ReportLocalService | P4 G8 carried | class B N/A |
| 5 UI/UX | PASS | aria/max counts; no Html.Raw/style | none | — |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 350 / 214 / 366 / 352 |
| Perf | N/A | class B; bench 0 |

### Findings
**Fixed:** none (no new autonomy-eligible defects).
**Dismissed:** prior Ralph fixes verified in tree; PaidToDate cross-client aligned.
**Open:** P4 phone full-table load only (G8 — stopped for fix without operator auth).
**Out-of-scope:** OnAppearing Debug-only catch (P4 polish).

### Teardown
No `.cursor/ralph/`.

### Operator note
Unpushed range is gate-clean. Further Ralph loops without new commits or a decision on P4 will only re-verify green + restate G8.

### Status
**COMPLETE WITH NOTES** — gates PASS; no product commit; P4 residual.

---

## Ralph Balanced — G13 Home Payment visibility 2026-11-26

### Discovery
- Root: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` @ `45dcc03` (ahead 1 docs); WT slice = G13 Home Payment fix (10 paths)
- Auth: this prompt (`commit: authorized`)
- Bench: 0 → perf N/A (class C: visibility/nav guard)

### Snapshot
```
cmd: git status --porcelain | wc -l
out: 10
cmd: git diff --stat
out: 10 files changed, 151 insertions(+), 21 deletions(-)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | read HomeViewModel/HomePage; git diff | none High | early return + ArgumentException catch; shared CanRecordPayments |
| 2 Edge | PASS | tests Tailor/Owner/null role; missing route | Open P3: default CanManagePayments=true until Load (brief Tailor flash) | null role ⇒ show (matches tab) |
| 3 Security | PASS | role gate = PaymentRules.CanManage | none | no secrets; nav guarded |
| 4 Senior | PASS | Singleton HomePage/VM; tests +11; G13 docs | none | no schema; class C |
| 5 UI/UX | PASS | IsVisible + ApplyQuickActionColumns 4→3; SemanticProperties kept | none | 3 equal columns for Tailor |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 350 / 214 / **377** / 352; HomeViewModel filter Passed 12 |
| Perf | N/A | class C |

### Findings
**Fixed:** none this loop (slice already implements G13).
**Dismissed:** crash path closed by visibility+guard+tests (`HomeViewModel.cs:310-326`, `HomePage.xaml:114`, `HomePage.xaml.cs:28-41`).
**Open:** P3 brief Payment flash for Tailor before Load (default true).
**Out-of-scope:** G14/G15; reports P4.

### Teardown
No `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — gates PASS; ship G13 WT; P3 flash noted.

---

## Ralph Balanced — unpushed G13 re-review 2026-11-26

### Discovery
- Slice: `origin/PlanNameCatalogue..HEAD` was `45dcc03`+`2df46e0`; WT clean at start
- Auth: balanced series (“run the loop again on unpushed commits”)

### Snapshot
```
cmd: git status --porcelain
out: (empty at start)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 2df46e0 Hide Home Payment…
     45dcc03 Docs: record J2–J5…
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | sed RecordPaymentAsync; AppShell CanRecordPayments | none new | guard+catch present |
| 2 Edge | PASS | prior P3 flash (2nd appearance) | **Fixed** default `canManagePayments` false until Load | null-role tab rule unchanged |
| 3 Security | PASS | role gate = PaymentRules | none | — |
| 4 Senior | PASS | class C; tests +1 | none | — |
| 5 UI/UX | PASS | IsVisible + columns | Fixed no Tailor Payment flash | — |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 350 / 214 / **378** / 352; HomeViewModel Passed 13 |
| Perf | N/A | class C |

### Findings
**Fixed:** `HomeViewModel.cs` — `canManagePayments` defaults false; test `CanManagePayments_StartsHidden_UntilLoad`.
**Dismissed:** G13 crash path still covered by unpushed tests.
**Open:** none blocking.
**Out-of-scope:** G14/G15.

### Teardown
No `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — gates PASS; P3 flash closed.

---

## Ralph Balanced — unpushed clean-stop 2026-11-26

### Discovery
- Slice: `45dcc03` / `2df46e0` / `5657544` (ahead 3); WT clean
- Auth: balanced; operator asked to loop until no changes remain

### Snapshot
```
cmd: git status --porcelain
out: (empty)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 5657544 Keep Home Payment hidden until the role is loaded.
     2df46e0 Hide Home Payment for Tailors…
     45dcc03 Docs: record J2–J5…
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | read HomeViewModel RecordPayment + default | none | early return; ArgumentException catch; default false |
| 2 Edge | PASS | StartsHidden test; role theory | none | Tailor/Owner/Manager covered |
| 3 Security | PASS | git diff secrets hunt | none | role gate only |
| 4 Senior | PASS | build/test; class C | none | G14/G15 out of slice |
| 5 UI/UX | PASS | IsVisible + columns + Semantic | none | — |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 350 / 214 / 378 / 352 |
| Perf | N/A | class C; bench 0 |

### Findings
**Fixed:** none (no autonomy-eligible defects left on this range).
**Dismissed:** G13 complete; fail-closed default verified (`canManagePayments` field default false).
**Open:** none in-slice.
**Out-of-scope:** G14/G15; historical reports P4.

### Teardown
No `.cursor/ralph/`.

### Stop condition
No product changes this iteration. Further loops on the same unpushed range without new commits would only re-verify green.

### Status
**COMPLETE** — mandatory gates PASS; no blocking or in-slice open findings; no product commit.

---

## Ralph Balanced — G14 order assignment 2026-11-26

### Discovery
- Branch: `PlanNameCatalogue` @ `94bb251` (synced with origin); WT = G14 assign (28 paths)
- Auth: this prompt (`commit: authorized`)
- Bench: 0 → perf N/A (class B order update)

### Snapshot
```
cmd: git status --porcelain | wc -l
out: 28
cmd: git diff --stat (tracked)
out: 23 files changed, 363 insertions(+), 25 deletions(-) (+ untracked assign tests/StaffDirectory)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | read UpdateAssigneeAsync; OrderEditor.Apply | **Fixed P1/P2**: header pre-read outside lock could clobber concurrent notes/due (`OrderService.cs` UpdateAssigneeLockedAsync) | assignee reuses edit rules |
| 2 Edge | PASS | Api Assign tests; former member option; Free hides CanAssign | none open | unassign null; stale 409 |
| 3 Security | PASS | RequireStaff + CanEdit; write guard (no AllowWhenReadOnly); staff cache cleared on logout | none | cross-shop 404; inactive ASSIGNEE_INVALID |
| 4 Senior | PASS | no schema; PATCH /assignee; tests Api/App/Web/Mobile | none | class B N/A |
| 5 UI/UX | PASS | web assign label/aria; mobile CanAssign picker | none | former-member option |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 356 / 225 / 384 / 357; Assign filter Passed 12 |
| Perf | N/A | class B; bench 0 |

### Findings
**Fixed:** `OrderService.UpdateAssigneeAsync` — read due/fitting/notes under row lock (`UpdateAssigneeLockedAsync`) so assign cannot overwrite a concurrent header edit without BaseModifiedUtc.
**Dismissed:** role/tenancy/stale/email covered by `StaffApiTests.Assign`.
**Open:** none blocking.
**Out-of-scope:** G15.

### Teardown
No `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — gates PASS; lock fix shipped with G14.

---

## Ralph Balanced — unpushed `8f2c5ab` re-review 2026-11-26

### Discovery
- Slice: `origin/PlanNameCatalogue..HEAD` = `8f2c5ab` (G14); WT clean
- Auth: balanced series

### Snapshot
```
cmd: git status --porcelain
out: (empty)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 8f2c5ab Ship order assignment (G14) with assignee update under the row lock.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | sed UpdateAssigneeLockedAsync | none new | lock-then-read header present; double LockOrder same txn OK |
| 2 Edge | PASS | Assign Api/Mobile/Web tests | none | tailor/inactive/stale/sync/unassign |
| 3 Security | PASS | Authorize; EscapeDataString assignee PATCH; staff cache clear | none | — |
| 4 Senior | PASS | class B; gates | none | prior lock fix holds |
| 5 UI/UX | PASS | assign label/aria; Picker Semantic | none | — |

### Gate state table
| gate | state | tail |
|------|-------|------|
| Build | PASS | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | `-warnaserror` |
| Test | PASS | 86 / 356 / 225 / 384 / 357 |
| Perf | N/A | class B; bench 0 |

### Findings
**Fixed:** none.
**Dismissed:** lock fix verified; authz/edge coverage intact.
**Open:** none in-slice.
**Out-of-scope:** G15.

### Teardown
No `.cursor/ralph/`.

### Status
**COMPLETE** — gates PASS; no product changes.

## Ralph Balanced — G15 polish (PlanNameCatalogue WT) — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` tracking `origin/PlanNameCatalogue`
- Slice: uncommitted G15 batch (UK licence prose, spaced phones, sync live-reload, Staff refresh, password a11y, docs)
- Build: `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`
- Lint: no separate `dotnet format` gate (code-gaps); `-warnaserror` on Release build is the lint stand-in
- Test: `dotnet test tests/NeedleBase.{Domain,Application,Web,Mobile,Api}.Tests -c Release --no-build` (Postgres `docker compose` :5435)
- Perf harness: none for this slice
- Commit auth: yes (RALPH BALANCED prompt: `commit: authorized`)
- Runtime: JBR present; postgres started for Api tests

### Snapshot
```
cmd: git status --porcelain
out: 37 modified + 3 untracked G15 test files (+ .cursor/ralph/ scratch this run)
cmd: git diff --stat
out: 37 files changed, 185 insertions(+), 60 deletions(-)
```

### Pass ledger
| pass | state | tools used | findings | dismissals |
|------|-------|------------|----------|------------|
| 1 Bugs | PASS | Read SyncEngine/OrderDetail/PaymentReceipt/Staff; `dotnet test` G15 filters | none P0–P2 | Push `NotifyChangedBySync` after commit (`SyncEngine.cs:422-427`); OrderDetail keeps raw `CustomerPhone` for WhatsApp (`OrderDetailViewModel.cs:363-364`); CustomerDetail `Phone` is display Label only |
| 2 Edge | PASS | FormatPhone + PolishG15Tests UK/non-Ghana; LiveReload IsBusy/picker guard | none | FormatPhone idempotent on spaced Ghana; UK phone left as entered (`PolishG15Tests` passed) |
| 3 Security | PASS | PasswordSemanticsG15Tests; Ui.Entry password branch; tel/search keep raw E.164 | none | Password Entry no longer exposes `description, value` (`LoginPage.xaml` Description removed; `Ui.cs` skips for password) |
| 4 Senior | PASS | class C; Release build+full tests; G15 tests | P3 doc: `LicenseErrors.cs:70` XML still says "license" | Not user-facing; record only |
| 5 UI/UX | PASS | RenderTests spaced phone; Staff RefreshView; Decorative icons; date Format | none blocking | TalkBack listen-through / G15d/h remain manual (code-gaps) |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=…/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Lint | PASS | same build `-warnaserror` (no format gate) | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api `-c Release --no-build` | 86 / 368 / 226 / 391 / 357; Failed 0 |
| Perf | N/A | class C (display FormatPhone + existing debounced live refresh) | no harness |

### Findings
**Fixed:** none this run (slice already implemented; review verified).
**Dismissed:**
- CustomerDetail formatted `Phone` mutating storage — display-only Label; edit navigates to CustomerEditPage (`CustomerDetailViewModel.cs:356`, `EditAsync` → CustomerEditPage).
- WhatsApp/call break from spaced phone — OrderDetail keeps raw `CustomerPhone` (`OrderDetailViewModel.cs:363`) and binds display separately (`OrderDetailPage.xaml:37`).
- Web search/tel corruption — Details uses FormatPhone for text, raw for `asp-route-search` (`Details.cshtml`; `RenderTests.Details_shows_spaced_phone…` passed).
**Open (non-blocking):**
- P3: `LicenseErrors.Phrase` XML doc still quotes US "license" (`LicenseErrors.cs:70`) while runtime copy uses "licence".
- Manual residual (code-gaps G15): d, g-TalkBack listen-through, h.
**Out-of-scope:** `CustomerDetailPage.xaml` phone Description hiding the number (already noted in code-gaps).

### Teardown
Removed `.cursor/ralph/` (scratchpad from this run). No other sentinels.

### Status
**COMPLETE WITH NOTES** — mandatory gates PASS; no P0/P1; manual TalkBack/journey items and one XML-doc P3 remain.

## Ralph Balanced — G15 unpushed re-verify — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 1 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `28f67b7` (G15 polish)
- WT clean at start (except this run's `.cursor/ralph/`)
- Build/lint/test: standing-rules Release `-warnaserror`; full test projects; Postgres :5435 up; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean product tree)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 28f67b7 Ship G15 polish: UK licence copy, spaced phones, sync live reload, password a11y.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | `git show` SyncEngine/OrderDetail/PaymentReceipt; G15 mobile filters | none new | `_staffRefreshed` OK: `OrderDetailViewModel` is Transient (`MauiProgram.cs:124`); Disappear detaches live refresh |
| 2 Edge | PASS | PolishG15 UK/non-Ghana; LiveReload IsBusy/picker | none | FormatPhone + spaced/search split still hold |
| 3 Security | PASS | Login/Register password Entries; PasswordSemanticsG15 (2); Ui password skip | none | password Entry has no SemanticProperties.Description |
| 4 Senior | PASS | class C; fresh Release gates | P3 only: `LicenseErrors.cs:70` XML "license" | doc-only; not user-facing |
| 5 UI/UX | PASS | RenderTests spaced phone; Staff refresh tests | none | manual TalkBack/d/h still open per code-gaps |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=…/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api `-c Release --no-build` | 86 / 368 / 226 / 391 / 357; Failed 0 |
| Perf | N/A | class C | no harness |

### Findings
**Fixed:** none.
**Dismissed:** prior G15 dismissals re-checked; Transient VM makes `_staffRefreshed` once-per-screen safe.
**Open:** P3 XML doc `LicenseErrors.cs:70`; manual G15 d/g-TalkBack/h.
**Out-of-scope:** CustomerDetail phone Description (code-gaps).

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — unpushed G15 re-verified; gates PASS; no product changes.

## Ralph Balanced — Expenses Domain chunk 1 — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` (also ahead 1 docs commit `cc6be27`, out of this product slice)
- Slice: WT Domain expenses chunk 1 (`Expense`, `ExpenseCategory`, `MoneyRules`, Payment amount extract, `ExpenseTests`, plan mark Done)
- Build: `JAVA_HOME=…/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`
- Lint: `-warnaserror` (no format gate)
- Test: Domain/App/Web/Mobile/Api `-c Release --no-build`; Postgres :5435; JBR
- Commit auth: yes (RALPH BALANCED prompt)

### Snapshot
```
cmd: git status --porcelain
out: M expenses-plan, FieldLimits, Payment, DomainRuleException; ?? MoneyRules, Expense, ExpenseCategory, ExpenseTests (+ .cursor/ralph/)
cmd: git diff --stat
out: 4 files changed, 9 insertions(+), 18 deletions(-) (+ untracked domain/tests)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read Expense/Payment/MoneyRules; Domain Expense+Payment tests | none P0–P1 | DetachOrder cut totals 2000 (`Expense.cs:140-144`); Void idempotent first-reason; Create requires todayAccra |
| 2 Edge | PASS | ExpenseTests amounts/dates/notes/order/user bounds | none | future SpentOn rejected; note 2001 → EXPENSE_INVALID; category case-sensitive |
| 3 Security | PASS | control-char strip in CleanText; no secrets | none | Domain-only; no IO/auth in slice |
| 4 Senior | PASS | class C; MoneyRules shared; SyncEntityType deferred (plan) | Fixed P2 plan `IsKnown`→`IsValid` | Payment.CheckAmount delegates; Domain 116 tests |
| 5 UI/UX | N/A | no UI files in slice | — | Domain + plan + tests only |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 368 / 226 / 391 / 357; Failed 0 |
| Perf | N/A | class C | no harness |

### Findings
**Fixed:** expenses-plan.md:53 `IsKnown` → `IsValid` (matches `ExpenseCategory.IsValid` / `PaymentMethod.IsValid`).
**Dismissed:** DetachOrder length math exact 2000; blank void reason allowed on Domain (Application min later per plan).
**Open:** domain skill still lists Expense as Planned (out of WT ownership this run).
**Out-of-scope:** unpushed docs commit `cc6be27`; EF/Api/UI chunks 2+.

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — Domain chunk 1 gates PASS; no P0/P1.

## Ralph Balanced — expenses unpushed re-verify — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 2 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `54b0fbd` (Domain chunk 1) + `cc6be27` (expenses plan docs)
- WT clean except this run's `.cursor/ralph/` (+ skill fix)
- Gates: Release `-warnaserror`; full test projects; Postgres :5435; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: ?? .cursor/ralph/ (then M domain SKILL after fix)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 54b0fbd Add Expense domain model…
     cc6be27 Docs: add full Step 7b-2 expenses implementation plan…
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read Expense Create/Void/DetachOrder; ExpenseTests×30 | none | DetachOrder / Void / todayAccra unchanged |
| 2 Edge | PASS | ExpenseTests filter; SyncEntityType has no Expense | none | SyncEntityType deferred to chunk 5 per plan |
| 3 Security | PASS | Domain-only money rules; no new sinks in unpushed | none | — |
| 4 Senior | PASS | class C; plan↔code Create/IsValid/MoneyRules | Fixed P2: domain skill still **Planned** after Domain built (`needlebase-domain/SKILL.md:39`) | plan already marks chunk 1 Done |
| 5 UI/UX | N/A | no UI product files in unpushed range | — | plan UI sections are docs only |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 368 / 226 / 391 / 357; Failed 0 |
| Perf | N/A | class C | no harness |

### Findings
**Fixed:** `needlebase-domain/SKILL.md:39` and §Expense heading — status **Planned** → **Domain built** (chunk 1).
**Dismissed:** plan Create/IsValid/MoneyRules match code; SyncEntityType.Expense correctly absent until chunk 5.
**Open:** none in-slice.
**Out-of-scope:** EF/Api/UI chunks 2+.

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — unpushed expenses slice re-verified; skill status aligned; gates PASS.

## Ralph Balanced — Expenses EF chunk 2 — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` (in sync with origin at start)
- Slice: WT expenses chunk 2 — EF `Expenses`, migration `20261127084705_Expenses`, audit, epoch restamp, delete-account purge, `ExpensePersistenceTests`
- Build/lint/test: Release `-warnaserror`; full test projects; Postgres :5435; JBR
- Commit auth: yes (RALPH BALANCED prompt)

### Snapshot
```
cmd: git status --porcelain
out: M plan/IApplicationDbContext/AuditActions/SyncEntityType/AuditCapture/DeleteAccount/ApplicationDbContext/snapshot;
     ?? Expenses migration (+Designer), ExpensePersistenceTests, .cursor/ralph/
cmd: git diff --stat
out: 8 files changed, 186 insertions(+), 4 deletions(-) (+ untracked migration/tests)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read migration/DbContext/DeleteAccount; ExpensePersistence×3 | Fixed P2: cross-tenant assert missing | Expenses purged before Orders; Order FK NoAction; trigger `trg_expenses_sync_tx` |
| 2 Edge | PASS | FK delete test; SyncEntityType.Expense ∉ All | none | sync ops still rejected until chunk 5 |
| 3 Security | PASS | tenancy filter + audit note mask; purge IgnoreQueryFilters by BusinessId | Fixed isolation test | notes not in ChangesJson (test evidence) |
| 4 Senior | PASS | class B (new table/indexes/epoch UPDATE); no harness → perf N/A | none | CI `db-migrate.sh script` still generates artifact; not a committed file |
| 5 UI/UX | N/A | no UI files in slice | — | EF/Infra/tests/plan only |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 368 / 226 / 391 / 360; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** `ExpensePersistenceTests.cs:86` — asserted null-business fail-closed only while named “OtherShopsCantSeeIt”; now sets `CurrentBusinessId` to another shop and asserts hide + `IgnoreQueryFilters` still sees owner row.
**Dismissed:** SyncEntityType.Expense constant out of `All` until chunk 5 (plan + code comment).
**Open:** none in-slice.
**Out-of-scope:** ExpensesViewed / API service (chunk 3); sync push/pull (chunk 5).

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — chunk 2 gates PASS; cross-tenant persistence test strengthened.

## Ralph Balanced — Expenses EF unpushed re-verify — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 1 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `63b0afe` (Expenses EF chunk 2)
- WT clean except this run's `.cursor/ralph/` (+ domain skill status fix)
- Gates: Release `-warnaserror`; full test projects; Postgres :5435; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: ?? .cursor/ralph/ (then M domain SKILL after fix)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 63b0afe Add Expenses EF table, sync stamps, audit capture, and purge (chunk 2).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read DeleteAccount/migration/DbContext; ExpensePersistence×3 | none new | Expenses before Orders; FK NoAction; trigger present |
| 2 Edge | PASS | SyncEntityType.Expense ∉ All; FK delete log | none | sync ops still gated until chunk 5 |
| 3 Security | PASS | cross-tenant CurrentBusinessId=otherBusinessId asserts | none | prior fix at ExpensePersistenceTests.cs:103-110 holds |
| 4 Senior | PASS | class B; no harness → perf N/A | Fixed P2: domain skill still “EF remain” after chunk 2 (`needlebase-domain/SKILL.md:39`) | plan already marks chunk 2 Done |
| 5 UI/UX | N/A | no UI in unpushed product files | — | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 368 / 226 / 391 / 360; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** `needlebase-domain/SKILL.md:39` (+ §Expense) — **Domain built; EF remain** → **Domain + EF built**; Api/sync/UI remain.
**Dismissed:** tenancy/FK/sync-stamp coverage from prior review re-checked via tests.
**Open:** none in-slice.
**Out-of-scope:** chunks 3+ (API/reports/sync/UI).

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — unpushed EF chunk re-verified; skill status aligned; gates PASS.

## Ralph Balanced — Expenses API chunk 3 — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` (in sync with origin at start)
- Slice: WT expenses chunk 3 — `ExpenseService`/`ExpenseRules`/`ExpensesController`/`IPlanAccess`/`PlanAccess`, order-delete `ORDER_HAS_EXPENSES`, errors/ApiProblems, tests
- Build/lint/test: Release `-warnaserror`; full test projects; Postgres :5435; JBR
- Commit auth: yes (RALPH BALANCED prompt)

### Snapshot
```
cmd: git status --porcelain
out: 15 modified + ExpensesController, IPlanAccess, ExpenseDtos, ExpenseRules/Service/IExpenseService, PlanAccess, ExpensesApiTests, ExpenseRulesTests (+ .cursor/ralph/)
cmd: git diff --stat
out: 15 files changed, 96 insertions(+), 5 deletions(-) (+ untracked ~1.3k LOC)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read ExpenseService/Controller/OrderService; ExpensesApi×18 | Fixed P2: HasExpenses copy said “Void them” but voided still block delete | locks id→order; replay/conflict; plan-before-role |
| 2 Edge | PASS | ExpenseRulesTests; lenient clamp/map; filter invalid | none | orderId-only list skips month |
| 3 Security | PASS | OtherShops 404; Tailor 403; plan gating; read-only writes | none | notes not in audit; WriteGuard global |
| 4 Senior | PASS | class B (list aggregates); no harness → perf N/A | none | IPlanAccess extract; DataAnnotations deviation noted in plan |
| 5 UI/UX | PASS (mobile copy only) | SyncStatusViewModel DeleteRefused text + PaymentSyncTests | Fixed misleading ORDER_HAS_EXPENSES detail | Sync details “payments or expenses” |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 381 / 226 / 391 / 375; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** `OrderErrorMessages.cs:35` — “Void them or keep the order” → “Keep the order.” (voided expenses still block delete, same as payments; proven by `OrderLink_MustBeThisShopsOrder_AndBlocksOrderDelete`). Plan + OrderService comment aligned.
**Dismissed:** PlanAccess on unfiltered Businesses; SubscriptionWriteGuard covers writes; SyncEntityType.Expense still out of All.
**Open:** domain skill still says Api remain (not in this WT).
**Out-of-scope:** reports/sync/UI chunks 4+.

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — chunk 3 gates PASS; misleading delete copy fixed.

## Ralph Balanced — Expenses API unpushed re-verify — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 1 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `ed5e512` (Expenses API chunk 3)
- WT clean except this run's `.cursor/ralph/` (+ domain skill status fix)
- Gates: Release `-warnaserror`; full test projects; Postgres :5435; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: ?? .cursor/ralph/ (then M domain SKILL after fix)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: ed5e512 Add expenses API service, plan gating, and ORDER_HAS_EXPENSES (chunk 3).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read AccessAsync/OrderErrorMessages; ExpensesApi filter | none new | prior HasExpenses copy fix holds (`OrderErrorMessages.cs:35`) |
| 2 Edge | PASS | ExpenseRules 13; plan Theory cases | none | — |
| 3 Security | PASS | plan-before-role; ExpensesApi tenancy/role/plan | none | — |
| 4 Senior | PASS | class B; no harness → perf N/A | Fixed P2: domain skill still “Api remain” after chunk 3 (`needlebase-domain/SKILL.md:39`) | plan already marks chunk 3 Done; api skill already lists endpoints |
| 5 UI/UX | N/A | no new UI product files beyond prior SyncStatus copy | — | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 381 / 226 / 391 / 375; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** `needlebase-domain/SKILL.md:39` (+ §Expense) — **Domain + EF built; Api remain** → **Domain + EF + Api built**; sync/UI remain.
**Dismissed:** ORDER_HAS_EXPENSES copy, DI wiring, AccessAsync order re-checked.
**Open:** none in-slice.
**Out-of-scope:** chunks 4+ (reports/sync/UI).

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — unpushed API chunk re-verified; skill status aligned; gates PASS.

## Ralph Balanced — Expenses reports/export/email (chunk 4) — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` (tracking origin)
- Slice: working-tree expenses plan chunk 4 (reports calculator/DTO + MonthlyReportService + export expenses + MonthProfitSummary email + tests + expenses-plan Done)
- Commit auth: yes (this prompt: `commit: authorized`)
- Gates: `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`; lint = warnaserror; Domain/Application/Web/Mobile/Api tests; Postgres :5435; `JAVA_HOME=/opt/android-studio/jbr`
- Runtime: DB available (Api tests passed)

### Snapshot
```
cmd: git status --porcelain
out: M expenses-plan.md, ReportDtos, EmailTemplates, MonthlyReports, PlanEmailService,
     BusinessExportService, MonthlyReportService, ReportLocalService,
     ExpensesApiTests, ReportsApiTests, StaffApiTests.PlanEmails, MonthlyReportTests, PlanEmailTests
     ?? .cursor/ralph/
cmd: git diff --stat
out: 13 files changed, 507 insertions(+), 16 deletions(-)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read MonthlyReports.cs:107–187, MonthlyReportService.cs:80–88, PlanEmailService.cs:556–570; App MonthlyReport×; Api Expenses_give_spent + MonthlySummary_adds | none | voided filtered server+calculator; trend[^1]==chosen month (Range offset); LoadLastMonthProfit Accra window matches calculator |
| 2 Edge | PASS | IsEmpty+ExpenseCount (ReportDtos.cs:110); unknown category→Other; optional expenses=[]; ReportLocalService `[]` until chunk 6; MoneyRules amount floor | none | email note uses Spent>0 ≡ HasExpenses for valid amounts |
| 3 Security | PASS | ExportController RequireOwner + Export entitlement; expenses `BusinessId==`; email IgnoreQueryFilters + BusinessId (same as payments); voided out of profit | none | export includes voided by design (full record / downgrade) |
| 4 Senior | PASS | class B (extra expense query + export array); no report harness → perf N/A; additive DTO fields; CostsNote retained until UI 7/8 | none | CategoryOrder ToList/call P4 only |
| 5 UI/UX | N/A | no report UI markup in slice; CostsNote still Index.cshtml:60 / ReportsPage.cs:118 per plan | — | ProfitNote/CostsNote intentional until chunks 7–8 |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api Release `--no-build` | 116 / 387 / 226 / 391 / 378; Failed 0; focused MonthlyReport|PlanEmailTemplate 46; Expenses_give_spent|Export_Includes|MonthlySummary_adds 3 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** none (no P0/P1; no autonomy-eligible P2).
**Dismissed:**
- Email profit note shorter than `ReportRules.ProfitNote` (`EmailTemplates.cs:108` vs `MonthlyReports.cs:33–34`) — P3 copy; email omits “costs you haven't recorded” / “for the month”; intentional brevity; tests lock wording.
- `CostsNote` still on web/phone reports — deferred to chunks 7/8 (`MonthlyReports.cs:25–30`).
- `ReportLocalService` empty expenses — chunk 6 LocalExpense (`ReportLocalService.cs` comment).
- Export voided expenses — same as payments; `ExpensesApiTests.Export_IncludesLiveAndVoidedExpenses_EvenAfterDowngradeToStarter`.
**Open:** none blocking. Residual P3: unify email note with `ReportRules.ProfitNote` later if desired.
**Out-of-scope:** sync chunk 5, LocalExpense/UI chunks 6–8.

### Teardown
Removed `.cursor/ralph/` (scratchpad + dir).

### Status
**COMPLETE** — chunk 4 gates PASS; no open P0/P1; commit authorized.

## Ralph Balanced — Expenses chunk 4 unpushed re-verify — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 1 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `8e2139f` (expenses reports/export/email chunk 4)
- WT clean at start (then skill status fixes + this log)
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api tests; Postgres :5435; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean at discovery)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 8e2139f Add expense spend and profit to monthly reports, export, and owner email (chunk 4).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | MonthlyReports.cs:126–186; MonthlyReportService.cs:80–88; PlanEmailService.cs:556–570 | none new | voided + Accra windows hold |
| 2 Edge | PASS | ReportLocalService `[]`; IsEmpty+ExpenseCount; prior focused tests | none | — |
| 3 Security | PASS | Export RequireOwner + BusinessId; email IgnoreQueryFilters+BusinessId | none | voided in export by design |
| 4 Senior | PASS | class B; no harness → perf N/A | Fixed P2: skills still said expenses “planned/not started” after chunks 1–4 (`needlebase-plans/SKILL.md`, `needlebase-api/SKILL.md:111`, `needlebase-phases/SKILL.md:34`, `needlebase-domain/SKILL.md:39`) | CostsNote until UI 7/8; email note P3 residual |
| 5 UI/UX | N/A | no UI in unpushed product files | — | CostsNote still Index.cshtml:60 / ReportsPage.cs:118 |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 226 / 391 / 378; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** skill status drift — plans/api/phases/domain now say expenses chunks 1–4 built; sync/UI remain.
**Dismissed:** product findings from prior chunk-4 review (email note P3; CostsNote deferred).
**Open:** none in-slice.
**Out-of-scope:** sync/UI chunks 5–8.

### Teardown
Removed `.cursor/ralph/`. Backups under `~/.cache/needlebase-ci/backups/ralph-unpushed-c4-20261127-102038/`.

### Status
**COMPLETE** — unpushed chunk 4 re-verified; skill status aligned; gates PASS.

## Ralph Balanced — Expenses chunk 4 unpushed re-verify (2) — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 2 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `0a510c5` + `8e2139f` (chunk 4 product + prior skill re-verify)
- WT clean at start
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres :5435; JBR
- Commit auth: yes (user: rerun the loop again)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 0a510c5 Record expenses chunk 4 unpushed re-verify; mark Domain–reports built in skills.
     8e2139f Add expense spend and profit to monthly reports, export, and owner email (chunk 4).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | MonthlyReports void filter; MonthlyReportService SpentOn window; PlanEmail LoadLastMonthProfit; OrderErrorMessages.cs:35 Keep the order | none | prior fixes hold |
| 2 Edge | PASS | focused MonthlyReport|PlanEmail 46; Api spent/export/email 3 | none | ReportLocalService `[]` until chunk 6 |
| 3 Security | PASS | export BusinessId filters; RequireOwner | none | — |
| 4 Senior | PASS | class B; no harness → perf N/A; skill status re-check | none | web/mobile/sync “planned” = UI/sync surfaces still open (correct); plans/api/phases/domain already say chunks 1–4 done |
| 5 UI/UX | N/A | CostsNote still Index.cshtml:60 / ReportsPage.cs:118 | — | deferred chunks 7–8 |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 226 / 391 / 378; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** none.
**Dismissed:** web/mobile/sync skill “Expenses planned” — scoped to UI/sync chunks still open; not false “not started” for Domain–reports.
**Open:** none.
**Out-of-scope:** chunks 5–8; email↔ProfitNote P3 copy.

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify; gates PASS; no product or skill changes required beyond this log.

## Ralph Balanced — Expenses server sync (chunk 5) — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` (synced with origin at start; dirty WT)
- Slice: working-tree expenses plan chunk 5 (SyncEntityType.Expense in All, SyncExpenseDto/cursor phase 5 `z`, SyncService ApplyExpenseAsync + pull, ExpenseSyncTests×11, expenses-plan Done)
- Commit auth: yes (this prompt)
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres :5435; JBR

### Snapshot
```
cmd: git status --porcelain
out: M expenses-plan, SyncDtos, SyncCursor, SyncMapper, SyncService, SyncEntityType
     ?? ExpenseSyncTests.cs
     (+ skill status updates this run)
cmd: git diff --stat (product)
out: 6 files changed, 176 insertions(+), 17 deletions(-) (+ 511-line test file)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read ApplyExpenseAsync/ApplyPaymentAsync parity; ExpenseService same/detached; phase advance PhaseLast=5; ExpenseSync×11 | none | void merge first-reason; delete refused; detached order replay |
| 2 Edge | PASS | lenient Fuel→Other; amount 0 fail; old cursor without `z`; Starter reset; Tailor skip→Manager pull | none | read-only push via SyncController AllowWhenReadOnly |
| 3 Security | PASS | plan→EXPENSES_NOT_ALLOWED; Tailor→FORBIDDEN; other shop id→REJECTED (no leak); pull gated role+plan | none | recorder ids not in SyncExpenseDto |
| 4 Senior | PASS | class B (extra pull phase); no harness → perf N/A; additive pull Expenses null-ok | Fixed P2: skills still “sync remain/planned” after chunk 5 | ExpenseMismatch “keep both” copy P3 |
| 5 UI/UX | N/A | no UI files in slice | — | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 226 / 391 / 389; ExpenseSync 11; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** skill status → chunks 1–5 (server sync) done; Mobile.Data/UI remain (`plans`/`api`/`phases`/`domain`/`mobile-sync` SKILL.md).
**Dismissed:** product logic; cursor key `z` vs plan’s `x` (documented deviation in expenses-plan).
**Open:** none blocking. Residual P3: ExpenseMismatch conflict wording.
**Out-of-scope:** Mobile.Data chunk 6, UI 7–8.

### Teardown
Removed `.cursor/ralph/`. Backups `~/.cache/needlebase-ci/backups/ralph-expense-sync-*`.

### Status
**COMPLETE** — chunk 5 gates PASS; no open P0/P1; commit authorized.

## Ralph Balanced — Expenses sync chunk 5 unpushed re-verify — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 1 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `e1d4cc4` (expense sync push/pull phase 5)
- WT clean at start
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres :5435; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: e1d4cc4 Add expense sync push/pull phase 5 and mark chunk 5 built in skills.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | ApplyExpenseAsync; PhaseExpenses; ExpenseSync×11; OrderErrorMessages Keep the order | none | prior chunk-5 review holds |
| 2 Edge | PASS | focused ExpenseSync 11 (old cursor, Starter reset, Tailor, lenient, read-only) | none | — |
| 3 Security | PASS | plan/role fail codes; Rejected on foreign id; pull expensesAllowed | none | — |
| 4 Senior | PASS | class B; no harness → perf N/A; skill status re-check | none | plans/api/phases/domain/mobile-sync already say chunks 1–5; web/mobile UI “planned” = chunks 7–8 still open |
| 5 UI/UX | N/A | no UI in unpushed product files | — | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 226 / 391 / 389; ExpenseSync 11; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** none.
**Dismissed:** skill status already aligned in `e1d4cc4`; web/mobile “planned step 7b-2” correct for UI.
**Open:** none. Residual P3: ExpenseMismatch “keep both” copy (`SyncService.cs:732`).
**Out-of-scope:** Mobile.Data chunk 6, UI 7–8.

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify; gates PASS; no product/skill changes beyond this log.

## Ralph Balanced — Expenses Mobile.Data (chunk 6) — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` (synced with origin at start; dirty WT)
- Slice: working-tree expenses plan chunk 6 (LocalDbContext Expenses v13, SyncQueueWriter, SyncEngine plan-hold/apply/prune/mismatch, ExpenseLocalService, ReportLocalService spent, FreeUpgrade remap, MauiProgram DI+Tailor purge, ExpensesMobileTests×12, expenses-plan Done)
- Commit auth: yes (this prompt)
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres :5435; JBR

### Snapshot
```
cmd: git status --porcelain
out: M expenses-plan, LocalDbContext, LocalSchemaMigrator, SyncQueueWriter, FreeUpgrade,
     ReportLocalService, SyncEngine, MauiProgram, PaymentSyncTests
     ?? ExpenseLocalService.cs, IExpenseLocalService.cs, ExpensesMobileTests.cs
cmd: git diff --stat (product before skills)
out: 9 files changed, 274 insertions(+), 20 deletions(-) (+ ~925 LOC new)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | RunAsync push→pull→optional expense push; ApplyExpenseCopies; plan-hold; ExpensesMobile×12 | none | no FK to Orders; void merge; upgrade second push |
| 2 Edge | PASS | v12→v13 migrate; unknown plan allows record+hold; Starter refuses record; purge keeps queued; Free remap; wipe | none | EXPENSES_FORBIDDEN → Failed (plan: engine role-blind) |
| 3 Security | PASS | BusinessId filters; PlanSaysNo on record; read-only throws; Tailor purge after sync | none | — |
| 4 Senior | PASS | class B (extra entity type on push/pull); no harness → perf N/A | Fixed P2: skills still “Mobile.Data remain” | Sync details “Waiting for Workshop” deferred chunk 7 |
| 5 UI/UX | N/A | no expense screens in slice (MauiProgram DI only) | — | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 226 / **403** / 389; ExpensesMobile 12; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** skill status → chunks 1–6 done; phone/web UI remain (plans/api/phases/domain/mobile-sync/mobile).
**Dismissed:** product logic; EXPENSES_FORBIDDEN→Failed per plan; ExpenseMismatch copy P3.
**Open:** none blocking. Residual: Sync details held-item copy (chunk 7).
**Out-of-scope:** phone/web UI chunks 7–8.

### Teardown
Removed `.cursor/ralph/`. Backups `~/.cache/needlebase-ci/backups/ralph-expense-m6-*`.

### Status
**COMPLETE** — chunk 6 gates PASS; no open P0/P1; commit authorized.

## Ralph Balanced — Expenses Mobile.Data chunk 6 unpushed re-verify — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 1 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `0da8cbf` (local Expense SQLite sync chunk 6)
- WT clean at start
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres :5435; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 0da8cbf Add local Expense SQLite sync (v13) with plan-hold queue and local service (chunk 6).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | RunAsync.cs:51–82 plan-hold second push; ExpensesMobile×12 | none | prior chunk-6 review holds |
| 2 Edge | PASS | focused ExpensesMobile 12 (upgrade, migrate, purge, remap) | none | — |
| 3 Security | PASS | PlanSaysNo; PurgeHidden AfterRun; BusinessId scope | none | — |
| 4 Senior | PASS | class B; no harness → perf N/A; skill status re-check | none | plans/api/phases/domain/mobile-sync/mobile already say chunks 1–6; web “planned” = UI chunk 8 |
| 5 UI/UX | N/A | no expense screens in unpushed product files | — | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 226 / 403 / 389; ExpensesMobile 12; Failed 0 |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:** none.
**Dismissed:** skill status already aligned in `0da8cbf`; web UI planned correct.
**Open:** none. Residual: Sync details held-item copy (chunk 7); ExpenseMismatch P3 copy.
**Out-of-scope:** phone/web UI chunks 7–8.

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify; gates PASS; no product/skill changes beyond this log.

## Ralph Balanced — Expenses phone UI (chunk 7) — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` (synced with origin at start; dirty WT)
- Slice: working-tree expenses plan chunk 7 (More→Expenses pages/VMs, order section, Reports Spent/Profit, Sync details held text, ExpensesUiTests×12)
- Commit auth: yes (this prompt)
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres :5435; JBR

### Snapshot
```
cmd: git status --porcelain
out: M expenses-plan, AppShell, MauiProgram, OrderDetail/Reports/SyncStatus VMs, MorePage,
     OrderDetailPage.xaml, ReportsPage
     ?? Expense* VMs/pages, ExpenseUi, RecordExpense*, ExpensesUiTests
cmd: git diff --stat (product before skills)
out: 9 files changed, 302 insertions(+), 38 deletions(-) (+ ~2.1k LOC new)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | ExpenseAccess.Gate; RecordExpense Validate/Save ULID; Reports AppearAsync | Fixed P2: `HasMoreExpenses` used page size (`OrderDetailViewModel.cs:128`) | IBackAware Cancel; plan-hold SyncItemRow |
| 2 Edge | PASS | ExpensesUi×12 (gate, month clamp, void, offline double-save, held text) | none | unknown plan = NotAllowed |
| 3 Security | PASS | Tailor/Free/Starter gated; Owner/Manager Money section; read-only record blocked | none | — |
| 4 Senior | PASS | class C (UI/VM); skills status update | Fixed P2 skills “phone UI remain” | uiux docs deferred chunk 9 |
| 5 UI/UX | PASS | Ui.Chrome NavBar hidden; AutomationIds; ProfitNote vs CostsNote; category bars text+amount; SemanticProperties | none | Record page Cancel not chrome Back (IBackAware) |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 226 / **415** / 389; ExpensesUi 12; Failed 0 |
| Perf | N/A | class C | — |

### Findings
**Fixed:** `OrderDetailViewModel.cs:128` HasMoreExpenses → `list.Count > ExpensePreviewCount`. Skills → chunks 1–7 phone UI done; web remain.
**Dismissed:** See all uses HasExpenseRows (by design); ExpenseMismatch copy P3.
**Open:** none blocking.
**Out-of-scope:** web chunk 8; uiux docs chunk 9.

### Teardown
Removed `.cursor/ralph/`. Backups `~/.cache/needlebase-ci/backups/ralph-expense-ui7-*`.

### Status
**COMPLETE** — chunk 7 gates PASS; no open P0/P1; commit authorized.

## Ralph Balanced — Expenses phone UI chunk 7 unpushed re-verify — iteration 1 — 27 Nov 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue` ahead 1 of `origin/PlanNameCatalogue`
- Slice: `origin/PlanNameCatalogue..HEAD` = `ffe2326` (phone Expenses screens chunk 7)
- WT clean at start
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres :5435; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: ffe2326 Add phone Expenses screens, order section, and reports profit UI (chunk 7).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | HasMoreExpenses `list.Count >` (OrderDetailViewModel.cs:129); ProfitNote on ReportsPage; ExpensesUi×12 | none | prior chunk-7 fix holds |
| 2 Edge | PASS | focused ExpensesUi 12 | none | — |
| 3 Security | PASS | ExpenseAccess.Gate Free/Tailor/Starter | none | — |
| 4 Senior | PASS | class C; skill status re-check | none | skills already chunks 1–7; web planned = chunk 8 |
| 5 UI/UX | PASS | ProfitNote vs CostsNote; held Sync text; AutomationIds | none | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 226 / 415 / 389; ExpensesUi 12; Failed 0 |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none.
**Dismissed:** skill status already aligned in `ffe2326`; web UI planned correct.
**Open:** none.
**Out-of-scope:** web chunk 8; uiux docs chunk 9.

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify; gates PASS; no product/skill changes beyond this log.

## Ralph Balanced — expenses web UI chunk 8 (27 Nov 2026)

### Discovery
- Branch: `PlanNameCatalogue` (ahead of origin)
- Slice: dirty WT — web Expenses pages, API client, Reports/Orders/nav/activity, CostsNote removal, tests, skills
- Commit auth: yes (this prompt)
- Runtime: Postgres :5435; JAVA_HOME=/opt/android-studio/jbr

### Snapshot
```
cmd: git status --porcelain
out: M expenses-plan + MonthlyReports + ReportsPage + Orders/Reports/nav/activity/API/css/tests; ?? Pages/Expenses/ ExpenseWeb.cs ExpensesPageTests.cs
(+ skill status updates this iteration)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Index/Create/Details models; ExpenseWeb; order empty `Count`+`TotalCount`; ExpensesPageTests 18 | none | Create ClientId regen on conflict; Details STALE/PRG |
| 2 Edge | PASS | month clamp redirect; order removed; voided-only card; IncludeVoided default | none | — |
| 3 Security | PASS | `CanSeeExpenses`→`ExpenseRules.CanManage`; Tailor no API (`Tailor_is_refused_without_calls`); antiforgery + `data-nb-once-submit`; Razor encodes NoteLine | none | AuthorizeFolder("/") |
| 4 Senior | PASS | class C (page-sized list + status cache); CostsNote removed (`rg` absent src/tests); skills → chunks 1–8 | Fixed P2: skill status still said web remain | UI/UX docs = chunk 9 OOS |
| 5 UI/UX | PASS | nav under Reports; ProfitNote; SVG bars CSP-safe; upgrade/read-only/forbidden states; rendered tests | P3 record: Details "Spent on"=category vs Create "What was it for?" | intentional category wording |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api Release `--no-build` | 116 / 387 / 247 / 415 / 389; ExpensesPage+Reports filter 20; Failed 0 |
| Perf | N/A | class C; no harness | — |

### Findings
**Fixed:** P2 skill drift — plans/phases/domain/api/web/mobile/mobile-sync (+ phases.md) now mark expenses chunks 1–8 built; UI/UX docs chunk 9 remain.
**Dismissed:** Tailor/Starter/read-only gating covered by tests; CostsNote removal intentional with ProfitNote; order empty uses Count+TotalCount.
**Open:** none (P0/P1).
**Out-of-scope:** UI/UX docs chunk 9; P3 Details label "Spent on" vs Create "What was it for?".

### Teardown
Removed `.cursor/ralph/` if present; no loop sentinel files left.

### Status
**COMPLETE** — mandatory gates PASS; no open P0/P1; commit authorized.

## Ralph Balanced — unpushed re-verify expenses web chunk 8 (27 Nov 2026)

### Discovery
- WT clean at start
- Unpushed: `6c357ad Add web Expenses pages, order card, and reports profit UI (chunk 8).`
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres :5435; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 6c357ad Add web Expenses pages, order card, and reports profit UI (chunk 8).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | CanSeeExpenses→CanManage; order empty Count+TotalCount; void PRG; ClientId conflict regen; CostsNote absent | none | holds from 6c357ad |
| 2 Edge | PASS | TryResolveMonth; IncludeVoided default; Order removed | none | — |
| 3 Security | PASS | Tailor_is_refused_without_calls; antiforgery render test; data-nb-once-submit | none | — |
| 4 Senior | PASS | class C; skills chunks 1–8 / chunk 9 remain; no stale "web UI remain" | none | skills already in 6c357ad |
| 5 UI/UX | PASS | ProfitNote; SVG spent bars; nav `/Expenses/Index`; See expenses?month= | none | P3 Details "Spent on" residual from prior |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Release `--no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api | 116 / 387 / 247 / 415 / 389; Expenses+Reports 20; Failed 0 |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none.
**Dismissed:** skill status already aligned in `6c357ad`; product findings from chunk-8 review still hold.
**Open:** none.
**Out-of-scope:** UI/UX docs chunk 9; P3 Details label copy.

### Teardown
Removed `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify; gates PASS; no product/skill changes beyond this log.

## Ralph Balanced — PlanNameCatalogue role-aware licence/plan copy (2026-11-30)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1

### Step 0 Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · tracks `origin/PlanNameCatalogue`
- Slice (pre-commit): 49 files, +384/−98 — role-aware licence banners & plan refusals, pending-void badges (`LocalMoneyBadge`), `dd MMM yyyy`, expenses UI/UX skill docs
- Projects: Application, Api, Mobile, Mobile.Data, Web + Domain/Application/Web/Mobile/Api tests + `.cursor/skills`
- Gates: `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`; lint = `-warnaserror`; `dotnet test` Domain/Application/Web/Mobile/Api `-c Release --no-build`; Postgres `:5435` up; JBR OK
- Commit authorization: present in prompt (`commit: authorized`)

### Snapshot (iteration 1, before commit)
```
cmd: git status --porcelain | wc -l
out: 49
cmd: git diff --stat | tail -1
out: 49 files changed, 384 insertions(+), 98 deletions(-)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read LicenseErrors/SubscriptionRules/LocalSubscriptionGate/AuthService/ExpenseUi; `dotnet test` | none P0–P2 | Clear() leaves `_role` (auth SetRole(null) on sign-out); expense list uses Voided+Not synced yet dual badges by design (ExpenseUi.cs:100-105) |
| 2 Edge | PASS | BannerFor null StaffMessage fallback; GetCachedUserAsync sets role at MauiProgram startup | none | Old cached warning without StaffMessage hides staff banner until next pull (intentional vs showing Renew to staff) |
| 3 Security | PASS | SubscriptionWriteGuard role detail; OwnerOnly still hidden via BannerFor; no secrets in diff | none | — |
| 4 Senior | PASS | class C (copy/routing); tests extended (LicensingRules, ExpensesUi, LicenseGate, Web Expenses); API ReportsController/RecordErrorMessages still Owner-default detail (UI layers compensate) | none | API detail residual → Open P3 |
| 5 UI/UX | PASS | Read Expenses cshtml, SubscriptionBanner, MorePage, ExpenseUi; content-and-states/IA/journeys/mobile-screens updated | none | content-and-states EXPENSES_NOT_ALLOWED line still Owner Upgrade wording for API detail |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api `-c Release --no-build` | Domain 116, App 390, Web 247, Mobile 421, Api 389; Failed 0; TEST_PIPE:0 |
| Perf | N/A | class C — message selection / date format / badge text; no harness | — |

### Findings
**Fixed:** none (no in-scope P0/P1/P2 requiring autonomy fix).
**Dismissed:**
- `LocalSubscriptionGate.Clear()` does not clear `_role` (`LocalSubscriptionGate.cs:77-85`) — AuthService.ClearTokensAsync calls `SetRole(null)` (`AuthService.cs:933`); intentional split.
- Expense list dual badges vs payment single `LocalMoneyBadge` — ExpenseUi binds ShowPending+IsVoided; tests assert Description "Voided, Not synced yet".
- BannerFor warning + null StaffMessage → null for staff — prefers no Renew copy over wrong action (`LicenseErrors.cs:51`).
**Open (P3):**
- `ReportsController` still returns `ReportRules.NotAllowedMessage` for all roles (`ReportsController.cs:60-61`); web else-branch / mobile Gate add AskOwner.
- `RecordErrorMessages.For(ExpensesNotAllowed)` / `SubscriptionReadOnly` remain Owner/staff-default constants; UI maps codes to role-aware copy.
**Out-of-scope:** landing copy sign-off noted in expenses-plan; photos/R2.

### Teardown
No `.cursor/ralph/` created this run. No temp/sentinel files. Working tree after feature commit clean except this log commit.

### Status
**COMPLETE** — mandatory gates PASS; no open P0/P1; committed slice as `35f761b`.

## Ralph Balanced — re-verify unpushed role-aware licence copy (2026-11-30)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: `origin/PlanNameCatalogue..HEAD` (unpushed)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · working tree clean
- Ahead of origin: **2** commits
  - `35f761b` Make licence and plan refusals role-aware, with pending-void badges.
  - `fe0f7e4` Record Ralph Balanced clean pass for role-aware licence copy.
- Product slice: same as prior run (49 files in `35f761b`); this run is clean re-verify
- Gates: `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`; lint=`-warnaserror`; Domain/App/Web/Mobile/Api tests; Postgres `:5435` up; JBR OK
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: fe0f7e4 Record Ralph Balanced clean pass for role-aware licence copy.
     35f761b Make licence and plan refusals role-aware, with pending-void badges.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read LicenseErrors.BannerFor; WriteGuard; AuthService SetRole; python spot-checks | none new | prior: Clear() leaves `_role` (SetRole null on ClearTokens) |
| 2 Edge | PASS | BannerFor StaffMessage fallback `LicenseErrors.cs:51`; LocalMoneyBadge void+pending | none | prior: old warning without StaffMessage hides staff banner |
| 3 Security | PASS | WriteGuard role detail; OwnerOnly still null for staff via BannerFor | none | — |
| 4 Senior | PASS | class C; tests still assert role copy + Voided on this device; ReportsController Owner-default detail remains | none | Open P3 holds: `ReportsController.cs:60-61` |
| 5 UI/UX | PASS | grep BannerFor/NotAllowedMessageFor/LocalMoneyBadge wiring still present | none | expense dual badges vs payment StatusBadge (by design) |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=…/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api `-c Release --no-build` | 116 / 390 / 247 / 421 / 389; Failed 0; TEST_PIPE:0 |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none.
**Dismissed:** holds from `fe0f7e4` / `35f761b` (Clear vs SetRole; dual expense badges; StaffMessage warning fallback).
**Open (P3, unchanged):** ReportsController + RecordErrorMessages Owner-default API detail; UI compensates.
**Out-of-scope:** push to origin; landing copy sign-off.

### Teardown
Removed `/tmp/nb-ralph2-*.log`. No `.cursor/ralph/` this run.

### Status
**COMPLETE** — clean re-verify of unpushed commits; gates PASS; no product changes.

## Ralph Balanced — Free → online polish (working tree → 8388390) (2026-11-30)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` (was even with origin; dirty working tree)
- Slice: Free upgrade UX — See plans site URL, PersonName, SaveFeedback/AppToast, Free limit nudge/up-front refusal, Licence chrome UK spelling, android-release `--site-url`
- Projects: Application, Infrastructure, Mobile (+Android), Web, scripts + Application/Mobile/Web tests
- Gates: `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`; lint=`-warnaserror`; Domain/App/Web/Mobile/Api tests; Postgres `:5435` up
- Commit auth: yes (this prompt)

### Snapshot (before commit)
```
cmd: git status --porcelain | wc -l
out: 37
cmd: git diff --stat | tail -1
out: 30 files changed, 396 insertions(+), 104 deletions(-)  (+ 7 untracked)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read FreeUpgradeViewModel/FreeUpsell/SaveFeedback/NavigationService; CreateOrder HasTypedPrice path; DI registers IFreeModeLocalService | none P0–P2 | `_completed` blocks double register (`FreeUpgradeViewModel.cs:101`); optional freeMode null-safe |
| 2 Edge | PASS | PlansUrl rejects `.invalid`/ftp; PersonName single name; NearLimitNudge 80%; LimitAlreadyReached swallows usage read errors | none | YourName MaxLength 100 ≤ First/Surname MaxLength 100 |
| 3 Security | PASS | site URL https validation in android-release.sh; Browser opens only absolute http(s); Android queries for VIEW http/https; password cleared on success | none | — |
| 4 Senior | PASS | class C; ReleaseSiteBaseUrl AssemblyMetadata; tests FreeUpgradeCopy/Fixes/FormFixes; Surname no longer `[Required]` + AuthService null-coalesce | none | standing-rules still say US "License" page name — Out-of-scope |
| 5 UI/UX | PASS | FreeUpgradePage TextLink 48dp + SemanticProperties; Home nudge; More locked Money on Free; Register/License See plans | none | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=…/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api `-c Release --no-build` | 116 / 403 / 247 / 463 / 389; Failed 0; TEST_PIPE:0 |
| Perf | N/A | class C — copy, form UX, browser link, toasts | — |

### Findings
**Fixed:** none (no in-scope P0/P1/P2 requiring autonomy fix).
**Dismissed:** DI optional freeMode — MauiProgram registers `IFreeModeLocalService` singleton so production gets upfront Free caps.
**Open:** none blocking.
**Out-of-scope:** `.cursor/skills/standing-rules.md` still says American spelling for the in-app **License** page name; UI/nav/title now use **Licence** (PolishG15 updated). Align standing-rules when asked.

### Teardown
Removed `/tmp/nb-ralph3-*.log` and `/tmp/nb-ralph3-diff.txt`. No `.cursor/ralph/`.

### Status
**COMPLETE** — gates PASS; no open P0/P1; product committed as `8388390`.

## Ralph Balanced — re-verify unpushed Free → online polish (2026-11-30)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: `origin/PlanNameCatalogue..HEAD` (unpushed)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · working tree clean
- Ahead of origin: **2** commits
  - `8388390` Polish Free → online: See plans, shorter form, and clearer Free limits.
  - `58bab12` Record Ralph Balanced clean pass for Free → online polish.
- Product slice: Free upgrade UX (See plans, PersonName, Free limits, SaveFeedback, Licence chrome)
- Gates: Release `-warnaserror`; Domain/App/Web/Mobile/Api; Postgres `:5435`; JBR
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 58bab12 Record Ralph Balanced clean pass for Free → online polish.
     8388390 Polish Free → online: See plans, shorter form, and clearer Free limits.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | grep `_completed`/PlansUrl/NeedOneValue; python spot-checks (8/8 OK) | none new | holds: double-submit guard `FreeUpgradeViewModel.cs:101` |
| 2 Edge | PASS | PlansUrl `.invalid` hide `FreeUpsell.cs:28`; NearLimitNudge/GoOnlineHint present | none | — |
| 3 Security | PASS | Android https/http queries; site-url in android-release; PlansUrl scheme check | none | — |
| 4 Senior | PASS | class C; prior residual standing-rules US "License" page name still Out-of-scope | none | — |
| 5 UI/UX | PASS | Licence nav; SaveFeedback; Home/More Free paths still in tree | none | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=…/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Domain/App/Web/Mobile/Api `-c Release --no-build` | 116 / 403 / 247 / 463 / 389; Failed 0; TEST_PIPE:0 |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none.
**Dismissed:** holds from `58bab12` / `8388390`.
**Open:** none blocking.
**Out-of-scope:** standing-rules.md still says American **License** for page chrome; UI uses **Licence**.

### Teardown
Removed `/tmp/nb-ralph4-*.log`. No `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify of unpushed commits; gates PASS; no product changes.

## Ralph Balanced — expenses legal + landing wording (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: working-tree diff (expenses Terms/Privacy + Workshop landing)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · up to date with origin before commit
- Slice: docs/legal + web/MAUI Privacy/Terms + `LandingSalesInfo` Workshop highlight + Web.Tests + plans skill notes
- Commands (from CI/README): `dotnet build … -c Release --no-incremental -warnaserror`; `dotnet test … -c Release --no-build`
- Runtime: Java 17 present; Postgres CI port 5435 not required for Web.Tests; no browser needed
- Commit auth: yes (this prompt)

### Snapshot (iteration 1, pre-fix)
```
cmd: git status --porcelain
out: 12 modified files (skills, docs/legal, Privacy/Terms web+mobile, LandingSalesInfo, LandingPageTests, LegalPagesTests)
cmd: git diff --stat
out: 12 files changed, 68 insertions(+), 27 deletions(-)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | python sync check across 3 Privacy copies; Read LegalPagesTests | P2 High: one-year retention omitted expenses while Owner deletion listed them (`privacy-policy.md:67` pre-fix) | Landing old highlight gone (`LandingSalesInfo.cs`) |
| 2 Edge | PASS | three-copy grep for Last updated / Business Data / Expense records | P2 Medium: Act 843 purpose still "order and payment records" only (`privacy-policy.md:40`) | §4 "payment and related records" still covers expenses via "related" |
| 3 Security | PASS | Privacy/Terms.cshtml script/target=_blank check | none | 0 `<script>`; wa.me links keep `rel="noopener noreferrer"` |
| 4 Senior | PASS | class C; LegalPagesTests lock docs+phone; expenses-plan §8 applied flags | none blocking | README.md still says reports record no costs — Out-of-scope |
| 5 UI/UX | PASS | landing highlight + static legal Labels/cshtml | none | copy-only; LineBreakMode WordWrap unchanged |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `dotnet build tests/NeedleBase.Web.Tests/… -c Release --no-incremental -warnaserror` (+ Mobile.Tests same) | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 / MOBILE_BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | `dotnet test tests/NeedleBase.Web.Tests/… -c Release --no-build` | Passed 248 Failed 0; TEST_EXIT:0 |
| Perf | N/A | class C — static legal/marketing copy | — |

### Findings
**Fixed:** P2 one-year retention + purpose list now include expense records in all three Privacy copies; LegalPagesTests asserts both.
**Dismissed:** §4 offline sentence uses "related records"; XSS sinks absent on legal pages.
**Open:** none blocking. P3 residual: staff-delete parenthetical still says "customer, order and payment records stay" (expenses also stay; wording incomplete but accurate enough).
**Out-of-scope:** root `README.md` Workshop status still says NeedleBase records no costs yet.

### Teardown
Removed `/tmp/nb-ralph-legal-*.log`, `/tmp/nb-ralph-legal-TestResults`. No `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — gates PASS; product committed as `b58816c`; residual P3 staff-stay wording + README costs line.

## Ralph Balanced — re-verify unpushed expenses legal + landing (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: `origin/PlanNameCatalogue..HEAD` (unpushed)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · working tree clean
- Ahead of origin: **2** commits
  - `b58816c` Publish expense records in legal copy and Workshop landing profit line.
  - `984e97a` Record Ralph Balanced pass for expenses legal and landing wording.
- Product slice: Terms/Privacy expense wording (3 copies), Workshop landing profit line, Web.Tests locks
- Gates: Release `-warnaserror` Web.Tests + Mobile.Tests; Web.Tests suite; no DB needed
- Commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 984e97a Record Ralph Balanced pass for expenses legal and landing wording.
     b58816c Publish expense records in legal copy and Workshop landing profit line.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | python three-copy sync (Last updated, Expense records, Owner deletion, one-year, purpose) | none new | SYNC_CHECKS PASS |
| 2 Edge | PASS | residual old one-year / old landing highlight absent | none | holds from `b58816c` |
| 3 Security | PASS | Privacy/Terms script + noopener counts | none | scripts=0; blank==noopener |
| 4 Senior | PASS | class C; prior P3 staff-stay + README costs still residual | none blocking | — |
| 5 UI/UX | PASS | landing highlight + static legal still in tree | none | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | Web.Tests + Mobile.Tests Release `-warnaserror` | `0 Warning(s) 0 Error(s)` BUILD_EXIT:0 / MOBILE_BUILD_EXIT:0 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | Web.Tests `-c Release --no-build` | Passed 248 Failed 0; TEST_EXIT:0 |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none.
**Dismissed:** holds from `b58816c` / `984e97a`.
**Open:** P3 staff-stay parenthetical still payment-only; not blocking.
**Out-of-scope:** root `README.md` still says reports record no costs yet.

### Teardown
Removed `/tmp/nb-ralph-legal2-*.log` and `/tmp/nb-ralph-legal2-TestResults`. No `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — clean re-verify of unpushed commits; gates PASS; no product changes.

## Ralph Balanced — receipt PDF + void correction email (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: working-tree slice (A5 Noto PDF, garments, void correction email, legal correction wording)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · dirty then committed
- Slice: Application Receipts PDF writer + fonts; EmailTemplates/Outbox void corrections; PersonName.FirstName; mobile receipt garments/phone; Privacy/Terms correction email; tests
- Commands: Release `-warnaserror` build; `dotnet test` Domain/App/Api/Web/Mobile; Api needs Postgres `:5435`
- Runtime: started `docker compose up -d postgres`; Java 17 present
- Commit auth: yes (this prompt)

### Snapshot (iteration 1)
```
cmd: git status --porcelain
out: 29 modified + Receipts/Fonts + PdfDocumentWriter/ReceiptPdf/TrueTypeFont + PdfText.cs
cmd: git diff --stat
out: 29 files, ~810/+243 (pre-fix); after fix + cancelled PDF test
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read ReceiptPdf/Outbox/EmailTemplates; explore agents | P2 Med: email ReceiptModel omitted `IsOrderCancelled` | paid-so-far excludes voidedIds; void needs prior receiptSent |
| 2 Edge | PASS | cancelled/void banners; SafeFileToken; garment limits | P3: unused `CancelledLine`; amount Fit overflow | BalanceLine carries cancelled wording in text |
| 3 Security | PASS | HtmlEncode/GarmentsHtml; font Load resource-only; SafeFileToken | none P0/P1 High | PDF Tj hex; void reason not emailed |
| 4 Senior | PASS | class C (PDF gen occasional); no new migration (kind string); OFL fonts | Open ask: Starter `PdfReceipts=false` but email still attaches PDF | phone share gated `CanPdfReceipts`; email never gated |
| 5 UI/UX | PASS | A5 layout + legal WordWrap + landing not in this slice | none | Free never shows shop phone (`PhoneForReceipt`) |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Api/Web/Mobile.Tests Release `-warnaserror` | 0 Warning(s) 0 Error(s) |
| Lint | PASS | same `-warnaserror` | 0 Warning(s) |
| Test | PASS | Domain 116; App 429; Api 392; Web 248; Mobile 463 | Failed 0 |
| Perf | N/A | class C — on-demand receipt PDF, not hot path | — |

### Findings
**Fixed:** P2 email PDF cancelled banner — `orderCancelled` through `EmailTemplates`/`CustomerEmailOutbox` + test `CustomerPaymentReceipt_Cancelled_Order_Marks_The_Pdf_Like_The_Phone_Share`.
**Dismissed:** path traversal (embedded fonts only); HTML XSS (`H`/`HtmlEncode`); opt-out blocking void correction (consent fail-closed); AmountText null NRE on non-null model.
**Open (ask):** Should Starter/trial customer receipt emails omit the PDF attachment when `PdfReceipts` is false? (phone share already gates; email does not.)
**Out-of-scope:** dead `CancelledLine` const; README costs line from earlier residual.

### Teardown
Removed `/tmp/nb-ralph-pdf-*.log` and `/tmp/nb-ralph-pdf-TestResults`. No `.cursor/ralph/`. Left compose Postgres running (pre-existing service).

### Status
**COMPLETE WITH NOTES** — gates PASS; product committed as `07c8192`; open product question on Starter PDF email entitlement.

## Ralph Balanced — re-verify unpushed receipt PDF + void email (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: `origin/PlanNameCatalogue..HEAD` (unpushed)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · working tree clean
- Ahead of origin: **3** commits
  - `07c8192` Polish receipt PDFs, void correction emails, and legal correction copy.
  - `420af25` Record Ralph Balanced pass for receipt PDF and void correction email.
  - `ef0a422` Gate receipt email PDFs on PdfReceipts and harden share copy.
- Product slice: A5 Noto PDF, garments, void correction email, PdfReceipts gate, legal correction wording
- Gates: Release `-warnaserror` App/Api/Web/Mobile; Domain/App/Api/Web/Mobile tests; Postgres `:5435`
- Commit auth: yes (user: rerun the loop on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: ef0a422 Gate receipt email PDFs on PdfReceipts and harden share copy.
     420af25 Record Ralph Balanced pass for receipt PDF and void correction email.
     07c8192 Polish receipt PDFs, void correction emails, and legal correction copy.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | python holds: PdfReceipts gate, attachPdf, CancelledLine, void-strike null-guard | none new | SYNC_CHECKS PASS |
| 2 Edge | PASS | Starter no-PDF + cancelled paths still in tree | none | — |
| 3 Security | PASS | HtmlEncode present; font embed LogicalName | none | — |
| 4 Senior | PASS | class C; prior residual opt-out-after-receipt still Open note | none blocking | — |
| 5 UI/UX | PASS | A5 receipt + legal correction copies present | none | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Api/Web/Mobile.Tests Release `-warnaserror` | 0 Warning(s) 0 Error(s) |
| Lint | PASS | same `-warnaserror` | 0 Warning(s) |
| Test | PASS | Domain 116; App 431; Api 393; Web 248; Mobile 463 | Failed 0 |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none (clean re-verify).
**Dismissed:** holds from `07c8192` / `ef0a422` (PdfReceipts gate, cancelled banner/line, void-strike guard).
**Open:** opt-out after receipt still suppresses void correction (consent fail-closed; product/legal note).
**Out-of-scope:** P3 layout Fit / hMetrics / font recompress.

### Teardown
Removed `/tmp/nb-ralph-pdf2-*.log` and `/tmp/nb-ralph-pdf2-TestResults`. No `.cursor/ralph/`.

### Status
**COMPLETE WITH NOTES** — clean re-verify of unpushed commits; gates PASS; no product changes.

## Ralph Balanced — web portal + photos plans (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: working-tree skills/docs (web-plan*, photos-plan, uiux/phases pointers)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · in sync with origin before commit
- Slice: new `photos-plan.md` + `web-plan.md` and feature docs; updates to plans/phases/uiux/web/standing-rules
- Projects touched: **none** (`.cursor/skills` only)
- Commands: CI `detect-changes.sh` treats `.cursor/*` and `*.md` as docs-only (`any=false`) — no Build/Test jobs
- Runtime: N/A (no code/DB)
- Commit auth: yes (this prompt)

### Snapshot (iteration 1)
```
cmd: git status --porcelain
out: 8 modified skills + 7 untracked plan docs under needlebase-plans/
cmd: git diff --stat
out: 8 files, 87 insertions(+), 13 deletions(-) (pre-untracked)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | link crawl 161 OK/0 missing; Read CreateAsync; grep upload vs D14 | P2 High: `web-screens.md` said Order photos "view, upload, delete" vs photos D14 no web upload | `OrderService.CreateAsync` has no role gate (`OrderService.cs:159+`) — code-gaps P-3 claim holds |
| 2 Edge | PASS | W13–W16 table order; journeys stubs say not run | P3 W13 listed after W16 (reordered) | — |
| 3 Security | PASS | plans mark legal PROPOSED; no secrets in slice | none | R2/presign details are plan-only |
| 4 Senior | PASS | class C; docs-only CI classification | none blocking | "Still to verify before building" left intentional |
| 5 UI/UX | PASS | ia/journeys/web-screens planned stubs | fixed upload wording | Pass 5 applies to docs describing UI |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | N/A | docs-only paths (`.cursor/*`, `*.md`) per `detect-changes.sh` | `any=false` on 15 slice paths |
| Lint | N/A | no skill markdown linter defined in repo | — |
| Test | N/A | no test projects touched | — |
| Perf | N/A | class C — documentation only | — |

### Findings
**Fixed:** P2 web-screens Order photos → "view + delete only; no web upload in 7c" (`web-screens.md:132`); W13–W16 table order in `web-plan.md`.
**Dismissed:** relative links resolve; CreateAsync role claim verified; J7 already implies phone upload + web view/delete.
**Open:** none blocking. Plans' § "Still to verify before building" remain pre-code checklist items.
**Out-of-scope:** implementing any planned feature.

### Teardown
No temp artifacts. No `.cursor/ralph/`.

### Status
**COMPLETE** — docs-only gates N/A with evidence; no open P0/P1; product committed as `3a9047e`.

## Ralph Balanced — re-verify unpushed web portal + photos plans (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: `origin/PlanNameCatalogue..HEAD` (unpushed)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · working tree clean
- Ahead of origin: **2** commits
  - `3a9047e` Add decided web portal and order-photos plans (not started).
  - `7b53001` Record Ralph Balanced pass for web portal and photos plans.
- Slice: skills/docs only (photos-plan, web-plan*, uiux/phases pointers)
- Gates: docs-only per `detect-changes.sh` (`.cursor/*`, `*.md` → `any=false`)
- Commit auth: yes (user: rerun the loop on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 7b53001 Record Ralph Balanced pass for web portal and photos plans.
     3a9047e Add decided web portal and order-photos plans (not started).
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | D14 alignment; CreateAsync role check; 161 links | none new | holds from `3a9047e` |
| 2 Edge | PASS | W13–W16 order; journey stubs "not started" | none | — |
| 3 Security | PASS | plans still PROPOSED legal; no secrets | none | — |
| 4 Senior | PASS | class C; docs-only CI | none | pre-build verify lists intentional |
| 5 UI/UX | PASS | web-screens view+delete only | none | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | N/A | docs-only paths | `any=false` |
| Lint | N/A | no skill markdown linter | — |
| Test | N/A | no code/tests in range | — |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none.
**Dismissed:** holds from `3a9047e` / `7b53001` (SYNC_CHECKS PASS).
**Open:** none blocking.
**Out-of-scope:** implementing planned features.

### Teardown
No temp artifacts. No `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify of unpushed plan docs; no product changes.

## Ralph Balanced — web-plan D1 Document service (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: working-tree D1 documents slice (Application/Documents, Api DocumentResponses, Web download + print.css)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue`
- Dirty tree: Documents D1 + skill notes (code-gaps, web-plan, SKILL)
- Commands: `dotnet build … -c Release --no-incremental -warnaserror`; `dotnet test … -c Release` (ci.yml); no separate lint tool — lint = warnaserror
- Projects: Application, Api, Web (+ tests); Postgres `needlebase-postgres-1` :5435 accepting
- Commit auth: yes (this prompt)

### Snapshot
```
cmd: git status --porcelain
out: M skills/AuditActions/_Layout/INeedleBaseApi/NeedleBaseApi/TestSupport
     ?? Documents/ DocumentResponses/ DownloadedDocument/ print.css / three test files
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read CsvWriter/A4/DocumentResponses/NeedleBaseApi | none blocking | TruncatedHeader needs `totalRows` — by design (headers before body) |
| 2 Edge | PASS | DocumentServiceTests 30; formula/empty/cap/slug | none | empty CSV still BOM+header via Flush |
| 3 Security | PASS | IsSafeApiPath; SafeExportFileName; formula guard | P2: `%2e%2e` / `%252e` bypass before harden | absolute URL/`../` already blocked; content-type allowlist |
| 4 Senior | PASS | class C (infra not on hot path yet); warnaserror builds | none | no feature endpoint yet (OW5+) |
| 5 UI/UX | PASS | print.css + _Layout media=print; DocumentDownloadTests | none | print-only header aria-hidden; A4 portrait |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Api/Web.Tests Release `-warnaserror` | 0 Warning(s) 0 Error(s) |
| Lint | PASS | same as Build (`-warnaserror`; no `dotnet format` gate in CI) | 0 warnings |
| Test | PASS | App 461; Api 396; Web 268 (DocumentDownload 21) | all Passed |
| Perf | N/A | class C — document helpers unused by endpoints yet; no harness | — |

### Findings
**Fixed:** P2 `DownloadedDocument.IsSafeApiPath` (`DownloadedDocument.cs:22-48`) — iterative `Uri.UnescapeDataString` rejects `%2e%2e` and `%252e%252e`; tests in `DocumentDownloadTests.cs`.
**Dismissed:** CSV truncated header only when `totalRows` known — documented in `DocumentResponses.cs:20-23`.
**Open:** none blocking. Residual: callers must pass `totalRows` for TruncatedHeader; no production endpoint uses D1 yet.
**Out-of-scope:** building OW5/R5/P5/O4 consumers.

### Teardown
No temp artifacts. No `.cursor/ralph/`.

### Status
**COMPLETE** — mandatory gates PASS; P2 path harden fixed; commit authorized.

## Ralph Balanced — re-verify unpushed D1 Document service (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: `origin/PlanNameCatalogue..HEAD` (unpushed)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · working tree clean
- Ahead of origin: **1** commit
  - `fb0d9be` Add web-plan D1 document service and harden download path checks.
- Slice: Application/Documents, Api DocumentResponses, Web download + print.css, tests, skill notes
- Postgres `needlebase-postgres-1` :5435 accepting
- Commit auth: yes (user: rerun the loop on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: fb0d9be Add web-plan D1 document service and harden download path checks.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read DocumentResponses/NeedleBaseApi/CsvWriter; no TODO/FIXME | none | TruncatedHeader needs totalRows — by design |
| 2 Edge | PASS | DocumentServiceTests; empty/cap/slug/formula | none | — |
| 3 Security | PASS | IsSafeApiPath probe + DocumentDownloadTests; print.css no url( | none new | `%2e%2e`/`%252e`/`foo%2f%2e%2e`/`http%3A` rejected; `100%25` allowed |
| 4 Senior | PASS | class C; Release warnaserror App/Api/Web | none | no production consumer yet |
| 5 UI/UX | PASS | print.css media=print; layout header; CSP self (no url) | none | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Api/Web.Tests Release `--no-incremental -warnaserror` | 0W/0E |
| Lint | PASS | same (`-warnaserror`) | 0 warnings |
| Test | PASS | App 461; Api 396; Web 269 | all Passed |
| Perf | N/A | class C — helpers unused by endpoints | — |

### Findings
**Fixed:** none (clean re-verify).
**Dismissed:** holds from `fb0d9be` path harden; truncated-header design note.
**Open:** none blocking. Residual: first consumers still OW5/R5/P5/O4.
**Out-of-scope:** implementing those consumers.

### Teardown
Removed `/tmp/nb-pathprobe` probe scratch. No `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify of unpushed D1; no product changes.

## Ralph Balanced — web-plan D2 filter/query helpers (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: working-tree D2 (QueryText, FilterDates, TryResolveRange, FilterQuery, list-page wiring)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` @ `db1a874` (tracks origin)
- Dirty D2 slice + skill notes; Postgres `needlebase-postgres-1` :5435 accepting
- Commands: `dotnet build … -c Release --no-incremental -warnaserror`; `dotnet test … -c Release` (ci.yml); lint = warnaserror
- Projects: Application, Web (+ tests)
- Commit auth: yes (this prompt)

### Snapshot
```
cmd: git status --porcelain
out: M skills + MonthlyReports + Activity/Customers/Expenses/Orders/Pager/Payments
     ?? FilterDates.cs QueryText.cs FilterQuery.cs FilterQueryTests (App+Web)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read QueryText/FilterDates/TryResolveRange/FilterQuery; Activity/Expenses wiring | P2: QueryText `t[..max]` could split emoji (`QueryText.cs`) | UtcWindow assumes from≤to — documented caller contract |
| 2 Edge | PASS | FilterQueryTests (range 24mo, blank, future, emoji); Web FilterQuery tests | none after fix | leap AddMonths covered by 2024-01-31 case |
| 3 Security | PASS | Path uses EscapeDataString; page paths hardcoded by callers | none | no secrets; filter text length-capped |
| 4 Senior | PASS | class C; TextCut reuse; docs updated | none | Expenses.MonthUrl still hand-built (P3 residual) |
| 5 UI/UX | PASS | no .cshtml/.css in slice; `_Pager` aria-label unchanged | none | URL builders only |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Web.Tests Release `--no-incremental -warnaserror` | 0W/0E |
| Lint | PASS | same (`-warnaserror`) | 0 warnings |
| Test | PASS | App 498; Web 272 | all Passed |
| Perf | N/A | class C — string helpers / URL build | — |

### Findings
**Fixed:** P2 `QueryText.Normalize` uses `TextCut.Max` so length caps never leave a lone UTF-16 surrogate (`QueryText.cs:1-20`); test `Query_text_does_not_split_an_emoji`.
**Dismissed:** TryResolveRange rules match web-reports copy; FilterQuery drops `p` from Of() so pager owns the page key.
**Open:** none blocking. Residual P3: `Expenses.MonthUrl` still concatenates by hand; `FilterDates` duplicates 2020-01-01 floor vs `ReportRules.EarliestMonth`.
**Out-of-scope:** D3 entitlements; OW/R feature consumers.

### Teardown
No temp artifacts. No `.cursor/ralph/`.

### Status
**COMPLETE** — mandatory gates PASS; P2 surrogate fix closed; commit authorized.

## Ralph Balanced — re-verify unpushed D2 filter helpers (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: `origin/PlanNameCatalogue..HEAD` (unpushed)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · working tree clean
- Ahead of origin: **1** commit
  - `841d00d` Add web-plan D2 filter helpers and make QueryText emoji-safe.
- Slice: QueryText/FilterDates/TryResolveRange/FilterQuery + list-page wiring + tests + skill notes
- Postgres accepting; commit auth: yes (user: run the loop again on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: 841d00d Add web-plan D2 filter helpers and make QueryText emoji-safe.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read QueryText/FilterDates/TryResolveRange/FilterQuery | none new | TextCut.Max holds from `841d00d` |
| 2 Edge | PASS | FilterQueryTests 37; leap Feb29→Feb28; EscapeDataString `a=b&c` | none | leap+1 day rejected |
| 3 Security | PASS | Path escapes; hardcoded page paths | none | — |
| 4 Senior | PASS | class C; Release warnaserror App/Web | none | residual P3 MonthUrl / EarliestMonth dup unchanged |
| 5 UI/UX | PASS | no markup in commit | none | URL builders only |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Web.Tests Release `--no-incremental -warnaserror` | 0W/0E |
| Lint | PASS | same | 0 warnings |
| Test | PASS | App 498; Web 272 | all Passed |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none (clean re-verify).
**Dismissed:** holds from `841d00d` (emoji-safe Normalize; range rules).
**Open:** none blocking. Residual P3: Expenses.MonthUrl hand-built; FilterDates 2020-01-01 duplicate of EarliestMonth.
**Out-of-scope:** D3; OW/R consumers.

### Teardown
Removed `/tmp/nb-d2probe` scratch. No `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify of unpushed D2; no product changes.

## Ralph Balanced — web-plan D3 OfficeTools / ShopDisplay (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: working-tree D3 entitlements + _ShowUpsell

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` @ `dd44c11` (tracks origin)
- Dirty D3 slice + skill notes; Postgres accepting
- Commands: Release `-warnaserror` build + `dotnet test` (ci.yml); lint = warnaserror
- Projects: Application, Infrastructure, Api, Web, Mobile.Tests (fixture sync)
- Commit auth: yes (this prompt)

### Snapshot
```
cmd: git status --porcelain
out: M PlanCatalog/SubscriptionDtos/LicenseService/ApiProblems/Reports + skills + Starter fixtures
     ?? OfficeToolsRules, PlanAccessExtensions, UpsellModel, _ShowUpsell, tests
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read PlanCatalog/LicenseService/UpsellModel/OfficeToolsRules | P2: Starter fixtures kept CanOfficeTools from Unlocked | trial→Starter flags false (OfficeToolsRulesTests) |
| 2 Edge | PASS | PlanCatalogTests; Plan_gating; null entitlements → false | none after fixture fix | complimentary → unlimited ShopDisplay |
| 3 Security | PASS | 403 helpers; no secrets; Razor encodes Upsell body | none | plan fail-closed unchanged |
| 4 Senior | PASS | class C; DTO additive bools; photo caps deferred | none | no feature consumer yet |
| 5 UI/UX | PASS | `_ShowUpsell` aria-labelledby; Reports render test | none | Owner Licence CTA / Manager ask-owner |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Api/Web/Mobile.Tests Release `-warnaserror` | 0W/0E |
| Lint | PASS | same | 0 warnings |
| Test | PASS | App 509; Web 276; Api 396; Mobile filtered 41 | all Passed |
| Perf | N/A | class C — plan flags + upsell markup | — |

### Findings
**Fixed:** P2 Starter test fixtures now clear `CanOfficeTools`/`CanShopDisplay` with `CanReports` (`ExpensesUiTests.cs`, `ExpensesMobileTests.cs`, `ExpensesPageTests.cs`) so they do not inherit Unlimited office flags from `SubscriptionStatusDto.Unlocked`.
**Dismissed:** Upsell Tailor has no CTA (nav hides money/office pages); API staff detail still includes ask-owner line.
**Open:** none blocking. Residual: no OW/O/P6 endpoint consumes the gates yet; photo caps still planned.
**Out-of-scope:** Who owes me / photos.

### Teardown
No temp artifacts. No `.cursor/ralph/`.

### Status
**COMPLETE** — mandatory gates PASS; P2 fixture consistency fixed; commit authorized.

## Ralph Balanced — re-verify unpushed D3 OfficeTools/ShopDisplay (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: `origin/PlanNameCatalogue..HEAD` (unpushed)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` · working tree clean
- Ahead of origin: **1** commit
  - `f883767` Add web-plan D3 OfficeTools/ShopDisplay entitlements and upsell UI.
- Postgres accepting; commit auth: yes (user: rerun the loop on unpushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline origin/PlanNameCatalogue..HEAD
out: f883767 Add web-plan D3 OfficeTools/ShopDisplay entitlements and upsell UI.
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read OfficeToolsRules/UpsellModel/Unlocked; fixture grep | none new | Starter fixtures clear office flags (holds from `f883767`) |
| 2 Edge | PASS | PlanCatalog probe; OfficeToolsTests 44; Plan_gating 7 | none | starter F/F; workshop T/F; production T/T |
| 3 Security | PASS | 403 helpers; fail-closed plan resolve | none | — |
| 4 Senior | PASS | class C; Release warnaserror App/Web/Api | none | residual: no OW consumer yet |
| 5 UI/UX | PASS | Upsell owner link / manager ask (probe + UpsellPartialTests) | none | Reports still uses `_ShowUpsell` |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Web/Api.Tests Release `-warnaserror` | 0W/0E |
| Lint | PASS | same | 0 warnings |
| Test | PASS | App 509; Web 276; Api Plan_gating 7 | all Passed |
| Perf | N/A | class C | — |

### Findings
**Fixed:** none (clean re-verify).
**Dismissed:** holds from `f883767` (fixture P2 closed; catalog matrix).
**Open:** none blocking. Residual: feature endpoints not yet consuming gates.
**Out-of-scope:** Who owes me / photos.

### Teardown
Removed `/tmp/nb-d3probe` scratch. No `.cursor/ralph/`.

### Status
**COMPLETE** — clean re-verify of unpushed D3; no product changes.

## Ralph Balanced — re-verify recently pushed web D1–D3 stack (2026-12-01)

mode: balanced · commit: authorized · max_iterations: 5 · iteration: 1  
scope: recently pushed on `origin/PlanNameCatalogue` — product `fb0d9be`..`f883767` (D1 documents, D2 filters, D3 entitlements)

### Step 0 Discovery
- Repo `/home/helmut/Documents/My Projects/NeedleBase` · branch `PlanNameCatalogue` @ `56ed111` · **in sync** with origin (ahead 0)
- `git fetch origin PlanNameCatalogue` — FETCH_HEAD matches HEAD
- Range: shared infra group (web-plan order 1); ~47 files / +2087 (excl. REVIEW_LOG)
- Postgres accepting; commit auth: yes (user: rerun the loop on recently pushed commits)

### Snapshot
```
cmd: git status --porcelain
out: (clean)
cmd: git log --oneline fb0d9be^..f883767
out: f883767 D3 OfficeTools/ShopDisplay
     dd44c11 D2 re-verify
     841d00d D2 filters
     db1a874 D1 re-verify
     fb0d9be D1 documents
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read QueryText/DownloadedDocument/OfficeToolsRules/_ShowUpsell | none new | prior P2s closed in product commits (path unescape, TextCut, Starter fixtures) |
| 2 Edge | PASS | App filter 111; DocumentDownload/FilterQuery/Upsell/Reports 34 | none | no stale `Unlocked with { CanReports = false }` alone |
| 3 Security | PASS | IsSafeApiPath still iterative unescape; EscapeDataString; plan fail-closed | none | — |
| 4 Senior | PASS | class C; Release warnaserror App/Web/Api | none | no OW consumer yet (intentional) |
| 5 UI/UX | PASS | print.css + _ShowUpsell aria-labelledby; Reports uses partial | none | — |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | App/Web/Api.Tests Release `-warnaserror` | 0W/0E |
| Lint | PASS | same | 0 warnings |
| Test | PASS | App 509; Web 276; Api DocumentResponses+Plan_gating 10 | all Passed |
| Perf | N/A | class C — shared helpers unused by hot endpoints | — |

### Findings
**Fixed:** none (clean re-verify of pushed stack).
**Dismissed:** holds from `fb0d9be` / `841d00d` / `f883767` and prior unpushed re-verifies.
**Open:** none blocking. Residual: D1–D3 have no OW/R/O feature consumers yet.
**Out-of-scope:** photos; Who owes me implementation.

### Teardown
No temp artifacts. No `.cursor/ralph/`.

### Status
**COMPLETE** — recently pushed D1–D3 clean; no product changes.

## Ralph Balanced — OW1 Who owes me API (iteration 1) — 1 Dec 2026

### Snapshot
```
cmd: git status --porcelain (pre-commit)
out: M skills/docs; M ApiProblems/RecordError/IApplicationDbContext/AuditActions/DI/DbContext/snapshot;
     ?? MoneyController, Application/Owed, Contracts/Owed, OwedIndexes migration, Owed*Tests
cmd: git log -1 (post-commit)
out: ec434ef Add who-owes-me OW1 API, OwedIndexes, and tests.
branch: PlanNameCatalogue (ahead of origin)
```

### Discovery (Step 0)
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Slice: web-owes OW1 (API + service + indexes + tests + status docs)
- Commands: `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`; lint = same `-warnaserror` (no separate formatter); tests = `dotnet test` per test project
- Runtime: Postgres `:5435` up; JBR present; commit: **authorized** (Ralph Balanced prompt)

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read OwedService/MoneyController/OwedAge; App+Api owed tests | none | BusinessId throw matches Dashboard; filter validate-before-normalize |
| 2 Edge | PASS | OwedAgeTests (40); MoneyOwed BadFilters/Empty/paging | none | age keys hyphen vs display en-dash intentional; empty shop zeros |
| 3 Security | PASS | explore subagent + RequireStaff/CanView/tenant filters/LIKE strip | none P0–P2 | Tailor MONEY_FORBIDDEN; PII Owner/Manager only; migration SQL static |
| 4 Senior | PASS | migration Up/Down; snapshot HasIndex Status+CustomerId; class **B** | P3 notes only | filtered payments index via SQL (EF can't dual-index same cols); no 20k harness |
| 5 UI/UX | N/A | `git status` — no Web/Views/css in slice | — | OW2 owns `/Money/Owed` |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | 0 warnings |
| Test | PASS | Domain 116, App 547, Api 402, Mobile 463, Web 276 (`-c Release --no-build`) | Failed 0 |
| Perf | N/A | class B, no 20k/perf harness in repo for owed list | deferred OW later |

### Findings
**Fixed:** none (clean first review of OW1).
**Dismissed:**
- Cross-tenant risk — global query filters + no IgnoreQueryFilters (`OwedService.cs:52-65`); RequireStaff sets business.
- Injection via `customer=` — `CustomerSearchKeys.Parse` drops `%`/`_`/`\` (`CustomerSearchKeys.cs:76-80`); age/status/sort whitelisted.
- Authz Tailor — `OwedService.cs:33-36` + `MoneyOwedApiTests.Tailor_Is403_ManagerOk`.
**Open (non-blocking P3):**
- `OwedService.cs:52-65` — materializes all non-cancelled order balances before page (typical shops; 20k perf later).
- `OwedService.cs:251-262` — `Overpaid` list unbounded in response.
- Filtered `IX_Payments_BusinessId_OrderId_Active` not in EF model (by design; SQL in `20261201160441_OwedIndexes.cs:20-25`).
**Out-of-scope:** OW2 web page, OW3–OW7, photos.

### Teardown
No `.cursor/ralph/` created. No temp/sentinel files. `/tmp/ralph-ow1-*.txt` are outside repo (left).

### Status
**COMPLETE** — OW1 committed `ec434ef`; mandatory gates PASS; no open P0/P1.

## Ralph Balanced — OW2 Who owes me web page (iteration 1) — 1 Dec 2026

### Snapshot
```
cmd: git status --porcelain (pre-commit)
out: M skills/docs; M _NavLinks, INeedleBaseApi, NeedleBaseApi, site.css, site.js, TestSupport;
     ?? Pages/Owed/*, OwedPageTests.cs
cmd: git log -1 (post product commit)
out: 3f86505 Add who-owes-me OW2 web page with CSP-safe Print.
branch: PlanNameCatalogue (ahead of origin)
```

### Discovery (Step 0)
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Slice: web-owes OW2 (`/Money/Owed` Razor page, API client, nav, CSS, FakeApi, Web tests, status docs)
- Commands: `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`; lint = same `-warnaserror`; tests = `dotnet test` per test project `-c Release --no-build`
- Runtime: Postgres `:5435` up; JBR present; commit: **authorized** (Ralph Balanced prompt)

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read Index.cshtml(.cs), NeedleBaseApi.GetOwedAsync | P1 Print `onclick` CSP-dead | Filtered null status/sort; Fail(owed) before Loaded |
| 2 Edge | PASS | OwedPageTests empty/filter/normalise; QueryText | none P0–P2 | invalid age/status/sort → null; minAmount parse fail clears |
| 3 Security | PASS | Program.cs CSP `script-src 'self' nonce`; CanSeePayments; Append EscapeDataString | P1 High: Index.cshtml:19 `onclick="window.print()"` blocked by CSP | Tailor no nav + forbidden; Owner/Manager only; GET filters |
| 4 Senior | PASS | compare Expenses/Reports; FakeApi; docs | class **C** (list UI over existing API) | subscription fail → CanOfficeTools false (upsell) matches fail-closed office tools |
| 5 UI/UX | PASS | Index.cshtml + site.css owed grid; render test | — | age text + dots; nb-no-print; details expand; responsive grid |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| Lint | PASS | same `-warnaserror` | 0 warnings |
| Test | PASS | Domain 116, App 547, Api 402, Web 283, Mobile 463 (`-c Release --no-build`) | Failed 0 |
| Perf | N/A | class C — page/client over OW1 API; no new hot path | — |

### Findings
**Fixed:**
- P1 High — `Index.cshtml:19` `onclick="window.print()"` violated CSP (`Program.cs:263` script-src self+nonce, no unsafe-inline) so Print never ran. Replaced with `data-nb-print` + `site.js` click handler; test asserts `data-nb-print` and no `onclick=`.
**Dismissed:**
- Authz Tailor — `Index.cshtml.cs:68-72` + `OwedRenderTests.Tailor_has_no_nav_link_and_page_refuses`; nav under `CanSeePayments`.
- Query injection — `NeedleBaseApi.cs:284-288` `Uri.EscapeDataString`; server still whitelists age/status/sort.
- Subscription fail shows upsell — intentional fail-closed for OfficeTools (`Index.cshtml.cs:125`).
**Open (non-blocking P3):**
- `Index.cshtml:154` — customer `<a>` nested inside `<summary>` (expand vs navigate); acceptable interim until customer details (web-customers).
- `Index.cshtml:195` — “customer page” copy while link is Customers Index by phone (Details page not built).
**Out-of-scope:** OW3 reminders, OW4–OW5 statement/CSV/PDF, photos.

### Teardown
No `.cursor/ralph/` created. No temp/sentinel files in the repo. Backups only under `~/.cache/needlebase-ci/backups/ralph-ow2-*` (outside repo).

### Status
**COMPLETE** — OW2 committed `3f86505`; mandatory gates PASS; no open P0/P1.

---

## Ralph Balanced — web-owes OW3 (reminders) — 2 Dec 2026

### Discovery (Step 0)
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`; branch `PlanNameCatalogue`; slice = OW3 working-tree diff (24 modified + 2 untracked at snapshot)
- Commands (from `.github/workflows/ci.yml` + standing rules): build `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror`; tests `dotnet test` per project. No lint/format step exists in CI (`grep -c format .github/workflows/ci.yml` = 0; code-gaps G3 records format not enforced)
- Projects touched: Application, Api, Infrastructure (AuditLog only), Web, Application/Api/Web tests
- Runtime: Postgres `:5435` up (docker); Chrome present; builds run with `JAVA_HOME=$HOME/.local/jdks/jdk-17.0.21.1+2` (Temurin; Ubuntu JDK `17.0.21.0.3` triggers the pre-existing Android XA0033 — fixed on the machine earlier today); commit: **authorized** (Ralph Balanced prompt)

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | git diff read (server + web), OwedService/MoneyController flow | none | `request!` safe: `RecordReminderAsync` validates channel/id before controller dereferences (MoneyController.Reminder) |
| 2 Edge | PASS | OwedReminderTests (single/multi/capped refs, blank name/shop, future reminder, channels) | P2 High: no evidence the beacon antiforgery token renders → fixed (below) | orderCount>refs ellipsis; TextCut 1000 cap; Accra-day labels |
| 3 Security | PASS | MoneyController/ApiProblems, tenant-filtered `Customers.AnyAsync`, Razor encoding | none | Tailor 403 `MONEY_FORBIDDEN` + unknown/foreign customer 404 (Api tests); audit summary has no names/phones; bearer API = no CSRF surface; beacon POST antiforgery-protected |
| 4 Senior | PASS | diff vs OW1/OW2 patterns, index check `(BusinessId, CustomerId, OccurredAtUtc)` in ApplicationDbContext | class **B** (list endpoint): +2 indexed queries/page, no N+1; additive DTO/endpoint; no migration; no perf harness in repo → measurement N/A-limited | Businesses scoped by explicit own-BusinessId (no tenant filter exists); AuditEntry CustomerId/OrderId additive-optional |
| 5 UI/UX | PASS | Index.cshtml, site.css grid, site.js beacon/copy, OwedRenderTests | P2 above (shared with Pass 2) | named links (`aria-label` with customer name); opt-out/landline → Call; selectable-text fallback; Reminded hidden <md like Last payment |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=…temurin… dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `0 Error(s)` (exit 0 under -warnaserror ⇒ 0 warnings) |
| Lint | N/A | no lint/format command defined in repo (evidence above) | — |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` | Domain 116, Application 559, Web 287, Mobile 463, Api 404 — Failed: 0 (1,829) |
| Perf | N/A | class B, no harness exists | noted, indexed queries only |

### Findings
**Fixed:**
- P2 High — beacon evidence gap: `site.js` logs a reminder via `fetch(?handler=Reminder)` using the `#nb-reminder-log` form's `__RequestVerificationToken`; nothing proved the token renders, so logging could have failed silently forever. Added assertions to `OwedPageTests.Reminders_RenderWhatsAppEmailCopyAndReminded` (`id="nb-reminder-log"` + `__RequestVerificationToken` in HTML); render tests 5/5 PASS, full Web suite 287 PASS.
**Dismissed:**
- Page handler swallows API failures (204 anyway) — intentional best-effort, mirrors `Orders/Details.OnPostWhatsAppAsync`; the draft link itself already opened.
- Cross-shop reminder target — `OwedService.RecordReminderAsync` checks the tenant-filtered `Customers` set, so a foreign id is the same 404 as unknown (Api test covers unknown; filter is the G1-tested fail-closed filter).
- Email draft shown without email opt-in — decided W12 (owner sends from her own mail app); automatic NeedleBase emails unchanged.
**Open (non-blocking):**
- [UNVERIFIED] Real-Chrome click-through (wa.me / default mail app / "Reminded today" after refresh) — hrefs + handler covered by tests; journey J8 runs at OW6 (web-owes-plan.md updated to say so).
**Out-of-scope:** OW4 statement, OW5 PDF/CSV, OW6 dashboard feed, photos 7c.

### Teardown
No `.cursor/ralph/` or sentinel/temp files were created in the repo this run. Backups live outside the repo (`~/.cache/needlebase-ci/backups/ow3-reminders-*`). Working tree clean after the commits below.

### Status
**COMPLETE WITH NOTES** — OW3 committed `3df9648`; mandatory gates PASS; no open P0/P1; one [UNVERIFIED] manual browser check deferred to J8/OW6 by plan.

---

## Ralph Balanced — unpushed commits re-run (OW3 range) — 2 Dec 2026

### Discovery (Step 0, re-run on named range)
- Scope: `origin/PlanNameCatalogue..HEAD` = `3df9648` (OW3 slice) + `6f3c2c5` (its review record); 27 files. The OW2 commits from the earlier snapshot are on origin now. Working tree clean at start.
- Commands/runtime unchanged from the OW3 run above (build `-warnaserror` Release, `dotnet test`, no lint step in CI, Postgres `:5435`, Temurin `JAVA_HOME`); commit **authorized**.

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | re-read range diff; MoneyController/OwedService flow | none new | identical code to the run above; `request!` safety and early role return re-verified |
| 2 Edge | PASS | new HTTP beacon test (below) | P2: beacon `[UNVERIFIED]` at HTTP level → fixed | handler-level tests existed; real binding/antiforgery untested |
| 3 Security | PASS | `git diff origin…HEAD \| grep -iE "password\|secret\|apikey\|token="` sweep (no hits outside antiforgery/auth tokens) | none | antiforgery enforced over HTTP (400 without token, proven below) |
| 4 Senior | PASS | range stat; test-integrity check | class **B** unchanged (indexed queries; no harness) | REVIEW_LOG claims in range match tool output of both runs |
| 5 UI/UX | PASS | beacon test over the real Razor host | none new | external wa.me/mail-app opening remains a browser behaviour, still manual |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (Temurin) | exit 0 (0 errors; warnings are errors) |
| Lint | N/A | no lint/format step defined in repo | — |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` | Domain 116, Application 559, Web 288 (+1 new), Mobile 463, Api 404 — Failed: 0 (1,830) |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:**
- P2 — reminder beacon unverified over HTTP. New `OwedPageTests.ReminderBeacon_OverHttp_NeedsAntiforgery_ThenRecords` (committed `8484d82`): GET `/Money/Owed` → extract `__RequestVerificationToken` → POST `?handler=Reminder` without token = **400**, with token = **204**, `FakeApi.Reminders` contains `("c1","whatsapp")`. This closes the HTTP half of the previous run's open item; only the external wa.me/mail-client behaviour remains manual (J8 at OW6).
**Dismissed:** all dismissals from the OW3 run above stand (identical production code).
**Open (non-blocking):** [UNVERIFIED] real-Chrome wa.me / default-mail-app click (external apps; J8/OW6).
**Out-of-scope:** OW4+.

### Teardown
No loop artifacts/sentinels created in the repo. One backup outside the repo (`~/.cache/needlebase-ci/backups/ralph-unpushed-*`). Working tree clean after commits.

### Status
**COMPLETE WITH NOTES** — unpushed range re-reviewed; gates PASS; no open P0/P1. Commits: `8484d82` + this record.

---

## Ralph Balanced — unpushed commits re-run #3 (OW3 range) — 2 Dec 2026

### Discovery (re-run on named range)
- Scope: `origin/PlanNameCatalogue..HEAD` = `3df9648`, `6f3c2c5`, `8484d82`, `f4460fd` (OW3 + beacon test + records); working tree clean at start. Commands/runtime unchanged (Temurin `JAVA_HOME`, Postgres `:5435`, no lint step); commit **authorized**.

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | range diff re-read | none new | production code identical to runs 1–2 |
| 2 Edge | PASS | AuditQueryService prefix rule (`AuditQueryService.cs:53`) | none | `action=money.` prefix + exact-action both defined |
| 3 Security | PASS | audit DTO/visibility rules from run 1 | none | Owner-only assertion via owner token; Manager/Tailor visibility unchanged (no `auth.*` in this action) |
| 4 Senior | PASS | new API test (below) | P2: `money.` Activity group never exercised end-to-end → fixed | group list + Display existed only as constants |
| 5 UI/UX | PASS | Activity page consumes `AuditActions.Groups` (web run 1) | none new | external wa.me/mail-app remains manual |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (Temurin) | exit 0 |
| Lint | N/A | no lint/format step defined in repo | — |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` | Domain 116, Application 559, Web 288, Mobile 463, Api 405 — Failed: 0 (1,831) |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed:**
- P2 — `MoneyOwedApiTests.Reminder_AppearsInActivity_ByGroupAndCustomer`: after `POST api/money/reminders`, `GET /api/audit?action=money.` returns exactly the reminder row (`money.reminder_opened`, display "Payment reminder opened", CustomerId set, summary "Opened an email payment reminder"), and `customerId` + exact-action filters find it. The operability surface for the new audit action is now proven, not just constant-deep.
**Dismissed:** everything from runs 1–2 (identical production code).
**Open (non-blocking):** [UNVERIFIED] real-Chrome wa.me / default-mail-app click (external; J8 at OW6).
**Out-of-scope:** OW4+.

### Teardown
No loop artifacts in the repo; backup outside the repo (`~/.cache/needlebase-ci/backups/ralph-unpushed3-*`). Working tree clean after commits.

### Status
**COMPLETE WITH NOTES** — gates PASS; no open P0/P1. Commits: test + this record.

---

## Ralph Balanced — unpushed commits re-run #4 (OW3 range) — 2 Dec 2026

### Discovery (re-run on named range)
- Scope: `origin/PlanNameCatalogue..HEAD` = 6 commits (`3df9648`…`ddf13c3`); working tree clean at start. The one item open across runs 1–3 — real-Chrome click verification — hits the G8 stop rule if left unresolved again, so this run resolves it at runtime instead of re-recording it.
- Runtime this run: Api (`:5036`) + Web (`:5272`) Release binaries (Development env, dev Postgres), seeded owner `ama@amastitches.dev`; headless Chrome 158 via raw CDP from Node 24. Commit **authorized**.

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | live Api: created customer + order (`unit:"cm"` is the wire value — first attempt with `"Centimetres"` correctly 400'd) | none in slice code | dev-data creation error was the probe's payload, not a product bug (Api tests use the constant) |
| 2 Edge | PASS | `GET api/money/owed?customer=Browser` live | none | reminder text/subject/`Not reminded yet` exact on live server |
| 3 Security | PASS | curl web login (antiforgery + `NeedleBaseAuth` cookie), Chrome with only the auth cookie set | none | login 302 → Dashboard; owed page 200 only with cookie |
| 4 Senior | PASS | full gates (below) | class **B** unchanged | no code changed this run; only the plan doc's verification note |
| 5 UI/UX | PASS | **headless Chrome (CDP)**: DOM hrefs, real Copy click, reload | **Open item from runs 1–3 RESOLVED** (below) | pressing Send inside WhatsApp/mail app is the owner's by design (tap-to-send) |

### Runtime evidence (Pass 5)
- BEFORE: `a[data-channel="whatsapp"].href = https://wa.me/233245550999?text=Hello%20Browser…GH₵%20300.00…order%20%237VPGZ2AY…`, `a[data-channel="email"].href = mailto:browsercheck@example.test?subject=Ama%20Stitches%3A…`, Copy button present.
- Real click on Copy → button label became "Reminder copied. Paste it into your email." (clipboard feedback) and the site.js beacon posted (antiforgery + handler + Api audit).
- Reload → `{ remindedToday: true, notReminded: false }`: the row shows "Reminded today".

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (Temurin) | exit 0 |
| Lint | N/A | no lint/format step defined in repo | — |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` | Domain 116, Application 559, Web 288, Mobile 463, Api 405 — Failed: 0 (1,831) |
| Perf | N/A | class B, no harness | — |

### Findings
**Fixed/Resolved:**
- [UNVERIFIED → VERIFIED] Real-browser reminder loop (see Pass 5 evidence). `web-owes-plan.md` OW3 accept line updated; committed with this run's doc commit.
**Dismissed:** all prior runs' items (production code untouched since `3df9648`).
**Open:** none for OW3. (OW4 statement is next by plan, not started.)
**Out-of-scope:** OW4+.

### Teardown
Stopped the Api/Web processes started here; deleted the browser-check customer/order through the Api (204/204); removed `/tmp/nb-ow3-check` (incl. Chrome profile, cookies, probe script). Docker Postgres left running (shared dev/test infra from earlier runs). Working tree clean after commits.

### Status
**COMPLETE** — gates PASS; no open P0/P1; OW3's browser verification finally done at runtime.

---

## Ralph Balanced — OW4 customer statement (working-tree slice) — 2 Dec 2026

### Snapshot
Branch `PlanNameCatalogue` @ `754cea9`; 23 slice files (17 modified + 6 new): Application (`CustomerStatement`, `StatementDtos`, `OwedService.StatementAsync`, `RecordError.OfficeToolsNotAllowed`), Api (`GET api/customers/{id}/statement`), Web (`/Customers/Statement/{id}`, owed-page link), 3 test projects, status docs.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → 0 warnings, 0 errors |
| Lint | N/A | `grep -ci "format\|lint" .github/workflows/ci.yml` → 0; CI defines build+test only |
| Test | PASS | 1,855 tests, 0 failed (Domain 116, Application 570, Web 298, Mobile 463, Api 408) |
| Perf | N/A | Classification B (customer-scoped reads); no perf harness in repo |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Builder opening/closing maths (`CustomerStatement.cs:70-92`) proven by 11 builder tests incl. period-after (opening=closing) and mid-period cases |
| 2 Edge cases | PASS | — | Cancel clamp `CustomerStatement.cs:54`; empty history test; orphan payment ref falls back (`:63,88`) without affecting money |
| 3 Security | PASS | — | Role+plan gates in service; tenant-filtered sets, `Businesses` scoped explicitly (`OwedService.cs:369-372`); DTO carries no payment notes/void reasons (`StatementDtos.cs`); diff secrets grep matched only `CancellationToken` lines |
| 4 Senior dev | PASS | F2 fixed | Enum ordinal shift harmless — no `(int)RecordError` casts anywhere (grep empty), wire codes are strings; `new OwedService` nowhere (grep empty) so ctor change is DI-only; queries indexed (`ApplicationDbContext.cs:571-572`) |
| 5 UI/UX | PASS | F1 fixed | `scope`/`caption`/labels in place; voided lines carry the words "Payment voided — not counted", not colour alone |

### Findings
- **Fixed F1 (P3)** — `Pages/Customers/Statement.cshtml:32-33`: "Last 3/12 months" presets set only `from`, so the header read "Period: From …". Now closed ranges (`to = Today`) reading "X to Y". Test: `StatementPageTests.PeriodUrl_presets_carry_both_bounds`.
- **Fixed F2 (P3)** — `OwedService.cs:342,373`: statement did two entitlement reads (`HasOfficeToolsAsync` wraps `GetEntitlementsAsync`, then again for `ShopPhoneOnReceipts`). Now one `GetEntitlementsAsync` + `OfficeToolsRules.HasOfficeTools`; behaviour proven unchanged by `Statement_Starter403_Tailor403_OtherShop404` passing.
- **Dismissed** — payment timestamped before its order (device clock skew) can show a negative running balance mid-statement; chronological display only, closing always correct. Negative charge format `GH₵ -300.00` follows `Money.Format`, consistent with the app.

### Teardown
No temp/sentinel files created (fixes edited slice files in place; pre-fix backups under `~/.cache/needlebase-ci/backups/ralph-ow4-20261202-075244/`). `git status --porcelain` after commit shows only the slice commit; nothing unrelated touched.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. Committed (authorized by the Ralph prompt); not pushed.

## Ralph Balanced re-verify — unpushed range (1 commit) — 2 Dec 2026
Range `origin/PlanNameCatalogue..HEAD` = `19a9d26` only (the OW4 slice above). Discovery carried forward unchanged. F1 (`Statement.cshtml:32-33` closed preset ranges) and F2 (`OwedService.cs:343` single entitlement read, `HasOfficeToolsAsync` gone) confirmed present in the committed tree via `git show`. Build (0/0) and full test suite (1,855) ran on this identical tree earlier in the session; statement slices re-run now: Api 12/12, Web 10/10, Application 11/11 PASS. No new or repeated findings; no open P0/P1. Teardown: no temp files created; tree clean.
**Status: COMPLETE.**

---

## Ralph Balanced — OW5 statement PDF + owed CSV (working-tree slice) — 2 Dec 2026

### Snapshot
Branch `PlanNameCatalogue` @ `c9a7b77`; 19 slice files (16 modified + 3 new): Application (`StatementPdf`, `OwedDocuments`, `OwedService` refactor + `StatementPdfAsync`/`OwedCsvAsync`), Api (`statement.pdf`, `owed.csv`), Web (Download PDF/CSV handlers + buttons), tests, docs. Discovery carried forward (same repo/CI; no lint step in `ci.yml`).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → 0 warnings, 0 errors |
| Lint | N/A | No lint/format step in `.github/workflows/ci.yml` |
| Test | PASS | 1,863 tests, 0 failed (Domain 116, Application 573, Web 301, Mobile 463, Api 410) |
| Perf | N/A | Classification B (CSV/statement reads are customer/shop-scoped; owed computation already loads balances in memory since OW1); no perf harness in repo |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Extraction is a verbatim move (`git diff OwedService.cs`: tail unchanged, now fed by `GroupedOwingAsync`); controller checks the typed result before streaming; audit can't break a download (`AuditLog.cs:73` catches) |
| 2 Edge cases | PASS | — | Empty statement PDF prints "Nothing owed" + "No orders yet…" (test); empty CSV still writes BOM+header (`CsvWriter.FlushAsync` doc); >10,000-row CSV sets the truncated header (`totalRows: rows.Count`) |
| 3 Security | PASS | — | Role+plan gates run in the service before any byte; `CsvCell.Text` formula-guards names/phones; statement DTO carries no payment notes/void reasons; web download path validated (`NeedleBaseApi.cs:226` `IsSafeApiPath`); secrets grep on the diff: no matches |
| 4 Senior dev | PASS | — | API additive only; no migrations; 14 Api owed tests (incl. all OW1–OW4 regressions) pass against the refactored service |
| 5 UI/UX | PASS | — | Download PDF only renders with a loaded statement (page is plan-gated); Download CSV inside the `CanOfficeTools` block; button row is `nb-no-print` |

### Findings
- **None fixed** — no P0–P3 findings met the fix bar.
- **Recorded (P4)** — the web handlers ignore `DownloadedDocument.Truncated` (a >10,000-order CSV); the file is delivered and the API marks the header, but the page can't banner a file download. Accepted at this scale; revisit if a shop ever nears the cap.
- **Dismissed** — `FilterSummary` runs only after service-side filter validation (`OwedAge.Display` also falls back to the raw bucket, `OwedAge.cs:29`); PDF closing summary duplicates no totals (`A4Document.Summary` single bold item).

### Teardown
No temp/sentinel files created (backups from the build phase live under `~/.cache/needlebase-ci/backups/ow5-docs-20261202-080045/`, outside the repo). `git status --porcelain` after commit: clean.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. Committed (authorized by the Ralph prompt); not pushed.

## Ralph Balanced re-verify — unpushed range (1 commit) — 2 Dec 2026
Range `origin/PlanNameCatalogue..HEAD` = `ddefe78` only (the OW5 slice above). Discovery carried forward unchanged. Endpoints (`MoneyController.cs:130,156`), the shared `GroupedOwingAsync` computation (3 references) and the run's own review record confirmed in the committed tree via `git show`. Build (0/0) and full suite (1,863) ran on this identical tree earlier in the session; OW5 slices re-run now: Api 14/14, Application PDF 3/3, Web statement/owed 37/37 PASS. The P4 note (web ignores `DownloadedDocument.Truncated`) stands as recorded. No new or repeated findings; no open P0/P1. Teardown: no temp files created; tree clean.
**Status: COMPLETE.**

---

## Ralph Balanced — OW6 Top owing feed + J8 (working-tree slice) — 2 Dec 2026

### Snapshot
Branch `PlanNameCatalogue` @ `f7cdc97`; 19 slice files (18 modified + 1 new): Api (`GET api/money/owed/top`), Application (`TopOwingAsync`, `TopOwingCustomerDto`), Web (dashboard card + client), tests, uiux/plan docs. Discovery carried forward (same repo/CI; no lint step in `ci.yml`).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → 0 warnings, 0 errors |
| Lint | N/A | No lint/format step in `.github/workflows/ci.yml` |
| Test | PASS | 1,869 tests, 0 failed (Domain 116, Application 573, Web 306, Mobile 463, Api 411) |
| Perf | N/A | Classification B; no perf harness in repo |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Guards mirror `OwedCsvAsync`; feed failure isolated to the card (`Index.cshtml.cs` best-effort block; test `Feed_failure_hides_the_card_not_the_page`) |
| 2 Edge cases | PASS | — | `take` clamped 1–20 in service and client; empty feed hides the card (`Model.TopOwing.Count > 0`); `take=abc` is a framework 400 |
| 3 Security | PASS | — | Role gate in service (Api test: Tailor 403 `MONEY_FORBIDDEN`); Razor-encoded names; row href `Uri.EscapeDataString`; diff secrets grep: no matches |
| 4 Senior dev | PASS | — | Classification B: dashboard (Owner/Manager) now also runs the owing computation — same cost shape as the owed list's first page, low-frequency page, fresh numbers required (W10: no cross-request cache). API additive; `DashboardSummaryDto` untouched by design |
| 5 UI/UX | PASS | — | Runtime evidence: J8 headless-Chrome run this session, 14/14 checks (Top owing card → See all → filters → statement → PDF/CSV downloads). Age in words, chip has text, standard `nb-list`/`nb-chip` patterns |

### Findings
- **None fixed** — no P0–P3 findings met the fix bar.

### Teardown
J8 artefacts were already cleaned in the build phase (instances stopped, `/tmp/nb-ow6-check` deleted; one cancelled test order with voided payments remains in the local dev DB — orders with payments cannot be deleted by design). Nothing created by this run; `git status --porcelain` after commit: clean.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. Committed (authorized by the Ralph prompt); not pushed.

---

## Ralph Balanced — flaky bulk-digest test fix (working-tree slice) — 2 Dec 2026

### Snapshot
Branch `PlanNameCatalogue` @ `f5bd695`; 1 file: `tests/NeedleBase.Api.Tests/StaffApiTests.PlanEmails.cs` (assertion scoping). Slice originated from a CI failure (`Reassign_sends_one_bulk_digest_not_one_per_order`: expected 1, actual 2). Discovery carried forward (same repo/CI; no lint step in `ci.yml`).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → 0 warnings, 0 errors |
| Lint | N/A | No lint/format step in `.github/workflows/ci.yml` |
| Test | PASS | 1,869 tests, 0 failed (Domain 116, Application 573, Web 306, Mobile 463, Api 411); the fixed test itself passed 8/8 repeat runs before this gate |
| Perf | N/A | Classification C (test-only change; no product path touched) |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Only a test predicate changed; digest delivery is awaited (`WaitForAsync`) before counting |
| 2 Edge cases | PASS | — | Late creation emails target `fromId` only (`CreateOrderAsync(owner.Token, fromId)` ×3, `StaffApiTests.cs:320-330`), so recipient-scoping removes the race entirely; no scenario email to `toId` can queue after the digest |
| 3 Security | N/A→PASS | — | No product code, no secrets (verbatim diff in run snapshot) |
| 4 Senior dev / test integrity | PASS | F1 fixed | Assertion keeps its teeth: per-order emails to the recipient would count 3 and fail; "3 orders" body assert retained. Product behaviour verified correct in `PlanEmailService.cs:99-163` (1 order → single, many → one digest) |
| 5 UI/UX | N/A | — | Diff is a single test file |

### Findings
- **Fixed F1 (P2, flaky test)** — `StaffApiTests.PlanEmails.cs:239`: counted `order_assigned`/`order_assigned_bulk` emails to **any** recipient; creation singles to the first tailor race through the async SMTP queue (`PlanEmailAssignmentBuffer` → `TryQueue` → background sender) and can land after the test's drain, inflating 1 → 2 (seen in CI; locally too fast to reproduce, 6/6 passes pre-fix). Now counts only the digest recipient. Product code untouched.

### Teardown
No temp/sentinel files created (pre-fix backup under `~/.cache/needlebase-ci/backups/ci-digest-flake-20261202-083724/`). `git status --porcelain` after commit: clean.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. Committed (authorized by the Ralph prompt); not pushed. This should return the CI Api step to green.

## Ralph Balanced re-verify — unpushed range (2 commits) — 2 Dec 2026
Range `origin/PlanNameCatalogue..HEAD` = `f5bd695` (OW6) + `272a8ab` (flaky-test fix), both fully reviewed and gated earlier in this session (records above). Discovery carried forward unchanged. Committed-tree checks via `git show`: `owed/top` endpoint and dashboard "Top owing" card present; recipient-scoped assertion present at `StaffApiTests.PlanEmails.cs:239-242`. Build (0/0) and full suite (1,869) ran on this identical tree earlier in the session; affected slices re-run now: Api owed + digest test 16/16, Web dashboard 13/13 PASS. No new or repeated findings; no open P0/P1. Teardown: no temp files created; tree clean.
**Status: COMPLETE.**

## Ralph Balanced — OW7 phone owed line slice — 2 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): 11 modified files + new `tests/NeedleBase.Mobile.Tests/CustomerOwedTests.cs` on branch `PlanNameCatalogue` (100 insertions, 11 deletions + 173-line test file). Slice: `IOrderLocalService.GetOwedForCustomerAsync` + `CustomerOwedDto`, `OrderLocalService` implementation, `CustomerDetailViewModel` owed line, `CustomerDetailPage.xaml` label, 3 new tests, OW7 status updates in 7 plan/skill docs. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/ow7-phone-20261202-085618/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (Temurin `JAVA_HOME`) → 0 warnings, 0 errors |
| Lint | N/A | `grep -in "format\|lint" .github/workflows/ci.yml` → no format/lint step (CI defines build+test only) |
| Test | PASS | 1,872 tests, 0 failed (Domain 116, Application 573, Web 306, Mobile 466 incl. 3 new `CustomerOwedTests`, Api 411) |
| Perf | N/A | Classification B (page-load local read, no harness). Index evidence: `LocalDbContext` Orders config `HasIndex(x => new { x.BusinessId, x.CustomerId })`; payments read bounded to this customer's orders |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Generation guard `if (generation == _loadGeneration)` before `Owed = owedNow` (`CustomerDetailViewModel.cs` LoadAsync); owed read has its own try/catch (line hidden, page never fails); service early-returns `(0,0)` on no orders and defaults unpaid orders to 0 via `TryGetValue` (`OrderLocalService.cs` GetOwedForCustomerAsync) |
| 2 Edge cases | PASS | F1 fixed (test strengthened) | SQLite `IN` list at >32k orders/customer dismissed: per-customer on-device scale, existing local services use the same pattern. Unicode/format via `Money.Format` en-GH (`PaymentDtos.cs:107-112`) |
| 3 Security | PASS | — | Tenant filters on both queries (`o.BusinessId == businessId`, `p.BusinessId == businessId`); no raw SQL; no role gate needed — plan-approved phone line (`web-owes-plan.md` §1) and the phone already shows order balances to signed-in staff; `Owed = null` in `ClearCustomerFields()` so a reused page never shows the previous customer's money |
| 4 Senior dev / test integrity | PASS | P4 note (accepted) | Interface member carries a zero default (precedent `ILocalDatabaseService.cs:18` `CountUnsyncedAsync => Task.FromResult(0)`) so six hand-written test doubles compile unchanged; only production implementation is `OrderLocalService`. Tests run the real services against real SQLite, incl. VM end-to-end. DI: `AddSingleton<IOrderLocalService, OrderLocalService>()` `MauiProgram.cs:98`, `AddTransient<CustomerDetailViewModel>()` `MauiProgram.cs:135` — optional trailing ctor param is container-filled |
| 5 UI/UX | PASS | — | Label 16 bold `Charcoal` (#202A32 on white, `Colors.xaml:18`), `SemanticProperties.Description="Money this customer still owes"`, hidden when `HasOwed` false, singular/plural in `OwedText`, copy matches the plan's decided wording; compiled bindings validated by the warnaserror build |

### Findings
- **Fixed F1 (P3, test integrity)** — `CustomerOwedTests.cs`: the exact-zero boundary (order paid in full, balance == 0) was not exercised; the `b > 0` filter was only bracketed by −50 and positive cases. Added a paid-in-full GH₵ 120 order; expected total/count unchanged (600 / 2). Suite re-run green.
- **Dismissed (P4, accepted)** — the DIM zero default could mask a forgotten override in a hypothetical second implementation; documented in the interface comment, one production implementation exists, plan-complete feature. No action.

### Teardown
No temp/sentinel files created by this run (test temp DBs go to `%TEMP%` and are per-test GUID files, the established pattern). `git status --porcelain` after commits: clean. Nothing outside the slice touched.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. OW7 slice committed (authorized by the Ralph prompt); this log committed separately. Not pushed. Who owes me OW1–OW7 is complete.

## Ralph Balanced re-verify — unpushed range (2 commits) — 2 Dec 2026
Range `origin/PlanNameCatalogue..HEAD` = `b2f5251` (OW7) + `c9484f0` (review record), both fully reviewed and gated earlier in this session (record above). Discovery carried forward unchanged. Committed-tree checks via `git show`: tenant-filtered owed queries, `b > 0` positive-only rule, load-generation guard, `Owed = null` on field clear, `OrderCount: > 0` text guard all present; log commit touches only `REVIEW_LOG.md`. Build (0/0) and full suite (1,872) ran on this identical code tree earlier in the session (only `REVIEW_LOG.md` changed after); affected slice re-run now on the committed tree: Mobile.Tests 466/466 PASS (includes the 3 `CustomerOwedTests` and every `IOrderLocalService` test-double consumer). No new or repeated findings; no open P0/P1. Teardown: no temp files created; tree clean.
**Status: COMPLETE.**

## Ralph Balanced — WC1 web API client + form pattern slice — 2 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): 11 modified files + 4 new (`Services/ClientIds.cs`, `Services/ApiProblemExtensions.cs`, `Services/WriteAccess.cs`, `tests/.../FormPatternTests.cs`) on branch `PlanNameCatalogue` (139 insertions, 14 deletions + new files). Slice: six typed write methods on `INeedleBaseApi`/`NeedleBaseApi` (create/update customer, email consent, create order, record/void payment), `ClientIds` hidden-id helper (Expenses create form rewired to it), `ApiProblemExtensions` + `AppPageModel.FailForm`, `WriteAccess` read-only gate, `FakeApi` stubs, 6 new tests, WC1 status in 5 plan/skill docs. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/wc1-form-pattern-20261202-091618/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (Temurin `JAVA_HOME`) → 0 warnings, 0 errors |
| Lint | N/A | `grep -in "format\|lint" .github/workflows/ci.yml` → no format/lint step (CI defines build+test only, 9 dotnet invocations) |
| Test | PASS | 1,878 tests, 0 failed (Domain 116, Application 573, Web 312 incl. 6 new WC1 tests, Mobile 466, Api 411) |
| Perf | N/A | Classification C: no page calls the new write methods yet; no existing path changed except the Expenses form's id minting (same cost) |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | `FailForm` skips ModelState when `Fail` redirects (401); client methods delegate to the shared `SendAsync<T>` (201 + offline + ProblemDetails inherited; double-submit test proves 201 success); Expenses rewiring equivalent on real input (hidden ids carry no whitespace; `KeepOrNew` trim covered in `FormPatternTests`) |
| 2 Edge cases | PASS | F1 recorded (P3) | `KeyMatches("Lines[0]")` → segment "0" matches no field name; `AddToModelState` empty key = validation-summary level (standard ASP.NET); overlong/missing posted id → minted (`ClientIds.IsUsable`), matching the Api's `[MaxLength(FieldLimits.Id)]` |
| 3 Security | PASS | — | Only two `INeedleBaseApi` implementers exist (real + `FakeApi`), both updated; every id `Uri.EscapeDataString` (tests assert `c%2F1`, `p%2F1`); no new server endpoints — role/read-only enforcement stays server-side (consent PUT `RequireManagerOrOwner`, `SubscriptionWriteGuard`); Web helpers are presentation-only and say so (`WriteAccess` comment) |
| 4 Senior dev / test integrity | PASS | — | Double-submit proven at the client (same request posted twice → identical `"id"` bodies, success both times, `ApiClientTests.Create_customer_double_submit_sends_the_same_client_id`); server replay verified at `OrderService.cs:168` / `PaymentService.cs:129`. REST-level replay tests from web-plan §5A.4 stay scheduled with WC2–WC4 (outside WC1's acceptance: unit tests + idempotent double submit) |
| 5 UI/UX | N/A | — | No `.cshtml` or page markup in the slice (file list in snapshot); only a page-model helper + services |

### Findings
- **Recorded F1 (P3, no action per autonomy rules)** — `ApiProblemExtensions.FieldError` returns the first enumerated match; with both `"Amount"` and `"Lines[0].Amount"` keys it doesn't guarantee exact-name priority. In practice JSON insertion order puts the plain key first; revisit if WC3 (nested garment lines) shows a wrong message. Fix would be two-pass matching.

### Teardown
No temp/sentinel files created by this run. `git status --porcelain` after commits: clean. Nothing outside the slice touched.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. WC1 slice committed (authorized by the Ralph prompt); this log committed separately. Not pushed. Next in the web track: WC2 (new/edit customer forms).

## Ralph Balanced re-verify — unpushed range (2 commits) — 2 Dec 2026
Range `origin/PlanNameCatalogue..HEAD` = `eaf51a7` (WC1) + `c647743` (review record), both fully reviewed and gated earlier in this session (record above). Discovery carried forward unchanged. Committed-tree checks via `git show`: six write methods delegate to `SendAsync<T>` with `Uri.EscapeDataString` ids; Expenses create form uses `ClientIds.New()`/`KeepOrNew`; log commit touches only `REVIEW_LOG.md`. Build (0/0) and full suite (1,878) ran on this identical code tree earlier in the session (only `REVIEW_LOG.md` changed after); affected project re-run now on the committed tree: Web.Tests 312/312 PASS (includes `ApiClientTests`, `FormPatternTests`, Expenses page tests). The P3 recorded in the slice review (`FieldError` exact-match priority) stands as recorded; no new or repeated findings; no open P0/P1. Teardown: no temp files created; tree clean.
**Status: COMPLETE.**

## Ralph Balanced — WC2 new/edit customer slice — 2 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): 14 modified files + 9 new (Customers `CustomerFormModel.cs`, `New/Edit/Details` pages + `_CustomerForm.cshtml`, `CustomerFormTests.cs`) on branch `PlanNameCatalogue`. Slice: 3 client read methods (`GetCustomerAsync`, `FindCustomersByPhoneAsync`, `GetEmailConsentAsync`), New/Edit customer forms with duplicate-phone warning + consent ticks, minimal customer Details page, Customers list New button + Details links, 1 strict-phone Api test, WC2 status in 6 docs. Live curl smoke on dev Api/Web (own ports 5036/5273, stopped and cleaned after). Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/wc2-customer-forms-20261202-093603/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (Temurin `JAVA_HOME`) → 0 warnings, 0 errors (re-run after fixes) |
| Lint | N/A | `grep -in "format\|lint" .github/workflows/ci.yml` → no format/lint step |
| Test | PASS | 1,897 tests, 0 failed (Domain 116, Application 573, Web 330 incl. 15 `CustomerFormTests`, Mobile 466, Api 412 incl. strict-phone) |
| Perf | N/A | Classification B (read pages: ≤4 cached/parallel Api calls; no harness). Sequential-call finding fixed in-slice (below) |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | `FailWrite` orders Unreachable → read-only code → stale → field errors; Edit sends consent only on change (or tick-on when the saved choice couldn't load); Tailor notes preserved via fresh read, write still `BaseModifiedUtc`-guarded; live Edit POST (rename + tick) redirected and stored `optedIn:true, source:"staff"` (Api consent GET) |
| 2 Edge cases | PASS | — | Opt-in without an email is stored by design (`CustomerEmailDtos`: "opt-in is stored but nothing can send yet") → Details shows "No email on file, so nothing can be sent." (live-verified); duplicate check is best-effort and never blocks; phone format re-checked only when the number changed (phone parity) |
| 3 Security | PASS | F2 fixed | Both consent PUTs are `RequireManagerOrOwner` (`CustomerEmailController`, `WhatsAppController.cs:59-61`) while the GETs are `RequireStaff`; forms now hide and skip the ticks for Tailors (`CustomerFormModel.CanConsents`). Notes never render for Tailors (`_CustomerForm` gates on `CanNotes`); Razor encoding throughout; antiforgery proven by live POSTs |
| 4 Senior dev / test integrity | PASS | F1 fixed | Edit/Details GETs ran independent Api calls sequentially (web skill: independent calls run with `Task.WhenAll`) — now parallel after the customer load. Page-model tests set properties directly (no binder); mitigated by live curl POSTs through antiforgery + model binding for both New (create, duplicate, save-anyway, flash) and Edit |
| 5 UI/UX | PASS | (F2) | Labels/`aria-describedby`/`invalid-feedback` mirror the shipped Expenses form; duplicate copy is the plan's exact "{Name} already has this number." + Open/Save anyway; "Phones show this after their next sync." under Save; Details uses `nb-dl` bare dt/dd per `site.css:595` |

### Findings
- **Fixed F1 (P2, perf)** — `Edit.cshtml.cs` / `Details.cshtml.cs`: consent + gate/status calls now start together (`Task.WhenAll`) after the customer load instead of awaiting one by one. Web tests still green; Edit GET re-verified live.
- **Fixed F2 (P2, role honesty)** — `CustomerFormModel.cs` (`CanConsents`), `_CustomerForm.cshtml`, `New.cshtml.cs`, `Edit.cshtml.cs`: consent ticks were shown to Tailors although both consent endpoints refuse them (a guaranteed "couldn't be recorded" flash). Ticks now render only for Owner/Manager and POSTs skip consent writes for Tailors. New test `New_post_tailor_never_sends_consent_choices`.

### Teardown
Smoke servers (Api 5036, Web 5273) started and killed by this run; smoke customers deleted via the Api (204 ×3); `/tmp/wc2-*` removed. `git status --porcelain` after commits: clean.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. WC2 slice committed with the fixes (authorized by the Ralph prompt); this log committed separately. Not pushed. Next in the web track: WC3 (new order; role-parity check first).

## Ralph Balanced re-verify — unpushed range (2 commits) — 2 Dec 2026
Range `origin/PlanNameCatalogue..HEAD` = `1da80c6` (WC2) + `019ac34` (review record), both fully reviewed and gated earlier in this session (record above, incl. the live curl smoke and the two in-run fixes F1/F2). Discovery carried forward unchanged. Committed-tree checks via `git show`: `CanConsents` gate, `Task.WhenAll` parallel loads, 23-file slice scope; log commit touches only `REVIEW_LOG.md`. Build (0/0) and full suite (1,897) ran on this identical code tree earlier in the session (only `REVIEW_LOG.md` changed after); affected projects re-run now on the committed tree: Web.Tests 330/330 and `CustomerEndpointTests` 6/6 PASS. No new or repeated findings; no open P0/P1. Teardown: no temp files created; tree clean.
**Status: COMPLETE.**

## Ralph Balanced — WC3 new order slice — 2 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): 13 modified files + 4 new (`Orders/New.cshtml(.cs)`, `wwwroot/js/order-lines.js`, `NewOrderTests.cs`) on branch `PlanNameCatalogue`. Slice: `/Orders/New` desk form (customer pick/inline create with duplicate warning, garment rows with measurement-profile pick, dates/assignee/notes, live summary, Owner/Manager deposit with on-page same-id retry), `order-lines.js` progressive enhancement, `.nb-order-*` CSS, `ListCustomerMeasurementsAsync`, New-order entry points, role parity recorded in web-plan §11, 13 form tests + render route. Live curl J8b steps 1–4 on dev Api/Web (own ports, stopped and cleaned after). Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/wc3-new-order-20261202-095854/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (Temurin `JAVA_HOME`) → 0 warnings, 0 errors |
| Lint | N/A | `grep -in "format\|lint" .github/workflows/ci.yml` → no format/lint step |
| Test | PASS | 1,911 tests, 0 failed (Domain 116, Application 573, Web 344 incl. 13 `NewOrderTests`, Mobile 466, Api 412) |
| Perf | N/A | Classification B (form page loads: two parallel waves of Api calls + cached licence status; no harness). One P3 recorded below |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Deposit-over-total check runs only when the lines are valid (`lines is not null`), so a bad row can't skew the total; inline-customer 401 propagates as a login redirect (tuple result from `ResolveCustomerAsync`); deposit retry reuses the same id (test asserts both attempts carry `dep-1`); refresh replay live-verified: identical re-POST → still 1 order, 1 payment |
| 2 Edge cases | PASS | — | Forged zero-row post → "Add at least one garment" (`ValidateLines` built==0 branch); blank rows dropped; quantity defaults to 1 like the phone; due/fitting dates optional (service + phone toggle parity) |
| 3 Security | PASS | — | Assignee validated server-side (`IsActiveMemberAsync`); measurement profiles scoped to the customer in `OrderService.CreateAsync` (`m.CustomerId == request.CustomerId`); Tailor-posted deposit ignored (test `Post_tailor_deposit_is_ignored_even_when_posted`) and the Api would refuse it anyway; customer-failure mapping keyed on the real code `CUSTOMER_NOT_FOUND` (`RecordErrorMessages.cs:8`); Razor encoding; `order-lines.js` uses `textContent` only |
| 4 Senior dev / test integrity | PASS | F1 recorded (P3) | Page-model tests bypass the binder; mitigated by the live curl run through antiforgery + real list binding (`Lines[0].*`), handlers and the deposit flow. `order-lines.js` itself is [UNVERIFIED] by automation (no browser harness) — enhancement-only, the server path is fully proven; J8b's browser pass is WC7's job |
| 5 UI/UX | PASS | — | Plan layout shipped (`.nb-order-grid` ≥1024px two columns + sticky summary, sticky save bar below), exact over-deposit copy from §5A.3, deposit section Owner/Manager only, "Phones show this after their next sync." under Save |

### Findings
- **Recorded F1 (P3, no action per autonomy rules)** — `Orders/New.cshtml.cs PrepareAsync`: staff/customers load in one `Task.WhenAll` wave, then customer/measurements in a second wave, though all four depend only on the posted ids. One extra round trip on a form page; restructure only if the form ever feels slow.

### Teardown
Smoke servers (Api 5036, Web 5273) started and killed by this run; smoke order cancelled via the Api (one named WC3 customer + cancelled order remain in dev data, as with J8); `/tmp/wc3-*` removed. `git status --porcelain` after commits: clean.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. WC3 slice committed (authorized by the Ralph prompt); this log committed separately. Not pushed. J8b steps 5+ (record payment, receipt, void, phone sync view) complete with WC4–WC6; the formal J8b browser journey runs at WC7. Next: WC4 (record payment + receipts).

## Ralph Balanced — WC4 record payment + receipts slice — 2 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): 19 modified files + 4 new (`Payments/Record.cshtml(.cs)`, `RecordPaymentTests.cs`, `PaymentReceiptPdfApiTests.cs`) on branch `PlanNameCatalogue` (HEAD `9d89b87`). Slice: `/Payments/Record?orderId=` form (balance prefilled, method/date/note, client-id replay-safe, read-only + Tailor gates, success state with WhatsApp receipt text + Workshop+ PDF download), `GET api/payments/{id}/receipt.pdf` (`PaymentService.ReceiptPdfAsync`, `PdfReceipts` entitlement, audit-logged), entry buttons on order details / owed rows / customer page, `RecordError.PdfReceiptsNotAllowed` + copy, 17 new tests. Live curl smoke on dev Api 5036/Web 5273 (own processes, stopped and cleaned after): form POST → 302 success, payment id == client id, PDF 200 `%PDF`, identical replay → still 1 payment. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/wc4-record-payment-202612021130/` (one miss, recorded below).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (Temurin `JAVA_HOME`), output to `/tmp/ralph-build.log` → exit 0, 0 warnings, 0 errors (first attempt FAILED — see F1; re-run after fix PASS) |
| Lint | N/A | `.github/workflows/ci.yml` defines build+test only; shellcheck covers `scripts/*.sh`, none touched |
| Test | PASS | `dotnet test NeedleBase.sln -c Release` → exit 0; 1,930 tests, 0 failed (Domain 116, Application 573, Web 359 incl. 13 `RecordPaymentTests` + 2 render rows, Mobile 466, Api 416 incl. 4 receipt tests) |
| Perf | N/A | Classification C: on-demand A5 render via the shared `ReceiptPdf` (same cost as the phone/email paths); record page makes 3 parallel Api calls + cached subscription status. No hot path, no harness needed |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Null-context guard after `LoadContextAsync` (`Record.cshtml.cs:122-127`, POST twin at 157); date-backstop alignment web §5A.3 vs service (`PaymentService.cs:158`); double-click race serialized server-side (`LockForPaymentAsync` + idempotent replay; live replay → 1 payment) |
| 2 Edge cases | PASS | — | Balance ≤ 0 hides the form (`Record.cshtml.cs:180`); `1,000.50` / `GH₵ 50` parse via shared `EditModel.ParseMoney`; voided-payment receipt prints VOIDED (Api test); receipt owed-balance text uses non-voided paid sum |
| 3 Security | PASS | — | Endpoint role gate (`PaymentRules.CanManage` in `ReceiptPdfAsync`) + plan gate + tenant filter (Api tests: Tailor 403 `PAYMENT_FORBIDDEN`, Starter 403 `PDF_RECEIPTS_NOT_ALLOWED`, other-shop 404); receipt handler `Forbid()` for non-money roles and `Uri.EscapeDataString(paymentId)`; WhatsApp text escaped (`WhatsAppLinks.cs:64`); Razor encoding throughout; `git diff` secrets scan clean |
| 4 Senior dev / test integrity | PASS | F1 fixed (P2) | `IPlanAccess` registered scoped (`Infrastructure/DependencyInjection.cs:41`), no direct `new PaymentService(` anywhere (grep); `RecordError` member appended at enum end, no numeric persistence in sync (grep); email acceptance rests on `CustomerEmailChannelTests`, whose `RecordAsync` posts to the same REST endpoint the web uses (opted-in receives receipt email; not-opted-in receives none) |
| 5 UI/UX | PASS | — | Plan-§5A.2 success state + actions; exact §5A.3 copy at `Record.cshtml.cs:194,205`; entry buttons follow role/balance/read-only (test `OrderDetails_RecordButton_FollowsBalanceAndReadOnly`); owed rows gained an Actions column in the existing `.nb-owed-row__orders-list` table (same responsive pattern); labels + `role="alert"`/`role="status"` consistent with shipped forms |

### Findings
- **Fixed F1 (P2)** — `tests/NeedleBase.Web.Tests/RecordPaymentTests.cs:79`: `null` passed for the non-nullable `ApiProblem.Errors`, a CS8625 that only `-warnaserror` catches; plain `dotnet test` compiled it silently, and the slice's first "clean build" result was masked by a `| tail` pipe (exit code of `tail`, summary unseen). Fixed with an empty dictionary (the `CustomerFormTests` pattern) and re-ran the clean build unmasked (`set -o pipefail`, log to file) → 0/0. Lesson recorded: verify gate output, not pipe exit codes.
- **Recorded F2 (P3, no action)** — `ApiProblems.ForPayment` titles every refusal "Couldn't save the payment", including the receipt download 403; the `code` and `detail` are correct and the web shows the detail. Pre-existing convention on that mapper (also covers GET 404s); revisit only if a second non-save caller appears.
- **Recorded F3 (P3, no action, by design)** — the web receipt text omits the shop phone (the website has no business-phone source; comment at `Record.cshtml.cs` WhatsAppHref); the phone and the email receipts include it. The customer-page "Record payment" lands on the customer's owing orders rather than a bare form, because a customer can owe on several orders; the C2 customer page may deepen this.

### Process note
`needlebase-api/SKILL.md` was edited (one appended clause noting the new endpoint) without a prior backup — the only backup miss this slice; the file was otherwise clean in git, so the change is fully visible in the diff.

### Teardown
Smoke servers (started by the slice work on Api 5036 / Web 5273) were killed and their ports verified closed; smoke payment voided via the Api and the order cancelled (one named "WC4 Smoke Efua" customer + cancelled order remain in dev data, as with WC3); no `.cursor/ralph/` sentinels exist; `/tmp/wc4-*` and `/tmp/ralph-*.log` are outside the repo. `git status --porcelain` after commits: only the intended commits ahead of origin.

### Status
**COMPLETE WITH NOTES** — all mandatory gates PASS; F1 fixed in-slice; F2/F3 are recorded P3s. WC4 slice committed (authorized by the Ralph prompt); this log committed separately. Not pushed. Next: WC5 (void payment + cancel order).

## Ralph Balanced — re-verify of unpushed WC4 commits — 2 Dec 2026
Iteration 1 (re-run). Snapshot: branch `PlanNameCatalogue`; unpushed range `origin/PlanNameCatalogue..HEAD` = `7fe03bb` (WC4 slice, 23 files) + `d8a1583` (review record); `git diff 9d89b87..HEAD --stat` = 24 files, 1,106 insertions; working tree clean before and after. Commit authorization: granted by the Ralph prompt. No new files created by this run.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (`set -o pipefail`, log `/tmp/ralph-reverify-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | `.github/workflows/ci.yml` defines build+test only; shellcheck covers `scripts/*.sh`, none touched |
| Test | PASS (flake documented) | Full-solution run: 1,929/1,930 — the only failure was `EmailQueueTests.FailingMessage_DoesNotHoldUpTheNext_AndIsRetriedThenDropped` (`ReviewFixesTests.cs:111`, asserts a 250 ms send budget; "good mail took 784 ms" under full-solution load after the long clean build). It is pre-existing and **not in this diff** (`git diff --name-only` count 0). Standalone: the test passes 3/3 and the full Api suite passes 416/416 (also 416/416 twice during the slice review) |
| Perf | N/A | Classification C (unchanged): on-demand A5 PDF render; 3 parallel page calls |

### Pass ledger (re-read of committed blobs)
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs/control flow | PASS | Committed `Record.cshtml.cs` POST flow re-read from `7fe03bb` (null-context guard, read-only → cancelled → balance order, over-balance copy at `Record.cshtml.cs:194`); `ReceiptPdfAsync` role gate first (`PaymentService.cs:246`); F1 fix verified inside the committed blob (`RecordPaymentTests.cs:79` now passes an empty dictionary) |
| 2 Edge cases | PASS | No change from the slice review; nothing new surfaced re-reading the committed hunks |
| 3 Security | PASS | Endpoint gates and other-shop 404 are covered by the committed Api tests (4/4 in suite); no secrets in `9d89b87..HEAD` (diff scan) |
| 4 Senior dev | PASS | Commit contains exactly the 23 slice files (name list checked); no sentinel or scratch files; no lingering dev servers from the smoke (ports 5036/5273 verified closed) |
| 5 UI/UX | PASS | Unchanged from slice review; render coverage for `/Payments/Record` (with and without `orderId`) passes in `RenderTests` |

### Findings
- **Open (out-of-slice, pre-existing):** the `EmailQueueTests` 250 ms timing assertion flakes under full-solution parallel load on this machine. It fails intermittently only in that loaded context and passes in isolation and in standalone suite runs. Not touched here (G5: stay in slice; the WC4 diff doesn't include it). If it keeps biting, a future run should either raise the budget or mark the test load-tolerant — owner's call.

### Teardown
No temp files or processes created by this run (logs at `/tmp/ralph-reverify-*.log` live outside the repo). `git status --porcelain` after this commit: clean.

### Status
**COMPLETE WITH NOTES** — build PASS; tests PASS with one documented out-of-slice timing flake; no new in-slice findings; the committed WC4 slice stands as reviewed. This re-verify record committed separately. Not pushed. Next: WC5 (void payment + cancel order).

## Ralph Balanced — WC5 void payment + cancel order slice — 2 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): 10 modified files + 3 new (`Payments/Void.cshtml(.cs)`, `VoidCancelTests.cs`) on branch `PlanNameCatalogue` (HEAD `efc612a`). Slice (Web-only): `/Payments/Void?paymentId=&orderId=` confirm page (plan copy verbatim, optional reason — phone parity, `BaseModifiedUtc` stale guard, cross-page flash to order details), "Void payment" links on order details (`CanVoidPayments`) and the Payments list (Actions column; stale "in the app" copies updated), Cancel order as a tick-confirm card on order details (`OnPostCancelAsync`) with `Cancelled` removed from the status picker, 13 new tests (11 `VoidCancelTests` + 2 render rows). Live curl smoke on dev Api 5036/Web 5273 (own processes, stopped, ports verified closed): void → struck "Voided: Smoke test void", paid back to 0; second void flash "Payment of GH₵ 100.00 voided." (first flash check initially missed because the smoke POST didn't save the cookie jar — re-verified with `-c`, harness artifact only); unticked cancel refused, ticked cancel → "Order #… cancelled." + Api status Cancelled. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/wc5-void-cancel-*/` (9 files).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (`set -o pipefail`, log `/tmp/ralph-wc5-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | `.github/workflows/ci.yml` defines build+test only; shellcheck covers `scripts/*.sh`, none touched |
| Test | PASS | `dotnet test NeedleBase.sln -c Release` → exit 0; 1,943 tests, 0 failed (Domain 116, Application 573, Web 372, Mobile 466, Api 416 — the Api suite passed in the combined run this time) |
| Perf | N/A | Classification C: form pages reusing the shipped parallel-load pattern (3 calls + cached status); no hot path |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Null guards after every `LoadContextAsync`; void POST re-checks `Payment.IsVoided` before calling (double submit redirects, Api replays anyway); cancel handler clears `ModelState` so the status form's `[Required] NewStatus` can't block it (same trick as `OnPostAssignAsync`); success path loads the order for the flash ref, then PRG |
| 2 Edge cases | PASS | — | Payment id from another order reads "wasn't found on this order" (lookup scoped to the order's list); stale cancel → reload → "This order is cancelled." when it already landed (test `Cancel_DoubleSubmit_SaysAlreadyCancelled`); reason trimmed, blank → null (test) |
| 3 Security | PASS | — | OM gate on the page + Api service gate + tenant-filtered void; client escapes the id (`NeedleBaseApi.cs:105` — `api/payments/{Uri.EscapeDataString(paymentId)}/void`); void reason echoed on details is Razor-encoded; antiforgery proven live; correction email keeps the reason private (existing Api test) |
| 4 Senior dev / test integrity | PASS | — | No server changes, so no API-compat or migration surface; phone struck-through acceptance rests on untouched sync/void rendering with Mobile tests green; stale comments fixed in-slice (`Payments/Index.cshtml.cs`, list copies); the no-tick assertion keys on the exact `"status"` capture, which only `UpdateOrderStatusAsync` enqueues (`TestSupport.cs`) |
| 5 UI/UX | PASS | — | Plan §5A.2/§5A.3 copy verbatim on both confirms ("Void this payment of GH₵ X?…", "Cancel order #…?"); danger buttons use `nb-btn-danger` + `data-nb-once-submit` like expense void; voided rows strike via `.nb-voided` on both web lists; Actions column has a visually-hidden header |

### Findings
- No P0/P1/P2. 
- **Dismissed D1 (P4)** — `Void.cshtml.cs:136`: the POST failure branch reloads context and discards a possible 401 redirect from that reload. The void call itself already distinguishes 401 earlier in the handler, so only a session expiring mid-request could hit it, and the next navigation bounces to login. The reload is a deliberate improvement over Record's keep-stale-context (fresh `BaseModified` for the retry).
- **Recorded D2 (P4)** — the void confirm page has no "I understand" tick while Cancel and expense-void do. Deliberate: the dedicated page is itself the confirmation step (matching the phone's prompt, which also has no tick); the inline confirms need the tick because they sit on busy pages. Revisit only if user testing shows accidental voids.

### Teardown
Smoke servers started by the slice work (Api 5036, Web 5273) were killed and ports verified closed; smoke order cancelled via its own flow, its payments voided (one named "WC5 Smoke Efua" customer + cancelled order remain in dev data, as with WC3/WC4); no `.cursor/ralph/` sentinels exist; `/tmp/wc5-*` and `/tmp/ralph-wc5-*.log` live outside the repo. `git status --porcelain` after commits: clean.

### Status
**COMPLETE WITH NOTES** — all mandatory gates PASS, no open P0/P1 (two P4 notes). WC5 slice committed (authorized by the Ralph prompt); this log committed separately. Not pushed. Next: WC6 (sync and conflict hardening).

## Ralph Balanced — WC6 sync and conflict hardening slice — 2 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): 9 modified files + 1 new (`tests/NeedleBase.Api.Tests/WebCreatedPullTests.cs`) on branch `PlanNameCatalogue` (HEAD `65c56c5`). Slice: void page STALE → friendly conflict copy (the audited gap; customer/order/details surfaces already had it), `WebCreatedPullTests` (REST-created customer/order/payment arrive on a sync pull; web void/cancel on the next pull; web delete as tombstone; in the `SyncEpoch` collection with the 503 wait-out), over-payment display tests, WC6 perf measurement, skills/plan docs updated in-slice. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/wc6-hardening-*/` (9 files).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (`set -o pipefail`, log `/tmp/ralph-wc6-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | `.github/workflows/ci.yml` defines build+test only; shellcheck covers `scripts/*.sh`, none touched |
| Test | PASS | `dotnet test NeedleBase.sln -c Release` → exit 0; 1,948 tests, 0 failed (116/573/374/466/419 — the Api suite passed in the combined run this time) |
| Perf | PASS | Plan budget: form posts < 500 ms p95. Measured in-slice on the dev stack (Release, local Postgres, warmed, n=20/post; n=10 through the Web): customers 19.7 ms, orders 25.0 ms, record payment 39.5 ms, void 27.9 ms, cancel 21.2 ms, Web record post 34.5 ms p95. The review diff (one copy mapping + tests + docs) touches no timing-relevant code (`git diff --stat`) |

### Pass ledger
| Pass | State | Findings | Dismissals (evidence) |
|---|---|---|---|
| 1 Bugs/control flow | PASS | — | Void branch is a pure copy ternary on `result.Code == StaleUpdate.Code` (diff verified); pull harness merges pages with `HasMore`/Limit 200 and reconstructs only the asserted phases; second pull starts from the first pull's saved final cursor |
| 2 Edge cases | PASS | — | Fresh shop per pull test (tenant isolation by id-keyed asserts); tombstone test deletes an orderless customer (the only deletable kind) and asserts `SyncEntityType.Customer`; overpaid test drives `BalanceDisplay` from the real DTO (paid 150 > total 100) |
| 3 Security | PASS | — | No new production surface; the only product-code change is a message string. Diff secrets scan: only the suite's fictional test credentials (`Passw0rd!` on throwaway registrations, the standing convention) |
| 4 Senior dev / docs accuracy | PASS | — | Skills-doc claims verified line by line: perf figures in `web-plan.md` match the measured output verbatim; needlebase-web's "p95 ≤ 40 ms" = worst measured 39.5 ms; mobile-sync's new section names the real file, which carries `[Collection(SyncEpochCollection.Name)]` (`WebCreatedPullTests.cs:20`) and the named `email: email` fix (`:155`); "every edit surface" holds — expenses assert `ExpenseDetails.StaleMessage` (`ExpensesPageTests.cs:270`) |
| 5 UI/UX | PASS | — | The one user-visible change is copy: "This payment was changed on another device. The page now shows the latest version — check it, then try again if you still need to." — the plan's conflict wording family, accurate because the handler reloads before showing it |

### Findings
- No P0/P1/P2.
- **Recorded F1 (P3, test-design note)** — the pull tests first failed on a null email: the test had passed the address into `CreateCustomerRequest`'s `notes` positional slot. Fixed with the named argument and the test now guards the email's arrival on pull. Worth remembering: that ctor's positional order (name, phone, notes, photoRef, id, email) is a trap — the web client sets properties, so only hand-written test calls are exposed.
- **Open (carried, out-of-slice)** — the `EmailQueueTests` 250 ms timing flake under full-solution load: this run it passed in the combined suite; it remains load-sensitive in principle. Still the owner's call, untouched.

### Teardown
Perf-run servers (started for the slice measurement on Api 5036/Web 5273) were killed and ports verified closed; perf data cleaned (payments voided, orders cancelled, orderless customers deleted — two "WC6 Perf" owner customers with cancelled orders remain in dev data, clearly named); `/tmp/wc6-*` and `/tmp/ralph-wc6-*.log` live outside the repo; no `.cursor/ralph/` sentinels exist. `git status --porcelain` after commits: clean.

### Status
**COMPLETE WITH NOTES** — all mandatory gates PASS incl. the perf budget; no open P0/P1. WC6 slice committed (authorized by the Ralph prompt); this log committed separately. Not pushed. Remaining in the group: WC7 (docs + J8b browser journey), which closes Create on the web.

## Ralph Balanced — re-verify of unpushed WC6 commits — 2 Dec 2026
Iteration 1 (re-run). Snapshot: branch `PlanNameCatalogue`; unpushed range `origin/PlanNameCatalogue..HEAD` = `34bb677` (WC6 slice, 10 files) + `166eda9` (review record) only — origin already holds everything through WC5. Working tree clean before and after. Commit authorization: granted by the Ralph prompt. No new files created by this run.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (`set -o pipefail`, log `/tmp/ralph-wc6re-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | `.github/workflows/ci.yml` defines build+test only; shellcheck covers `scripts/*.sh`, none touched |
| Test | PASS | `dotnet test NeedleBase.sln -c Release` → exit 0; 1,948 tests, 0 failed (116/573/374/466/419; Api suite green in the combined run, no flake this time) |
| Perf | PASS (carried) | Plan budget < 500 ms p95 measured in the WC6 slice run (worst 39.5 ms); the re-verified diff contains no timing-relevant code (one copy mapping + tests + docs) |

### Pass ledger (re-read of committed blobs)
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs/control flow | PASS | Committed `Void.cshtml.cs:140` carries the STALE → friendly-copy ternary exactly as reviewed; pull harness unchanged in `34bb677` |
| 2 Edge cases | PASS | Nothing new; slice-review dismissals stand |
| 3 Security | PASS | Slice commit contains exactly the 10 expected files; review commit touches only `REVIEW_LOG.md`; no secrets beyond the suite's fictional test credentials |
| 4 Senior dev | PASS | Perf servers from the slice measurement are gone (ports 5036/5273 verified closed); skills-doc claims re-checked against the committed test file (`[Collection(SyncEpochCollection.Name)]` at `WebCreatedPullTests.cs:20`, named `email: email` at `:155`) |
| 5 UI/UX | PASS | Single copy string, verified in the committed blob; consistent with the plan's conflict wording |

### Findings
- None new. Carried open item (out-of-slice): the `EmailQueueTests` 250 ms timing assertion remains load-sensitive in principle (green in this combined run and in standalone runs). Owner's call, untouched.

### Teardown
No temp files or processes created by this run (logs at `/tmp/ralph-wc6re-*.log`, outside the repo). `git status --porcelain` after this commit: clean.

### Status
**COMPLETE** — build/test/perf all PASS, no findings. This re-verify record committed separately. Not pushed. Remaining in the group: WC7 (docs + J8b browser journey), which closes Create on the web.

## Ralph Balanced — WC7 slice (docs + journey J8b; three browser-only form fixes) — 2 Dec 2026
Iteration 1. Snapshot: branch `PlanNameCatalogue`, HEAD `bc4a3ef`; working tree = WC7 slice, 10 files (+110/−16): `src/NeedleBase.Web/Pages/Orders/New.cshtml` (form `asp-page`), `New.cshtml.cs` (`ModelState.Remove` in `OnPostModeAsync`), `tests/NeedleBase.Web.Tests/RenderTests.cs` (+80: form-token invariant theory, mode-switch POST test, New-order form test), 7 skill/plan docs. Commit authorization: granted by the Ralph prompt. Slice acceptance (journey J8b) had already run in-slice; this run re-ran it for first-hand runtime evidence.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (`set -o pipefail`, log `/tmp/ralph-wc7-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | `.github/workflows/ci.yml` defines build+test only; shellcheck covers `scripts/*.sh` — `git diff --name-only` contains 0 script files |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` (log `/tmp/ralph-wc7-tests.log`) → exit 0; 1,958 tests, 0 failed (116/573/384/466/419; Web 374→384 = the 10 new cases; no EmailQueue flake this run) |
| Perf | N/A (class C) | Production diff is one form attribute + one `ModelState.Remove` + comments — no hot path, API, or render-volume change; no measurement warranted |

### Pass ledger
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs/control flow | PASS | Served HTML verified in-slice: `<form … id="order-form" action="/Orders/New">` with the token inside; handler buttons keep `formaction`. `ModelState.Remove(nameof(CustomerMode))` targets the property at `New.cshtml.cs:39`; other handlers on the page (Find/AddLine/RemoveLine) don't mutate a scalar that `asp-for` re-renders (line inputs use explicit `name=`/`value=`) |
| 2 Edge cases | PASS | Token-theory scanner asserts per-form (slice ends at first `</form>`); FakeApi-state weakness on the Void case recorded as F2. No-JS AddLine/Mode posts still land on pinned actions |
| 3 Security | PASS | `git diff | grep -i "devpass\|secret…"` → empty; the fix strengthens CSRF (the form was previously unsubmittable, not unprotected-but-accepted); no contract/auth changes; docs carry no credentials |
| 4 Senior dev | PASS (class C) | No API/DTO/migration changes. Test integrity: shipped tests are deterministic; the only flakiness found was in the /tmp journey harness (F1). Doc citations re-verified against source (`CustomerEmailChannelTests.cs:27`, `ExpensesApiTests.cs:311`, global `SubscriptionWriteGuard` at `ApiApplication.cs:39`) |
| 5 UI/UX | PASS | No visual or semantic markup change (action attribute + hidden token); J8b re-run exercised the real interactions incl. 360 px (no overflow) and exact plan copy |

### Findings
- **Fixed (in-slice, re-verified here):** (1) `/Orders/New` POST form rendered without an antiforgery token → browser submit 400; fixed by `asp-page="/Orders/New"` (`New.cshtml:22`). (2) Action-less form posted Save to the `?handler=Mode` URL left by mode/find posts → same fix. (3) Customer-mode switch didn't stick (ModelState attempted-value echo in the hidden field); fixed `New.cshtml.cs:125` (`ModelState.Remove`). Regression tests: `RenderTests.cs` (token invariant ×8 pages, end-to-end mode POST, form action/token). Runtime re-verification: J8b in headless Chrome vs local Api+Web — first re-run 23/24 with the one failure proven to be harness-side (F1), second re-run **24/24** (log `/tmp/ralph-wc7-j8b2.log`).
- **F1 (P3, harness only — fixed in /tmp, not shipped):** `j8b.py` matched the pulled customer by first name; repeat runs against accumulated dev data picked a stale "Abena Owusu". Proven app-correct via API (this run's Abena `+233244888021` present and linked to this run's order), script now matches the run-unique phone.
- **F2 (P3, recorded):** the token theory's `/Payments/Void?paymentId=p1&orderId=o1` case asserts only the shell form under FakeApi defaults (the void form needs a pairable payment); the real Void form is covered by the live Chrome runs. Future strengthening: seed the FakeApi payment for that case.
- **F3 (P4, recorded):** `needlebase-plans/SKILL.md` web-extras header still opens "not started" (pre-existing; the Progress sentence in the same paragraph carries current status).
- **Dismissed:** plans-skill header rewrite (F3, historical framing); `action="@Url.Page(...)"` alternative (superseded in-slice by `asp-page`, which also restores token injection).

### Teardown
Dev Api/Web started by this run were killed; ports 5036/5273/9223 verified closed. Journey scripts/profiles/logs live in `/tmp` only; no repo artifacts created. Backups: `~/.cache/needlebase-ci/backups/wc7-j8b-*/`, `wc7-docs2-*/`. `git status --porcelain` before commit: exactly the 10 slice files.

### Status
**COMPLETE** — all mandatory gates PASS, no open P0/P1. WC7 committed (authorized by the Ralph prompt); this log committed separately. Not pushed. Create on the web (WC1–WC7) is complete; the next plan groups (Orders filters/bulk/morning view → Reports → Production → Customers → Staff → Expenses extras) and order photos (7c) start only when the user asks.

## Ralph Balanced — re-verify of unpushed WC7 commits — 3 Dec 2026
Iteration 1 (re-run). Snapshot: branch `PlanNameCatalogue`; unpushed range `origin/PlanNameCatalogue..HEAD` = `1203e83` (WC7 slice, 10 files) + `f95bf54` (review record) only. Working tree clean before. Commit authorization: granted by the Ralph prompt. Performance classification: C (one form attribute + one `ModelState.Remove` + tests/docs; no hot path).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (log `/tmp/ralph-wc7re-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | `.github/workflows/ci.yml` defines build+test only; shellcheck covers `scripts/*.sh`, none touched by the slice |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` (log `/tmp/ralph-wc7re-tests.log`) → exit 0; 1,958 tests, 0 failed (116/573/384/466/419); Web suite re-run after the doc fix: 384/384 |
| Perf | N/A (class C) | Production diff is one form attribute + one `ModelState.Remove` — no API, query or render-volume change; no measurement warranted |

### Pass ledger
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs/control flow | PASS | `New.cshtml:22` `asp-page="/Orders/New"` pins action + token injection; `New.cshtml.cs:125` `ModelState.Remove(nameof(CustomerMode))` (property at `:39`); Find/AddLine/RemoveLine (`:132-153`) mutate no bound scalar re-rendered by `asp-for` |
| 2 Edge cases | PASS | Mode ternary defaults unknown `mode` values to `pick`; token theory guards unclosed forms per page (`RenderTests.cs:160-162`) |
| 3 Security | PASS | Diff secrets scan empty beyond `__RequestVerificationToken`; the fix strengthens CSRF (form was unsubmittable, not unprotected-but-accepted); no contract/auth changes |
| 4 Senior dev | PASS after F1 fix | No API/DTO/migration changes; 1,958 tests green; F1 below |
| 5 UI/UX | PASS | No visual/semantic markup change (action attribute + hidden token); existing labels/ARIA untouched; live J8b browser run carried from the slice run (24/24), not re-run here |

### Findings
- **Fixed F1 (P2, High):** `.cursor/skills/needlebase-web/SKILL.md:102` still read "Create on the web WC1–WC6 built … WC7 … still planned" and "Who owes me OW1–OW4 built", contradicting the Create-forms section the WC7 commit itself added (`:63`, WC1–WC7 built) and the same paragraph's OW1–OW7-complete clause. Fixed in `4c375fc` (WC1–WC7 / OW1–OW7 built).
- **Carried F2 (P3, recorded):** the token theory's `/Payments/Void` case asserts only the shell form under FakeApi defaults; the real Void form is covered by the live Chrome runs. Untouched.
- **Carried F3 (P4, dismissed):** `needlebase-plans/SKILL.md` web-extras header still opens "not started" (historical plan framing; the Progress sentence in the same paragraph carries current status). Untouched per the prior run's dismissal.
- No P0/P1.

### Teardown
This run started the `needlebase-postgres-1` container for the Api tests (port 5435 was closed before) and stopped it again afterwards. Logs live in `/tmp/ralph-wc7re-*.log` (outside the repo); backups in `~/.cache/needlebase-ci/backups/ralph-wc7re-20261203192403/`. No `.cursor/ralph/` sentinels created. `git status --porcelain` after commits: clean.

### Status
**COMPLETE WITH NOTES** — all mandatory gates PASS, no open P0/P1; notes are the carried P3/P4 above and J8b carried (not re-run in Chrome this run; the mode-switch POST is covered end-to-end by `RenderTests.Posting_the_mode_switch_sticks_and_stays_submittable`). Fix committed (`4c375fc`, authorized by the Ralph prompt); this log committed separately. Not pushed.

## Ralph Balanced — O1 slice (orders API filters) — 3 Dec 2026
Iteration 1. Snapshot: branch `PlanNameCatalogue`, HEAD `e80f497`; working tree = O1 slice, 7 modified + 1 untracked (later 8 committed): `OrdersController.cs`, `IOrderService.cs`, `OrderDtos.cs` (`OrderListQuery`, sorts), `OrderService.cs`, `OrderEndpointTests.cs` (factory field), new `OrderListFilterTests.cs` (14 tests), `needlebase-api/SKILL.md` + `web-plan.md` status updates. Commit authorization: granted by the Ralph prompt. Performance classification: B (potentially affecting — list endpoint; `hasBalance` adds one correlated subquery in the same SQL statement, results stay paginated; no timing/query-count harness covers this endpoint — the WC6 500 ms budget was for form posts — so measurement is limited to structure + live Postgres tests).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (log `/tmp/ralph-o1-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | CI defines build+test + shellcheck on `scripts/*.sh`; `git diff --name-only` contains 0 script files |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` (log `/tmp/ralph-o1-tests.log`) → exit 0; 1,972 tests, 0 failed (116/573/384/466/433; Api 419→433 = the 14 new cases; no sync flake this run) |
| Perf | N/A (class B, no harness) | See classification above; Count + one paged query as before, no N+1 introduced |

### Pass ledger
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs/control flow | PASS | Re-read of the committed diff: status split (`OrderService.cs`) handles `open` alone, comma lists, blanks; sort switch is null/blank-safe and falls back to newest; `CreatedTo.AddDays(1)` cannot overflow (FilterDates caps at 2100); EF null-due comparisons exclude undated orders |
| 2 Edge cases | PASS | Single-sided ranges, zero totals, tie-breaks by Created+Id; 14 new tests cover due/created/total/overdue windows, hasBalance=false unfiltered, created-tomorrow empty |
| 3 Security | PASS | Diff secrets scan empty; all filters are EF-parameterised (`statuses.Contains` → IN list); cross-shop isolation under filters proven by `OrderList_Filters_StayInTheCallersShop`; `hasBalance` exposes no paid amount and is ignored for Tailors (plan rule) |
| 4 Senior dev | PASS (class B, limited) | Back-compat: old `ListAsync` overloads delegate to the query overload, response shape unchanged, no migration/DTO break; docs in `web-plan.md`/`needlebase-api` updated in the same slice |
| 5 UI/UX | N/A | No Web/Mobile UI file in the diff (file list above) |

### Findings
- No P0/P1/P2. Nothing fixed in this review run — the slice was implemented in the preceding session and re-verified here.
- **Recorded (P3, test coverage):** `hasBalance` with a voided payment and a Collected order with a balance are not separately asserted; the predicates (`!p.IsVoided`, `Status != Cancelled`) match `OwedService`'s balance rule and the paid-in-full/part-paid/cancelled cases are asserted.
- **Recorded (P4):** the `status` query parameter has no length cap (pre-existing), so a comma list is bounded only by request-line limits; staff-authenticated only.

### Teardown
This run started the `needlebase-postgres-1` container for the Api tests and stopped it afterwards (port 5435 verified closed before exit). Logs in `/tmp/ralph-o1-*.log` (outside the repo); backup `~/.cache/needlebase-ci/backups/ralph-o1-20261203194252/`. No `.cursor/ralph/` sentinels created. `git status --porcelain` after commits: clean.

### Status
**COMPLETE WITH NOTES** — all mandatory gates PASS, no open P0/P1; note is the class-B perf measurement limit above. Slice committed `83f3448` (authorized by the Ralph prompt); this log committed separately. Not pushed. Next chunk: O2 (web filter UI + print stylesheet), only when the user asks.

## Ralph Balanced — O2 slice (orders filter UI + print stylesheet) — 3 Dec 2026
Iteration 1. Snapshot: branch `PlanNameCatalogue`, HEAD `86c9d39`; working tree = O2 slice, 9 files: `Orders/Index.cshtml(.cs)`, `INeedleBaseApi.cs`/`NeedleBaseApi.cs` (`OrderQuery`), `site.css`, Web tests (`ApiClientTests`, `PageModelTests`, `RenderTests`), `web-plan.md`. Commit authorization: granted by the Ralph prompt. Performance classification: C (one extra small staff-names call per page load; orders + licence in parallel; no hot-path or volume change; no web page-load timing harness exists).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (log `/tmp/ralph-o2-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | CI shellcheck covers `scripts/*.sh`; 0 in slice |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` (log `/tmp/ralph-o2-tests.log`) → exit 0; 1,978 tests, 0 failed (116/573/390/466/433; Web 389→390 with the F1 regression test) |
| Perf | N/A (class C) | See classification above |

### Pass ledger
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs/control flow | PASS after F1 | F1 below: proven failing → fixed → `Orders_*` test filter 8/8 green |
| 2 Edge cases | PASS | Reversed date/total ranges dropped on the page (`NormalizeFilters`), unknown statuses/sorts dropped, `open` mixed with real statuses removed; covered in `PageModelTests` |
| 3 Security | PASS | Diff secrets scan empty; balance filter hidden for Tailors in the view and forced off in the page model (Api also ignores it); `CanPrint` comes from the server subscription DTO |
| 4 Senior dev | PASS (class C) | `OrderQuery` extended with defaulted parameters — existing positional/named callers unchanged; no API/DTO change in this chunk |
| 5 UI/UX | PASS | Labelled fieldsets (`Status`, `More`), plan copy ("Apply filters", "Clear filters", "Showing X–Y of Z orders", "No orders match these filters."); print layout only under the `CanPrint`-only `nb-print-clean` class (`Index.cshtml:130`, `site.css:747`); upsell is role-aware (`UpsellModel.For`: Tailor gets no link or ask-owner text) |

### Findings
- **Fixed F1 (P1, High):** `Orders/Index.cshtml.cs:37` — `OverdueOnly` bound by property name while the form (`Index.cshtml:73`) and pager values (`Index.cshtml.cs:94`) use `overdue`, so the Overdue-only tick silently did nothing. Proven before the fix by the new HTTP-level test `RenderTests.Orders_query_string_binds_the_o2_filters` (asserted `q.Overdue == true`, got False; multi-status and due-date binding passed in the same test), fixed with `Name = "overdue"` (the `Name = "p"` precedent on the same page), test green after. The session's page-model tests had set the property directly, which is why they missed it — the regression test goes through the real pipeline.
- No other findings. Recorded observation (not a finding): amount inputs use the Owed page's invariant `decimal.TryParse` precedent, so `1,250` reads as 1250 — consistent across the web money filters.

### Teardown
This run started the `needlebase-postgres-1` container for the Api tests and stopped it afterwards. Logs in `/tmp/ralph-o2-*.log`; backups `~/.cache/needlebase-ci/backups/ralph-o2-20261203/`, `ralph-o2log-*/`. No `.cursor/ralph/` sentinels. `git status --porcelain` after commits: clean.

### Status
**COMPLETE** — all mandatory gates PASS, the one P1 found was fixed with a failing-first regression test, no open P0/P1. Slice + fix committed `bd7c50c` (authorized by the Ralph prompt); this log committed separately. Not pushed. Next chunk: O3 (bulk endpoints + web bulk bar), only when the user asks.

## Ralph Balanced — re-verify of unpushed O2 commits — 3 Dec 2026
Iteration 1 (re-run). Snapshot: branch `PlanNameCatalogue`; unpushed range `origin/PlanNameCatalogue..HEAD` = `bd7c50c` (O2 slice, 9 files) + `991298f` (review record) only — origin already holds everything through the O1 review (`86c9d39`). Working tree clean before and after. Commit authorization: granted by the Ralph prompt. Performance classification: C (carried reasoning: one small staff-names call per Orders load, rest parallel; no page-load timing harness).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (log `/tmp/ralph-o2re-build.log`) → exit 0, 0 warnings, 0 errors |
| Lint | N/A | CI shellcheck covers `scripts/*.sh`; 0 in the range |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` (log `/tmp/ralph-o2re-tests.log`) → exit 0; 1,978 tests, 0 failed (116/573/390/466/433) |
| Perf | N/A (class C) | See classification above |

### Pass ledger (re-read of committed blobs)
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs/control flow | PASS | Committed `Index.cshtml.cs:37` carries `[BindProperty(SupportsGet = true, Name = "overdue")]`; every other form/pager name re-matched against its bound property this run (`search/status/assigned/dueFrom/dueTo/createdFrom/createdTo/minTotal/maxTotal/hasBalance/sort/p`) — all bind; the HTTP-level regression test is in the committed range and green |
| 2 Edge cases | PASS | Nothing new; slice-review dismissals stand (reversed ranges dropped, `open` mixed-with-statuses removed) |
| 3 Security | PASS | Range contains exactly the 9 expected files + `REVIEW_LOG.md`; secrets scan hits only the log's own prose; Tailor balance/Print gating unchanged in the blobs |
| 4 Senior dev | PASS | `web-plan.md` in the slice records O1–O2 built with O3 next; no API/DTO/migration change in the range |
| 5 UI/UX | PASS | Committed view keeps labelled fieldsets and plan copy; `.nb-print-clean` remains `CanPrint`-only |

### Findings
- None new.

### Teardown
Postgres (started by this run for the Api tests) stopped again, port 5435 verified closed. Logs in `/tmp/ralph-o2re-*.log`; backup `~/.cache/needlebase-ci/backups/ralph-o2re-20261203200414/`. No `.cursor/ralph/` sentinels. `git status --porcelain` after this commit: clean.

### Status
**COMPLETE** — build/test PASS, no findings. This re-verify record committed separately. Not pushed (branch ahead 3). Next chunk: O3 (bulk endpoints + web bulk bar), only when the user asks.

## Ralph Balanced — O3 slice (bulk status and assign) — 7 Dec 2026
Iteration 1. Snapshot: branch `PlanNameCatalogue`, HEAD `3c1e868` at start; working tree was the uncommitted O3 slice (15 modified + 9 untracked). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (up to 100 sequential `OrderService` writes per request, by design so email and per-order audit stay one path). No benchmark project (`*Bench*` search empty), so the perf gate is N/A.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:34) |
| Lint | PASS | No separate formatter (`dotnet format` is not enforced). The enforced warning gate is `-warnaserror` on that build: 0 warnings. No shell scripts in the slice. |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 1,992 tests, 0 failed (Domain 116, Application 577, Web 396, Mobile 466, Api 437) |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS after F1 | Read `Index.cshtml`, `print.css`, `BulkOrderService`, `OrderService.UpdateStatusAsync` | F1 print | Double-submit attribute is covered by the global guard |
| 2 Edge cases | PASS | Read `BulkOrderRules.Normalize`, `Order.SetStatus`, email outbox dedupe | — | Cap counts duplicates; terminal and same-status skip before a write; race lock maps to skipped |
| 3 Security | PASS | Read controller `MapBulk`, `FilterQuery.Path`, render-test token assert | — | Role then plan then ids; other shop is not found; confirm text is encoded; redirect path is `/Orders` plus escaped query |
| 4 Senior | PASS | Read DTOs, DI registration, audit action prefix | — | Additive POST routes, no migration; `order.bulk_changed` matches the `order.` activity group |
| 5 UI | PASS after F1 | Read `order-bulk.js`, `_OrdersTable.cshtml`, print rule | F1 | Confirm is a second post; labels and the token are in the rendered page. A live browser click was not run |

### Findings
- **Fixed F1 (P1, High):** `Index.cshtml` put `class="nb-no-print"` on `<form id="order-bulk">`, and the orders table is inside that form. `print.css:14` sets `.nb-no-print { display: none !important }` inside `@media print`, so Print (the O2 button, shown to the same Workshop owners) hid the list. The class now sits only on the toolbar (`Index.cshtml:164`). `RenderTests.Orders_page_renders_the_o2_filter_controls` asserts the form tag has no `nb-no-print`, the toolbar does, and `nb-print-clean` is still inside the form. That test passed in the full Web run (396 passed).
- **Dismissed:** `data-nb-once-submit` on the buttons does nothing by itself (`site.js:163` only binds `form[data-nb-once]`, used by account deletion). Every form is already guarded by the submit listener at `site.js:6-18`, which ignores a second submit and disables the clicked button after the request is built.
- **Dismissed:** A summary audit is written even when every item is skipped or not found (`BulkOrderService.cs:145-154`). That matches the service contract: one `order.bulk_changed` when the call is allowed to run, and no summary on a whole-request refusal.
- **Recorded (P3):** an unexpected per-item `OrderError` becomes Failed with a null reason, so the sentence says "couldn't be changed" (`BulkOrderCopy.cs:47`).
- **Recorded (P3):** a crafted post from a Manager on Starter gets "This comes with the Workshop plan." The bar is not shown, and the on-page upsell stays role-aware.

### Teardown
No temporary files, no `.cursor/ralph/` sentinel, and this run did not start or stop Postgres (the Api tests used the database that was already available). `git status --porcelain` after the slice commit `b35253f`: clean, before this log.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. Notes: class B was not measured (no harness), and the confirm post was not clicked in a browser. Slice committed `b35253f` (authorized by the Ralph prompt); this log committed separately. Not pushed. Next chunk: O4 (Orders CSV), only when the user asks.

## Ralph Balanced — re-verify of unpushed O3 commits — 7 Dec 2026
Iteration 1 (re-run). Snapshot: branch `PlanNameCatalogue`, ahead 2; working tree clean. Unpushed range `origin/PlanNameCatalogue..HEAD` = `b35253f` (O3 slice, 24 files) + `53d07fd` (review record). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (unchanged: up to 100 sequential `OrderService` writes). `*Bench*` search still empty.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:25) |
| Lint | PASS | Same build, `-warnaserror`, 0 warnings. No shell scripts in the range. `dotnet format` is not enforced. |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 1,992 tests, 0 failed (Domain 116, Application 577, Web 396, Mobile 466, Api 437) |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger (re-read of committed blobs)
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs | PASS | `Index.cshtml:159` form has no `nb-no-print`; the toolbar at `:164` does; the table partial stays inside the form. `RenderTests.cs:194-198` asserts that split. F1 from the slice review remains fixed |
| 2 Edge cases | PASS | `BulkOrderRules.Normalize` still counts duplicates toward 100 and returns before any write; terminal and same-status skips are unchanged |
| 3 Security | PASS | Web `CanEditOrders` and `OrderEditor.CanEdit` both call `PaymentRules.CanManage` (`Owner` or `Manager`, `PaymentRules.cs:79`). Diff secrets scan hit only the test double `Email:Password` = `not-a-real-password` in `OrderBulkApiTests`. Web JSON uses `JsonSerializerDefaults.Web` (camelCase) |
| 4 Senior | PASS | `order.bulk_changed` still has display "Changed several orders" and sits under the `order.` group (`AuditActions.cs:24`, `:107`, `:190`). No migration |
| 5 UI | PASS | Print fix still in the committed view. Confirm remains a second post. A live browser click was not run |

### Findings
- None new. Slice-review dismissals and the two P3 notes stand.

### Teardown
Postgres on port 5435 was already up (`needlebase-postgres-1`, up 2 hours); this run did not start or stop it. No temporary files and no `.cursor/ralph/` sentinel. `git status --porcelain` after this commit: clean.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no new findings. Notes carried forward: class B was not measured, and the confirm post was not clicked in a browser. This re-verify record committed separately. Not pushed. Next chunk: O4 (Orders CSV), only when the user asks.

## Ralph Balanced — O4 slice (orders CSV) — 7 Dec 2026
Iteration 1. Snapshot: branch `PlanNameCatalogue`, HEAD `4f99374` at start; working tree was the uncommitted O4 slice (14 modified + 2 untracked, then the review fixes). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (one download reads up to 10,000 orders plus payment sums). No benchmark project (`*Bench*` search empty), so the perf gate is N/A.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:16) |
| Lint | PASS | No separate formatter (`dotnet format` is not enforced). The enforced warning gate is `-warnaserror` on that build: 0 warnings. No shell scripts in the slice. |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 1,998 tests, 0 failed (Domain 116, Application 577, Web 400, Mobile 466, Api 439) |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS after F1 | Read `OrderService.OrdersCsvAsync`, API CSV test | F1 balance | Columns for a paid-in-full order already added up |
| 2 Edge cases | PASS after F2, F3 | Read `DownloadedDocument.IsSafeApiPath`; two full-suite runs | F2 search `..`; F3 10,000-row insert | Cap, formula guard, tailor money columns, and a bad date are covered by `OrderCsvApiTests` |
| 3 Security | PASS | `git diff` secrets scan; read `SubscriptionWriteGuard`, `FilterQuery.Path` | — | No secret hits. GET is allowed while read-only. Redirect stays on `/Orders` |
| 4 Senior | PASS | Read controller route, DI, audit throttle assertion | — | Additive `GET /api/orders.csv`, no migration. `export.csv_downloaded` is throttled |
| 5 UI | PASS | Read `Index.cshtml`, `print.css` | — | Download sits beside Print inside `nb-no-print`. The orders form does not have that class. A live browser click was not run |

### Findings
- **Fixed F1 (P2, High):** a cancelled order with money still unpaid was written as Balance `0.00`, so Total, Paid and Balance did not add up (`OrderService.cs:157` now uses total minus non-voided payments). `OrderCsvApiTests` expects `90.00,40.00,50.00`. The "Has a balance" filter still skips cancelled orders.
- **Fixed F2 (P2, High):** `DownloadedDocument.IsSafeApiPath` rejected any `..` in the whole string, so a search such as `a..b` threw before the download (`DownloadedDocument.cs:60` checks only the path before `?`). `DocumentDownloadTests` allows `api/orders.csv?search=a..b` and still rejects `api/../admin` and `api/%2e%2e/admin`. The page test requests `document:api/orders.csv?search=a..b`.
- **Fixed F3 (P2, High):** the cap test inserted 10,001 orders. Two full Api runs then failed tests that were not part of this slice (`WhatsApp_PhoneStatusChange_ViaSync_QueuesOnce_EvenWhenPushedAgain`: "order not in pull"; `FailingMessage_DoesNotHoldUpTheNext`: "good mail took 265 ms"). The same WhatsApp test passed on its own. The cap test now lowers `OrdersController.CsvMaxRows` to 2 (`OrdersController.cs:25`) and creates three orders. The following full suite passed (Api 439).
- **Dismissed:** Print still shows the table. The download link is inside `<div class="nb-no-print">` at `Index.cshtml:128`. `<form id="order-bulk">` at line 160 has no `nb-no-print`. `print.css:14` hides `.nb-no-print` and `.btn`. The render test still asserts that split and passed.
- **Dismissed:** `FilterQuery.Path` (`FilterQuery.cs:37`) always starts with the caller path and escapes query values, so the CSV failure redirect cannot leave `/Orders`.
- **Dismissed:** a lapsed shop can download. `SubscriptionWriteGuard.cs:23` allows GET, and `OrderCsvApiTests` got 200 after lapse.
- **Dismissed:** secrets scan of the slice diff printed `NO_SECRET_HITS`.
- **Recorded (P3):** the website returns the file and does not show `DocumentFiles.TruncatedMessage` when the cap is hit. The Api sets `X-NeedleBase-Truncated`. Who owes me does the same.
- **Recorded (P3):** Download CSV is only rendered when the current page has rows. The handler itself is not limited to that page.

### Teardown
No temporary files and no `.cursor/ralph/` sentinel. Postgres on port 5435 was already running; this run did not start or stop it. `git status --porcelain` after the slice commit `9398a73`: clean, before this log.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. Notes: class B was not measured (no harness), and the download was not clicked in a browser. Slice committed `9398a73` (authorized by the Ralph prompt); this log committed separately. Not pushed. Next chunk: morning view M1–M2, only when the user asks.

## Ralph Balanced — re-verify of unpushed O4 commits — 7 Dec 2026
Iteration 1 (re-run). Snapshot: branch `PlanNameCatalogue`, ahead 2; working tree clean. Unpushed range `origin/PlanNameCatalogue..HEAD` = `9398a73` (O4 slice) + `db0914b` (review record). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (unchanged: one download reads up to 10,000 orders plus payment sums). `*Bench*` search still empty.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:16.76). Ended 2026-12-07T09:45:40Z |
| Lint | PASS | Same build, `-warnaserror`, 0 warnings. No shell scripts in the range. `dotnet format` is not enforced. |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 1,998 tests, 0 failed (Domain 116, Application 577, Web 400, Mobile 466, Api 439) |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger (re-read of committed blobs)
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs | PASS | `OrderService.cs:115-123` checks Office tools before `FilteredOrders`. Balance at `:159` is total minus non-voided payments, including a cancelled order. F1 from the slice review remains fixed |
| 2 Edge cases | PASS | `DownloadedDocument.cs:60-67` checks only the path before `?`, including after up to four unescapes (`:29-53`). `OrdersController.CsvMaxRows` at `:25` still defaults to 10,000; the cap test lowers it to 2. F2 and F3 remain fixed |
| 3 Security | PASS | Diff scan of `origin/PlanNameCatalogue..HEAD` matched only the fixture name "Yaw Secret" and this log's earlier "NO_SECRET_HITS" sentence. `SubscriptionWriteGuard.cs:23` allows GET. `TokenService.cs:63` puts the role on `ClaimTypes.Role`. `FilterQuery.cs:37` starts from the caller path |
| 4 Senior | PASS | `GET /api/orders.csv` stays an absolute route (`OrdersController.cs:73`). No migration. Audit action remains `export.csv_downloaded` |
| 5 UI | PASS | Download CSV is inside `<div class="nb-no-print">` at `Index.cshtml:128`. `<form id="order-bulk">` at `:160` has no `nb-no-print`. `print.css:14` hides `.nb-no-print` and `.btn`. A live browser click was not run |

### Findings
- None new. Slice-review dismissals and the two P3 notes stand (the page does not show the truncation sentence; Download CSV is rendered when the current page has rows).

### Teardown
Postgres on port 5435 was already up (`needlebase-postgres-1`); this run did not start or stop it. No temporary files and no `.cursor/ralph/` sentinel. `git status --porcelain` after this commit: clean.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no new findings. Notes carried forward: class B was not measured, and the download was not clicked in a browser. This re-verify record committed separately. Not pushed. Next chunk: morning view M1–M2, only when the user asks.

## Ralph Balanced — M1–M2 slice (morning view) — 7 Dec 2026
Iteration 1. Snapshot: branch `PlanNameCatalogue`, HEAD `4129442` at start; working tree was the uncommitted M1–M2 slice (24 modified + untracked `_MorningList.cshtml`). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (one dashboard summary runs several capped queries plus the existing who-owes aggregate). No benchmark project (`*Bench*` search empty), so the perf gate is N/A. The review made no code changes.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:32.34). Ended 2026-12-07T10:43:22Z |
| Lint | PASS | No separate formatter (`dotnet format` is not enforced). The enforced warning gate is `-warnaserror` on that build: 0 warnings. No shell scripts in the slice. |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 2,005 tests, 0 failed (Domain 116, Application 577, Web 403, Mobile 466, Api 443) |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `DashboardService.TakeAsync`, `OwnWork`, `Index.cshtml.cs` URLs | — | Lists order on columns, then `Take(5)`, then map in memory. Fittings stay shop-wide. Ready is Owner/Manager and OfficeTools |
| 2 Edge cases | PASS | Read null-vs-empty gating; `DashboardApiTests` morning facts | P3 owing-fail, P3 tailor count | Cap, other shop, collected-today, ready sort, lapse, and bad fitting dates are covered |
| 3 Security | PASS | `git diff` secrets scan; read see-all URL builders | — | Scan matched only the fixture name "Yaw Secret". See-all paths are fixed `/Orders` URLs plus an invariant date |
| 4 Senior | PASS | Read DTO, DI, fitting binder | — | Additive summary fields, no migration. `FittingFrom`/`FittingTo` sit at the end of `OrderQuery` |
| 5 UI | PASS | Read `Index.cshtml`, `_MorningList.cshtml`, `site.css:537-544` | P3 grid, P3 ready sort | Empty copy and the Workshop note are covered by render tests. A live browser click was not run |

### Findings
- No P0, P1, or P2. No code change in this review.
- **Dismissed:** fittings today and ready-not-collected are null when `OfficeTools` is false (`DashboardService.cs:105-117`), so the page shows "More on the Workshop plan" (`Index.cshtml.cs:40-51`) rather than an empty list. Top owing stays for Owner/Manager on Starter (`:119-124`); web-plan §6 keeps it because Who owes me already shipped on Starter.
- **Dismissed:** a tailor's due-today and overdue rows use `OwnWork` (`DashboardService.cs:97-101`, `:142-153`). Fittings use the open query, shop-wide. See all adds `assigned=me` only for due today and overdue (`Index.cshtml.cs:59-62`, `:111-115`).
- **Dismissed:** fitting from/to is a list filter on the shared binder. A reversed pair is 400 (`OrdersController.cs:181-183`). The orders page drops a reversed pair the same way it drops reversed created dates. Starter can use the filter; only the dashboard block is the office extra.
- **Dismissed:** a lapsed shop can still GET the summary, and `OfficeTools` stays true because entitlements come from the stored plan. `Morning_workshop_blocks_follow_the_plan_and_stay_visible_when_lapsed` covers it.
- **Dismissed:** Due next and recent payments stay their own HTTP calls. The one new call is the morning lists plus top owing. The phone app is unchanged. No new POST, so antiforgery does not apply.
- **Dismissed:** secrets scan of the slice diff matched only the fixture name "Yaw Secret". Test doubles use the existing fixture password and `licenses.Protect("NB-TEST-KEY")`.
- **Recorded (P3):** Ready "See all" is `/Orders?status=Ready` (`Index.cshtml.cs:62`). The orders list has no oldest-modified sort, so that page is not the same order as the dashboard list. `ReadyAtUtc` is still the later staff-plan field (`DashboardService.cs:113`).
- **Recorded (P3):** the Overdue count stays shop-wide (`DashboardService.cs:96`) while a tailor's list is their own orders, so the number and the list can disagree.
- **Recorded (P3):** from 1200px a tailor has two columns in the three-column `.nb-morning` grid (`site.css:542-544`), so those tracks use two thirds of the width.
- **Recorded (P3):** a failed `TopOwingAsync` is stored as an empty list (`DashboardService.cs:123`), which the page renders as "No one owes you money right now." The only Fail for a manager is role-forbidden, and this path runs only when the caller can manage money. A throw inside the owing aggregate fails the whole summary.

### Teardown
Postgres on port 5435 was already up (`needlebase-postgres-1`, up 4 hours); this run did not start or stop it. No temporary files and no `.cursor/ralph/` sentinel. `git status --porcelain` after the slice commit `ffa7869`: clean, before this log.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. Notes: class B was not measured (no harness), and the dashboard was not clicked in a browser. Slice committed `ffa7869` (authorized by the Ralph prompt); this log committed separately. Not pushed. Next chunk: reports R1–R6, only when the user asks.

## Ralph Balanced — re-verify of unpushed M1–M2 commits — 7 Dec 2026
Iteration 1 (re-run). Snapshot: branch `PlanNameCatalogue`, ahead 2; working tree clean. Unpushed range `origin/PlanNameCatalogue..HEAD` = `ffa7869` (M1–M2 slice) + `5d998cd` (review record). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (unchanged: one dashboard summary runs several capped queries plus the existing who-owes aggregate). `*Bench*` search still empty. No code change in this re-verify.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:18.03). Ended 2026-12-07T10:51:30Z |
| Lint | PASS | Same build, `-warnaserror`, 0 warnings. No shell scripts in the range. `dotnet format` is not enforced. |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 2,005 tests, 0 failed (Domain 116, Application 577, Web 403, Mobile 466, Api 443) |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger (re-read of committed blobs)
| Pass | State | Evidence |
|---|---|---|
| 1 Bugs | PASS | `TakeAsync` orders columns, then `Take(ListCap)`, then maps in memory (`DashboardService.cs:155-171`). `OwnWork` is only the due-today and overdue queries (`:97-101`, `:142-153`). Fittings use the open query (`:109-110`). Ready runs only when `officeTools` and `canManage` (`:107-116`) |
| 2 Edge cases | PASS | Starter gets null fittings and ready (`:105-106`, `:135-136`). Cap is `ListCap` 5 (`:23`, `:169`). A blank tailor id matches nothing (`:150-151`). Reversed fitting dates are 400 (`OrdersController.cs:181-183`). The orders page drops a reversed pair (`Index.cshtml.cs:389-394`). `FilteredOrders` applies the fitting window (`OrderService.cs:245-252`) |
| 3 Security | PASS | Diff scan of `origin/PlanNameCatalogue..HEAD` matched only the fixture name "Yaw Secret". See-all URLs are fixed `/Orders` paths plus an invariant date (`Index.cshtml.cs:59-62`, `:111-115`). `SubscriptionWriteGuard.cs:23` allows GET, so a lapsed shop can still load the summary. No migration in the range |
| 4 Senior | PASS | `GET api/dashboard/summary` is unchanged as a route (`DashboardController.cs:21-24`). `FittingFrom` and `FittingTo` are the last optional fields on `OrderQuery`. No new POST |
| 5 UI | PASS | `.nb-morning` is one column, two from 768px, three from 1200px (`site.css:537-544`). Empty copy and the Workshop note are in `Index.cshtml.cs:40-57` and `Index.cshtml:69-73`. A live browser click was not run |

### Findings
- None new. Slice-review dismissals and the four P3 notes stand (Ready see-all is not oldest-modified; the overdue count stays shop-wide for a tailor; a tailor's two columns sit in the three-column grid; a failed who-owes result is an empty list).

### Teardown
Postgres on port 5435 was already up (`needlebase-postgres-1`, up 4 hours); this run did not start or stop it. No temporary files and no `.cursor/ralph/` sentinel. `git status --porcelain` after this commit: clean.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no new findings. Notes carried forward: class B was not measured, and the dashboard was not clicked in a browser. This re-verify record committed separately. Not pushed. Next chunk: reports R1–R6, only when the user asks.

## Ralph Balanced — R1–R6 slice (any-period reports) — 7 Dec 2026
Iteration 1. Snapshot: branch `PlanNameCatalogue`, HEAD `93078eb` at start; working tree was the uncommitted R1–R6 slice (23 modified + 9 untracked). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (`RangeReportService.LoadAsync` reads every order and payment up to the end date, then the calculator walks them in memory). No benchmark project (`find *Bench*` empty; no migration in the slice), so the perf gate is N/A. One P2 fix, then the gates.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:38.13). Ended 2026-12-07T11:30:51Z |
| Lint | PASS | No separate formatter. `grep -ciE 'format\|lint' .github/workflows/ci.yml` → 0. The enforced warning gate is `-warnaserror` on that build: 0 warnings. |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 2,023 tests, 0 failed (Domain 116, Application 585, Web 410, Mobile 466, Api 446). Ended 2026-12-07T11:32:18Z |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `RangeReportService.cs`, `ReportsController.cs`, `RangeReportCalculator` via the new tests | — | One formula. Monthly still owed stays `PaidToDate`. Range still owed uses payment dates. Pack rows are filtered to the range after that read |
| 2 Edge cases | PASS | Read `ReportRules.TryResolveRange`, `FilterDates.TryParse`, `RangeReportTests` | — | Reversed, over 24 months, and before 2020 fail closed. A payment one tick before the Accra day is excluded. Collected stays null |
| 3 Security | PASS | `git diff` secrets scan; read `IsSafeApiPath`, `CsvCell` guard, tenant filters | — | The only `connectionString` hit is unchanged context in `DependencyInjection.cs` next to the new registration. Downloads use `yyyy-MM-dd` after `TryResolveRange` |
| 4 Senior | PASS | Read indexes in `ApplicationDbContext.cs:596`, `:628`, `:653`, `:685` | — | No new migration. `GET` routes, so a lapsed shop can still download. Phone monthly path is unchanged |
| 5 UI | PASS | Read `Range.cshtml:80`, `Range.cshtml.cs:163-169`, `site.css:892-906` | P2 chart scale, fixed | Tiles: 1 column, 2 from 768px, 5 from 1200px. Charts side by side from 768px. No inline style. A live browser click was not run |

### Findings
- **Fixed (P2):** the default chart is one month, view box `0 0 56 200`, and the SVG used the default meet rule inside a full-width 11rem box, so the drawing was about 49px wide. `preserveAspectRatio="none"` (`Range.cshtml:80`) stretches it to the card. The profit stroke uses `vector-effect: non-scaling-stroke` (`site.css:899`) so the line stays 2px. One point draws no line, so a single month spans `8,y` to `48,y` (`Range.cshtml.cs:163-169`). `Any_period_shows_the_chart_the_garment_and_the_pack_link` asserts both.
- **Dismissed:** money, spent, orders, methods and categories for a full month come from `RangeReportCalculator.Of`, which `MonthlyReportCalculator.Build` calls. `RangeReportTests.One_full_month_matches_the_monthly_calculator` keeps the monthly still-owed figure (`PaidToDate`) and shows the range figure is the balance at 31 Oct. Existing `MonthlyReportTests` passed in the 585 Application tests.
- **Dismissed:** garment lines are orders created in the range (`RangeReportService.cs:109-114`) with `order.BusinessId == businessId` plus the tenant filter. Cancelled orders are dropped in `RangeReportCalculator.Garments`. Payments have no recorded-by user, so that CSV column is blank (`AccountantPack.cs:51`).
- **Dismissed:** `FilterDates.TryParse` accepts only `yyyy-MM-dd` (`FilterDates.cs:25-29`). The download audit stores that query text after the range has resolved (`ReportsController.cs:157-161`). The web download path is built from invariant `yyyy-MM-dd` (`Range.cshtml.cs:88-90`) and `DownloadedDocument.IsSafeApiPath` rejects `..`.
- **Dismissed:** secrets scan of the slice diff matched only the pre-existing `var connectionString = DatabaseConnection.Build(configuration);` context line in `DependencyInjection.cs`. No new migration file. Indexes already present: Orders `(BusinessId, CreatedAtUtc)` at `ApplicationDbContext.cs:596`, OrderLines `(BusinessId, OrderId)` at `:628`, Payments `(BusinessId, RecordedAtUtc)` at `:653`, Expenses `(BusinessId, SpentOn)` at `:685`.
- **Dismissed:** the period form is GET, so it has no antiforgery token. Starter uses the existing `UpsellModel.Reports`. A tailor returns before the API call (`Range.cshtml.cs:35-39`).
- **Recorded (P3):** `DownloadedDocument.cs:9` still says only CSV and PDF are passed through. The switch at `:17` does pass `application/zip`.
- **Recorded (P3):** a tailor still sees the period form. The forbidden sentence is above it, and no report is loaded.
- **Recorded (P3):** the compare sentence uses `Months.Count` (`ReportDtos.cs` `Change`), so a 15-day range says "the previous 1 month" while the previous window is the same number of days.
- **[UNVERIFIED]:** an accountant pack for a period with no orders and no payments builds `customerIds` as an empty list and calls `Contains`. That path was not given its own test. The pack test always has an order.

### Teardown
Postgres on port 5435 was already up (`needlebase-postgres-1`, up 4 hours); this run did not start or stop it. No temporary files and no `.cursor/ralph/` sentinel. Slice committed `27884e3`. `git status --porcelain` after that commit: clean, before this log.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. The chart-scale P2 is fixed in `27884e3`. Notes: class B was not measured (no harness), journey J9 was not clicked in a browser, print preview was not opened, and the ZIP was not opened in a spreadsheet. This log committed separately. Not pushed. Next chunk: production P1–P5, only when the user asks.

## Ralph Balanced — P1–P5 slice (production calendar, workload, job sheets) — 7 Dec 2026
Iteration 1. Snapshot at start: branch `PlanNameCatalogue`, HEAD `40e3ed8`; working tree was the uncommitted P1–P5 slice (28 modified, plus untracked production controller, planner, PDF, calendar, workload, job-sheet pages, `FittingDateIndex`, and the new tests). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (calendar and workload read open orders in a 7–62 day window; not a stated hot path). `*Bench*` search returned no files, so the perf gate is N/A. Three P2 fixes, then the gates.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:53.52). The clock read 2026-12-07T13:03:14Z after the test run that followed this build |
| Lint | PASS | No separate formatter. `format\|lint` search of `.github/workflows/ci.yml` returned no matches. The enforced warning gate is `-warnaserror` on that build: 0 warnings. |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 2,039 tests, 0 failed (Domain 116, Application 589, Web 418, Mobile 466, Api 450) |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `ProductionService.LoadSheets`, both `OnGetSheets`, `JobSheet.OnGetPdf` | Empty-week copy and line-query scope, both fixed | Due today stays Due. Same-day fitting is a second entry. Comfort is 5 (`ProductionRules.cs:9`) |
| 2 Edge cases | PASS | Read `ProductionRules`, `PageModelTests` empty-week and traversal tests | — | Span cap 62 (`ProductionRules.cs:6`). Batch cap 50 (`:10`). A blank tailor id matches nothing (`ProductionService.cs:325`) |
| 3 Security | PASS | Read `ProductionController` auth, `JobSheetDto`, `JobSheet.OnGetPdf`, `EmailTemplates` | Traversal id, fixed | `[Authorize(Policy = "RequireStaff")]` (`ProductionController.cs:22`). Workload checks `CanManage` before the plan (`ProductionService.cs:115-117`). `JobSheetDto` has first name, due, fitting, notes, lines (`ProductionDtos.cs:67-81`) and no phone or money fields |
| 4 Senior | PASS | Read `20261207120230_FittingDateIndex.cs` | — | Migration `Up` only creates `IX_Orders_BusinessId_FittingDate` (`:13-16`). Weekly email adds the workload link only when the URL is set (`EmailTemplates.cs:149`, `:160`) |
| 5 UI | PASS | Read `Calendar.cshtml`, `site.css` calendar rules, `order-bulk.js` | — | Legend text "Due, Fitting, Overdue" (`Calendar.cshtml:24`). "+n more" opens the week agenda of that day (`:97`). Month grid is hidden until 1024px (`site.css:913-916`). Busy is `#fde8e8` plus the word Busy (`:919`). A live browser click was not run |

### Findings
- **Fixed (P2):** a failed "this week's job sheets" download, including a plan refusal, redirected with `sheets=none`, and the page then said nothing was due. Only `ORDER_NOT_FOUND` sets that flag (`Calendar.cshtml.cs:99-100`, `Workload.cshtml.cs:92-93`). `Empty_week_is_not_the_message_for_a_plan_refusal` (`PageModelTests.cs:442`).
- **Fixed (P2):** job-sheet lines were queried for every requested id, including orders a tailor must not see. The line query now uses the ids that survived the tenant and tailor filter, and returns before that query when none did (`ProductionService.cs:264-273`).
- **Fixed (P2):** `DownloadDocumentAsync` throws on `..` in the path. The single job-sheet PDF checks `DownloadedDocument.IsSafeApiPath` first and redirects (`JobSheet.cshtml.cs:53-57`). `Job_sheet_pdf_with_a_traversal_id_does_not_call_the_api` (`PageModelTests.cs:462`).
- **Dismissed:** the board stays Starter+. `ColumnSize` is 25 and `ShowMoreSize` is 50 (`Index.cshtml.cs:17-18`). `who=me` is not itself an assignee: it falls through to `MineOnly` (`:43-46`).
- **Dismissed:** `+n more` goes to the week view of that day (`Calendar.cshtml:97`), and the week agenda is not capped at four, so the hidden month-cell entries are on that page.
- **Recorded (P3):** a hand-built `?who=me&show=all` makes `ListAssignee` null (`Index.cshtml.cs:43-46`), so the board shows everyone. The See all link still uses `assigned=me`.
- **Recorded (P3):** the bulk job-sheets button returns without a message when nothing is ticked (`order-bulk.js:44-46`). With script off, the button does nothing.
- **Recorded (P3):** calendar and workload can load every overdue open order when today is inside the window. Class B, no harness, not measured.
- **Recorded:** former members who still have open work get a workload row, named "Former team member" when the name map has no entry. That is extra to the active-staff roster so the work stays visible.

### Teardown
This run did not start or stop Postgres. API tests passed, so the existing database was reachable. No temporary files and no `.cursor/ralph/` sentinel were created. Slice committed `9e7b41a`. `git status --porcelain` after that commit: clean, before this log.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. The three P2 items are fixed in `9e7b41a`. Notes: class B was not measured (no harness), journey J10 was not clicked in a browser, print preview was not opened, and the PDF was not opened in a viewer. Shop display (P6) was not built. This log committed separately. Not pushed. Next chunk: shop display P6, only when the user asks.

## Ralph Balanced — C1 slice (customer list figures and summary) — 7 Dec 2026
Iteration 1. Snapshot at start: branch `PlanNameCatalogue`, HEAD `b760982`; working tree was the uncommitted C1 slice (16 modified, plus untracked `CustomerVisitIndexes` migration and `CustomerSummaryApiTests`). Commit authorization: granted by the Ralph prompt. Performance classification: **B** (a name-sorted page fills figures for that page; sorting or filtering by visit, spend, owes or an active order loads the matching customers and their order rows in memory). `*Bench*` search returned no files, so the perf gate is N/A. No code change in this review.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:56.56) |
| Lint | PASS | No separate formatter. `format\|lint` search of `.github/workflows/ci.yml` matched only `dotnet build` / `dotnet test` lines, not a format or lint step. The enforced warning gate is `-warnaserror` on that build: 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 2,041 tests, 0 failed (Domain 116, Application 589, Web 418, Mobile 466, Api 452) |
| Perf | N/A (class B, no harness) | See classification above |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `CustomerService.ListAsync`, `GetSummaryAsync`, `LoadFiguresAsync` | — | Per-order clamp. Voided payments stay out of spend and balance. Cancelled orders stay out of the balance. A missing payment is null-safe (`pay?.`) |
| 2 Edge cases | PASS | Read `Pagination.Normalize`, `CustomerListRules.TryNormalize`, the summary test | — | Page size is capped at 100 and a huge page cannot overflow Skip (`Pagination.cs:37-64`). An unknown sort is 400. A customer with no visit sorts last |
| 3 Security | PASS | `git diff` secret scan; read `CustomersController` and the order/payment query filters | — | `[Authorize(Policy = "RequireStaff")]` (`CustomersController.cs:13`). Orders and payments stay on the business filter (`ApplicationDbContext.cs:613`, `:671`). New methods do not call `IgnoreQueryFilters`. A tailor's `owes` flag is forced off (`CustomerService.cs:57-59`) |
| 4 Senior | PASS | Read `20261207154456_CustomerVisitIndexes.cs`, the list DTO constructor | — | Migration `Up` only creates the two indexes (`:13-21`). New list fields are optional and trailing, so existing `new CustomerListItemDto(...)` calls still compile. GET only |
| 5 UI | N/A | `git diff --name-only` | — | The slice has no `.cshtml` or `.css`. The customer pages are designed in the skills and are not in the markup |

### Findings
- **Dismissed:** list balance and summary balance use the same rule. Each non-cancelled order contributes `max(0, total − non-voided payments)` (`CustomerService.cs:405-414`, `:532-542`). A voided payment is excluded (`:494`, `:401-403`). `List_and_summary_match_orders_and_payments` keeps Ama at 150 after a voided 10, and Yaa at 0 owed with 15 spent after the order is cancelled.
- **Dismissed:** a tailor does not learn who owes by sorting or filtering. `sort=spend` and `sort=owes` become name (`CustomerService.cs:45-48`), and `owes=true` is ignored (`:57-59`). Money on the row and on the summary is null (`:571-580`, `:430`, `:466-476`). The same test asserts the tailor row and an empty payment list.
- **Dismissed:** another shop's summary is 404. `GetSummaryAsync` reads through the tenant filter (`ApplicationDbContext.cs:613` for orders, `:671` for payments; customers use the same filter). The test calls the summary with the other shop's token and expects NotFound.
- **Dismissed:** sort is a closed set (`CustomerListRules` in `CustomerService.cs:623-639`). Spend sort without office tools is 403 (`:51-54`). `Spend_sort_needs_office_tools` expects `OFFICE_TOOLS_NOT_ALLOWED`.
- **Dismissed:** the secret scan of the tracked diff hit the existing skill sentence about email passwords, not a new credential. The new test uses the same fixture password as the other API tests.
- **Recorded (P3):** sorting by last visit, spend or owes, or filtering, loads every matching customer and then the open orders for that set (`CustomerService.cs:85-98`, `:516-530`). Class B, no harness, not measured.
- **Recorded (P3):** the summary returns the first 20 orders and the first 20 payments (`CustomerService.cs:422-423`, `:434-435`). `OrderTotal` is the full count. There is no page 2.
- **Recorded (P3):** phone match still constructs the list row without the new figures (`CustomerService.cs:199`). `LastVisitDisplay` says that null means the row was not filled (`CustomerDtos.cs:25`). The duplicate warning uses the name.

### Teardown
Postgres on port 5435 was already up (`needlebase-postgres-1`, up 10 hours); this run did not start or stop it. No temporary files and no `.cursor/ralph/` sentinel were created. Slice committed `711c4ef`. `git status --porcelain` after that commit: clean, before this log.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. No code change in the review. Notes: class B was not measured (no harness), and there was no browser check because the slice does not change a page. The customer list and the customer page stay the current screens until C2. This log committed separately. Not pushed. Next chunk: C2, only when the user asks.

## Iteration 1 — 8 Dec 2026 (C2 customer page)

### Snapshot
Branch `PlanNameCatalogue`. Working tree at the start of the review was the uncommitted C2 slice (customer list, customer page, links from orders / Who owes me / payments, web tests, skill status). `.vscode/api-mobile-preflight.sh` was already dirty and was left untouched. Postgres `needlebase-postgres-1` was already listening on port 5435. Commit authorized by this Ralph prompt.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:28.84) |
| Lint | PASS | `.github/workflows/ci.yml` has no format or lint step. The warning gate is `-warnaserror` on that build: 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 2,053 tests, 0 failed (Domain 116, Application 589, Web 430, Mobile 466, Api 452) |
| Perf | N/A (class B, no harness) | No `*Bench*` project. The page adds one list call, or five parallel reads on the customer page |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `Details.cshtml.cs`, `Index.cshtml.cs`, `CustomerService.GetSummaryAsync`, `Record.cshtml.cs` | P2: Record payment stayed visible when the shop is read-only (`Details.cshtml.cs:79`, fixed) | One owing order opens the payment form. Several open Who owes me by name. None owing uses the newest order. Cancelled orders contribute 0 (`CustomerService.cs:431`) |
| 2 Edge cases | PASS | Read `CustomerPageTests`, `FilterQuery.Of`, `WriteAccess.CanWrite` | P2: summary fixture always said GH₵ 150.00 (`TestSupport.cs:377`, fixed) | A bad sort becomes name and is omitted. A tailor's owes filter and spend sort are not sent. A missing summary is an error with CanRetry false. Unknown licence status still shows write actions; the Api decides (`WriteAccess.cs:19`) |
| 3 Security | PASS | Grep `Html.Raw` / `javascript:` on the customer pages; read `CustomersController`, `CustomerEmailController`, `WhatsAppController` | — | No raw HTML. Customer ids are escaped on the API path (`NeedleBaseApi.cs:134-137`). Email and WhatsApp consent reads are `RequireStaff`; changes stay Owner/Manager. Money stays behind `SeeMoney` |
| 4 Senior | PASS | Read `ListCustomersAsync` signature and `Orders/New.cshtml.cs:472` | — | New list arguments sit after `CancellationToken`, so the new-order search call still compiles. Web still has no SQL |
| 5 UI | PASS | Read `Index.cshtml`, `Details.cshtml`, `site.css:608-611`, `print.css` | — | Two columns from 1024px. Last visit, Orders and Owes use the same card classes as the orders table. Print hides buttons, filters, payments and measurements. A tailor render has no statement, email address or GH₵ |

### Findings
- **Fixed (P2):** a read-only shop still showed Record payment. Order details and Who owes me already hide it (`Orders/Details.cshtml.cs:395-396`, `Owed/Index.cshtml.cs:104`). The customer page now requires `CanEdit` (`Details.cshtml.cs:79`). `Details_shows_the_customer_and_hides_edit_when_read_only` asserts the link is null (`CustomerFormTests.cs:248`).
- **Fixed (P2):** `Data.CustomerSummary` printed "Owes GH₵ 150.00" for every non-zero balance. It now uses `Money.Format` (`TestSupport.cs:377`), the same sentence as `CustomerService.cs:476`.
- **Dismissed:** a tailor sees the consent sentences and not the email address. The screen says no amounts, payments, statement or notes (`web-screens.md` customer page). Consent reads are allowed for any staff (`CustomerEmailController.cs:25`, `WhatsAppController.cs:52`). The owner render contains "Email updates: not agreed"; the tailor render does not contain `efua@example.test` (`RenderTests.cs`).
- **Dismissed:** fully paid orders still offer Record payment on the newest order. That is the C2 rule in `Details.cshtml.cs:72-73`. The Record page then refuses a zero balance (`Record.cshtml.cs:77`).
- **Dismissed:** several owing orders open `/Money/Owed?customer={name}`. Who owes me searches name or phone (`OwedDtos.cs:18`).
- **Dismissed:** "See all" searches orders by the stored phone. Order search matches phone keys (`Orders/Index.cshtml.cs:14`).
- **Recorded (P3):** the order page link "See the customer's current measurements" now opens this page, which lists garment and date and says "Taken in the app." The centimetre values stay on the phone, as the customer plan says.
- **Recorded (P3):** the customer grid is not collapsed in print. Tables still print as tables (`print.css:86-118`). Not checked on paper.
- **Out of scope:** `.vscode/api-mobile-preflight.sh` was already modified (emulator `setsid`). Not staged.

### Teardown
No `.cursor/ralph/` directory and no sentinel files were created. Postgres was already running; this run did not start or stop it. Backup of the three edited files: `~/.cache/needlebase-ci/backups/c2-review-20261208-083837`. Slice committed `4dd9bd8`. After that commit, `git status --porcelain` showed only `.vscode/api-mobile-preflight.sh`.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. Two P2 fixes are in `4dd9bd8`. Notes: class B was not measured, and the pages were not clicked through in a browser. This log committed separately. Not pushed. `.vscode/api-mobile-preflight.sh` stays uncommitted. Next chunk: C3, only when the user asks.

## Iteration 1 — 8 Dec 2026 (C3 regulars)

### Snapshot
Branch `PlanNameCatalogue` at `36f274a`. Working tree at the start was the uncommitted C3 slice (insights API and CSV, `/Customers/Insights`, the Regular mark, tests, skill status). `.vscode` was clean. Postgres `needlebase-postgres-1` was already listening on port 5435. Commit authorized by this Ralph prompt. No code change in the review.

```
 M .cursor/skills/needlebase-api/SKILL.md
 M .cursor/skills/needlebase-phases/phases.md
 M .cursor/skills/needlebase-plans/SKILL.md
 M .cursor/skills/needlebase-plans/web-customers-plan.md
 M .cursor/skills/needlebase-plans/web-plan.md
 M .cursor/skills/needlebase-uiux/content-and-states.md
 M .cursor/skills/needlebase-uiux/web-screens.md
 M .cursor/skills/needlebase-web/SKILL.md
 M src/NeedleBase.Api/Controllers/CustomersController.cs
 M src/NeedleBase.Api/Http/ApiProblems.cs
 M src/NeedleBase.Application/Abstractions/ICustomerService.cs
 M src/NeedleBase.Application/Contracts/Customers/CustomerDtos.cs
 M src/NeedleBase.Application/Customers/CustomerService.cs
 M src/NeedleBase.Web/Pages/Customers/Details.cshtml
 M src/NeedleBase.Web/Pages/Customers/Index.cshtml
 M src/NeedleBase.Web/Pages/Customers/Index.cshtml.cs
 M src/NeedleBase.Web/Services/INeedleBaseApi.cs
 M src/NeedleBase.Web/Services/NeedleBaseApi.cs
 M tests/NeedleBase.Web.Tests/ApiClientTests.cs
 M tests/NeedleBase.Web.Tests/CustomerPageTests.cs
 M tests/NeedleBase.Web.Tests/RenderTests.cs
 M tests/NeedleBase.Web.Tests/TestSupport.cs
?? src/NeedleBase.Application/Customers/CustomerInsightRules.cs
?? src/NeedleBase.Web/Pages/Customers/Insights.cshtml
?? src/NeedleBase.Web/Pages/Customers/Insights.cshtml.cs
?? tests/NeedleBase.Api.Tests/CustomerInsightsApiTests.cs
?? tests/NeedleBase.Application.Tests/CustomerInsightRulesTests.cs
?? tests/NeedleBase.Web.Tests/CustomerInsightsPageTests.cs
```

`git diff --stat` on the tracked files: 22 files changed, 542 insertions, 33 deletions.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:31.39) |
| Lint | PASS | `grep -ciE 'format\|lint' .github/workflows/ci.yml` → 0. The warning gate is `-warnaserror` on that build: 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; 2,078 tests, 0 failed (Domain 116, Application 606, Web 434, Mobile 466, Api 456) |
| Perf | N/A (class B, no harness) | `find . -iname '*Bench*'` returned nothing. Insights groups orders and payments, then filters in memory (`CustomerService.cs:652-674`) |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `CustomerService` insights, `CustomersController` insights, `Insights.cshtml.cs` | — | Role is checked before the plan (`CustomerService.cs:600-607`). A visit on the cutoff day is not lapsed (`CustomerInsightRules.cs:70-72`). Summary `IsRegular` counts every loaded order (`CustomerService.cs:382-388`, `467-468`) |
| 2 Edge cases | PASS | Read `Pagination.cs:37-65`, `CustomerInsightRules.TryKind` / `TryDays`, `FindByPhoneAsync` | — | A huge page is clamped before Skip. A bad kind on the page becomes regulars (`Insights.cshtml.cs:139`). Phone-match rows leave `IsRegular` at its default (`CustomerService.cs:200`) |
| 3 Security | PASS | Grep `Html.Raw` on customer pages; read `WhatsAppLinks.Url`, `CsvWriter.NeedsFormulaGuard`, query filters | — | No raw HTML. WhatsApp is `https://wa.me/` only when `WhatsAppAgreed` (`Insights.cshtml.cs:60-66`). Orders, payments and consent use the business filter (`ApplicationDbContext.cs:613`, `671`, `800`). Another shop's regulars test does not see Efua |
| 4 Senior | PASS | Read `ICustomerService`, `DocumentResponses.WriteCsvAsync`, `DownloadedDocument.IsSafeApiPath` | — | `IsRegular` is an optional field at the end of the list and summary DTOs. The CSV path is `api/customers/insights.csv` and stays inside `IsSafeApiPath`. Web still has no SQL |
| 5 UI | PASS | Read `Insights.cshtml`, `Index.cshtml`, `print.css:13-15`, `site.css:610` | P3: the Regulars / Not seen lately links are not `nb-no-print` (`Insights.cshtml:23-25`) | Title row wraps with a gap. Download CSV uses `btn` and `nb-no-print`, so print hides it. The day control is a GET form with a label. Empty copy comes from the rules |

### Findings
- **Fixed:** none. No P0 or P1. No P2 met the bar to change code.
- **Dismissed:** a failed subscription read shows the Workshop note. The page says an unknown plan is that note (`Insights.cshtml.cs:28-29`, `90`). The insights call is skipped.
- **Dismissed:** a truncated CSV is downloaded with no sentence on the page. Who owes me and the orders CSV do the same (`Owed/Index.cshtml.cs:166`, `Orders/Index.cshtml.cs` returns the file the same way). The API still sets `X-NeedleBase-Truncated`.
- **Dismissed:** the page title stays Regulars on Not seen lately. The screen says the page title is Regulars (`web-screens.md` Regulars paragraph).
- **Recorded (P3):** the two view links can appear on a printed page. Print already hides `.btn`, `.nb-filters`, `.nb-no-print` and `nav` (`print.css:13-15`). The links sit in a paragraph, so they are outside those rules. Not checked on paper.
- **Recorded (P3):** a Ghana phone in the CSV starts with an apostrophe. `FormatPhone` returns `+233 …` (`CustomerSearchKeys.cs:105`) and the formula guard prefixes `+` (`CsvWriter.cs:134-135`).

### Teardown
No `.cursor/ralph/` directory and no sentinel files were created. Postgres was already running; this run did not start or stop it. Backup of this log before the append: `~/.cache/needlebase-ci/backups/c3-review-20261208-093558`. Slice committed `4100450`. No code files were edited in the review.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. No code change in the review. Notes: class B was not measured (no harness), and the pages were rendered in the web test host, not clicked in a live browser. Slice committed `4100450`. This log committed separately. Not pushed. Next chunk: C4 (spreadsheet import), only when the user asks.

## Iteration 1 — 8 Dec 2026 (C4 import API)

### Snapshot
Branch `PlanNameCatalogue` at `cbf7b03` when the review started. Working tree was the uncommitted C4 slice (import entity, parser, service, controller, migration, Application/Api tests, skill rules and status). `.vscode` was clean. Postgres `needlebase-postgres-1` was already listening on port 5435. Commit authorized by this Ralph prompt.

```
 M .cursor/skills/needlebase-plans/web-customers-plan.md
 M .cursor/skills/needlebase-plans/web-plan.md
 M .cursor/skills/needlebase-uiux/content-and-states.md
 M src/NeedleBase.Api/Http/ApiProblems.cs
 M src/NeedleBase.Application/Abstractions/IApplicationDbContext.cs
 M src/NeedleBase.Application/Audit/AuditActions.cs
 M src/NeedleBase.Infrastructure/DependencyInjection.cs
 M src/NeedleBase.Infrastructure/Persistence/ApplicationDbContext.cs
?? CustomerImport* service/rules/file/DTOs/controller/entity/tests/migration
```

After finishing the migration and tests, and fixing the audit action codes, the slice was committed as `d138698`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:27.69) after the audit fix |
| Lint | PASS | `grep -ciE 'format\|lint' .github/workflows/ci.yml` → 0. The warning gate is `-warnaserror` on that build: 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; Domain 116, Application 636, Web 434, Mobile 466, Api 465 (2,117). Import slice: Application 30 + Api 9 |
| Perf | PASS (class A, measured in Api test) | `Five_thousand_row_commit_finishes_under_thirty_seconds` passed inside the Api suite (full import filter suite 7 s). `find . -iname '*Bench*'` empty |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `CustomerImportService` commit/undo/validate; ran Api import tests | P1: audit codes `customers.*` failed `AuditMaskTests` | One transaction for commit; second commit returns stored result (`CustomerImportService.cs:189-197`). Undo twice is idempotent (Api test) |
| 2 Edge cases | PASS | Application CSV/xlsx/1252/ɛ tests; size codes | — | Empty → `IMPORT_EMPTY`; >5,000 → `IMPORT_TOO_BIG`; `.xls` → `IMPORT_FILE_TYPE` (`CustomerImportRulesTests`) |
| 3 Security | PASS | Grep sync stamp + AuditCapture; Api tailor/other-shop/read-only tests; `CleanFileName` | — | `CustomerImport` not in sync list (`ApplicationDbContext.cs:737`). No AuditCapture case for imports. `Path.GetFileName` strips paths (`CustomerImportRules.cs:197`). Consent rows stay null (Api round-trip test) |
| 4 Senior | PASS | Migration `20261208100506_CustomerImports`; DI registration; status skills | P1 fixed as above | Migration creates `CustomerImports` with tenant FK and index. No new NuGet package |
| 5 UI | N/A | `git diff` / file list — no Razor or MAUI files in the slice | — | Import page remains C5 (`web-screens.md:71` still "not built") |

### Findings
- **Fixed (P1):** `customers.imported` / `customers.import_undone` did not match Activity group prefix `customer.` (`AuditMaskTests.EveryActionHasAGroup_AndADisplayName`). Renamed to `customer.imported` / `customer.import_undone` (`AuditActions.cs`) and updated the customers plan. Evidence: Application tests then PASS (636).
- **Fixed (test integrity):** read-only test lapsed a keyless shop (never locks). Attach a licence before lapse (`CustomerImportApiTests.AttachPlanAsync`). Undo keep-test scoped Ama by `BusinessId`.
- **Dismissed:** zip/xlsx reader only covers the first sheet with shared/inline/cached values. Documented in Import rules; formulas are not run. Corrupt files use `IMPORT_FILE_TYPE`.
- **Recorded (P3):** no live browser — C4 has no new page. Wizard is C5.
- **Out of scope:** Import wizard UI (C5), legal wording (C6), shop display P6, photos.

### Teardown
No `.cursor/ralph/` directory and no sentinel files were created. Postgres was already running; this run did not start or stop it. Backups: `~/.cache/needlebase-ci/backups/c4-import-20261208-095333`, `c4-import-fix-20261208-101408`, `c4-review-20261208-101941`. Slice committed `d138698`. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. Perf class A measured by the 5,000-row Api test. Notes: no browser (no page in C4); xlsx reader is first-sheet only by design. Next chunk: C5 (import wizard), only when the user asks.

## Iteration 1 — 8 Dec 2026 (C4 unpushed re-verify)

### Snapshot
Branch `PlanNameCatalogue` at `ee161b9`, ahead of `origin/PlanNameCatalogue` by 2: `d138698` Add customer spreadsheet import API; `ee161b9` Record Ralph Balanced review of the C4 slice. Working tree clean. Postgres `needlebase-postgres-1` Up on 5435. Commit authorized by the re-run loop. No product code change in this re-verify.

```
git log --oneline origin/PlanNameCatalogue..HEAD
ee161b9 Record Ralph Balanced review of the C4 slice.
d138698 Add customer spreadsheet import API.
```

`git diff --stat origin/PlanNameCatalogue...HEAD`: 23 files, +4874 / −17 (includes this log's prior C4 entry in the range after that commit).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:13.67) |
| Lint | PASS | `grep -ciE 'format\|lint' .github/workflows/ci.yml` → 0. Warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | Second full run `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; Domain 116, Application 636, Web 434, Mobile 466, Api 465 (2,117). First full run had 1 Api flake outside the slice (see below); isolated retry and second full suite passed |
| Perf | PASS (class A) | Import Api tests include `Five_thousand_row_commit_finishes_under_thirty_seconds`; import filter suite passed in the re-run. `find . -iname '*Bench*'` empty |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read commit/undo idempotency (`CustomerImportService.cs:189-197`); Grep `InTransactionAsync` / `LockCustomerImport` / `BatchSize` | — | Second commit returns stored result; commit/undo use one transaction + advisory lock |
| 2 Edge cases | PASS | Application import rules tests in full suite (636) | — | Empty/too-big/file-type covered in `CustomerImportRulesTests` (suite green) |
| 3 Security | PASS | Grep sync stamp, AuditCapture, consent; Api tailor/other-shop/read-only paths in suite | — | `CustomerImport` not in sync list (`ApplicationDbContext.cs:737`). No AuditCapture case. No consent writes in import service. `Path.GetFileName` (`CustomerImportRules.cs:197`). Role via `PaymentRules.CanManage` (`CustomerImportService.cs:704`) |
| 4 Senior | PASS | Migration present; audit codes `customer.imported` / `customer.import_undone` (`AuditActions.cs:16-19`); no UI files in `d138698` | — | Activity group prefix matches. Wizard remains C5 |
| 5 UI | N/A | `git diff cbf7b03..d138698 --name-only` → no `.cshtml`/`.xaml`/`.razor` | — | API-only slice |

### Findings
- **Fixed:** none. No P0/P1 in the unpushed C4 range.
- **Dismissed:** first-suite failure `StaffApiTests.TailorOfflineCreate_PastNew_ForSomeoneElse_IsSavedAsNew_AndReportedAsConflict` ("order not in pull", `QueryCountTests.cs:193`). Outside C4. Isolated re-run with import tests: 10/10 PASS. Second full suite: Api 465/465 PASS. Treated as flake, not a C4 defect.
- **Recorded (P3):** no live browser — still no import page (C5).
- **Out of scope:** C5 wizard, C6 legal, photos, P6; the sync/staff flake above.

### Teardown
No `.cursor/ralph/` directory. Postgres left running. Backup of this log before append: `~/.cache/needlebase-ci/backups/c4-reverify-20261208-102754`. No product files edited. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS on the unpushed C4 commits; no open P0/P1; no code change. Note: one out-of-slice Api flake on the first suite run, cleared on retry. Next chunk: C5, only when the user asks.


## Iteration 1 — 8 Dec 2026 (C5 import wizard)

### Snapshot
Branch `PlanNameCatalogue`. Working tree was the uncommitted C5 wizard (Import page, API client, Index link, Web tests, skills). Commit authorized by this Ralph Balanced prompt. Postgres `needlebase-postgres-1` Up (not started by this run). Backup: `~/.cache/needlebase-ci/backups/c5-ralph-20261208-104500`.

```
git status --porcelain (start)
 M .cursor/skills/... (status docs)
 M src/NeedleBase.Application/Customers/CustomerImportRules.cs
 M src/NeedleBase.Web/Pages/Customers/Index.cshtml(.cs)
 M src/NeedleBase.Web/Services/INeedleBaseApi.cs
 M src/NeedleBase.Web/Services/NeedleBaseApi.cs
 M tests/NeedleBase.Web.Tests/...
?? src/NeedleBase.Web/Pages/Customers/Import.cshtml(.cs)
?? tests/NeedleBase.Web.Tests/CustomerImportPageTests.cs
```

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:16.16) after Session/401 fixes |
| Lint | PASS | `grep -ciE 'format\|lint' .github/workflows/ci.yml` → 0. Warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → exit 0; Domain 116, Application 636, Web 446, Mobile 466, Api 465 (2,129). Import page filter: 9/9 PASS |
| Perf | N/A (class B) | Wizard posts one multipart/JSON call per step; no *Bench* harness (`find . -iname '*Bench*'` empty). Api 5,000-row commit budget remains covered by C4 |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `Import.cshtml.cs`, `NeedleBaseApi.PreviewCustomerImportAsync`; ran CustomerImport page tests | P1: Cookie TempData cannot hold full check DTO (~549KB for 5,000 New rows). P1: FailUpload/Match/Check omitted 401→login | Session bags + `SlimCheck`/`SlimPreview`. Fail* now call `Fail(result)` on Unauthorized |
| 2 Edge cases | PASS | `Check_bag_keeps_problem_rows_only`; empty upload; missing bag; read-only; tailor | — | Empty file → FileTypeMessage. Missing bag → NotFound flash. Read-only POST blocked with plan sentence |
| 3 Security | PASS | Grep antiforgery RenderTests; role `CanSeePayments`; path EscapeDataString on problems; no secrets in diff | — | Tailor Forbid on template/problems. `RenderTests.Every_post_form` includes `/Customers/Import`. ImportId path-escaped |
| 4 Senior | PASS | Session already in Program.cs; skills status; Web FakeApi + MemorySession in Pages.With | — | No new package. Import UI rules updated for Session + slim bags |
| 5 UI | PASS | Read Import.cshtml; RenderTests Import_page_renders… | — | Step heading, labels above fields, alert role, table headers, nb-card. Chrome J11 still C6 |

### Findings
- **Fixed (P1):** Check bag in Cookie TempData would overflow (~549KB estimated for 5,000 rows). Moved bags to Session; store problem rows only (`Import.cshtml.cs` `SlimCheck` / `WriteBag`). Evidence: `Check_bag_keeps_problem_rows_only` asserts slim JSON < 2KB vs full > 100KB; 9 import tests PASS.
- **Fixed (P1):** Upload/match/commit/undo failures ignored 401 (`FailUpload` without `Fail`). Now redirect via `AppPageModel.Fail`. Evidence: `Expired_session_on_upload_sends_the_owner_to_sign_in`.
- **Dismissed:** StreamContent disposes the upload stream; page also `await using` — double dispose is safe for FormFile streams (no failure in upload tests).
- **Recorded (P3):** Chrome J11 with a real spreadsheet not run (C6). HttpClient timeout remains 30s for a large commit through the web.
- **Out of scope:** C6 legal/docs/J11, photos, P6, staff/expenses extras.

### Teardown
No `.cursor/ralph/` directory created. Postgres left running. Slice committed `b377698`. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build, lint, and test PASS; no open P0/P1. Notes: no live Chrome J11 (C6); perf class B without a web harness.

## Ralph Balanced — C6 slice (docs, legal flag, J11) — 8 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): 11 modified docs/skills on branch `PlanNameCatalogue` (HEAD `548de5c`). Slice: mark customers C1–C6 complete; flag import Privacy/Terms as PROPOSED in `docs/legal/README.md` (published three copies untouched); record J11 Chrome 33/33. No `src/` or test code. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/c6-docs-j11-20261208-105805/`, `c6-ralph-20261208-111757/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:45.39) |
| Lint | PASS | `.github/workflows/ci.yml` has 0 format/lint matches; warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | `dotnet test` Domain 116, Application 636, Web 446, Mobile 466, Api 465 (2,129) — all PASS |
| Perf | N/A (class C) | Docs/skills only; no Bench harness (`find . -iname '*Bench*'` empty). No hot path |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | `git diff`; grep stale C5/C6 phrasing across skills | P2: §9 said "Do not edit `docs/legal/`" while C6 correctly edits internal README | Fixed wording to published three copies only (`web-customers-plan.md` §9) |
| 2 Edge cases | PASS | Confirm published privacy/terms unchanged; J11 leftover customer query | — | `git status` only `docs/legal/README.md`; privacy-policy.md / terms-and-conditions.md clean. J11 phone UI not clicked (disclosed in journeys.md) |
| 3 Security | PASS | Diff secrets scan; legal apply check | — | No secrets in diff. Import Privacy/Terms remain PROPOSED; published pages not rewritten |
| 4 Senior | PASS | Status consistency across plans/phases/web/api skills; code-gaps P-4/P-10 | — | Status lines agree C1–C6 complete. Perf class C |
| 5 UI | N/A | Diff is markdown skills/docs only (`git diff --name-only` — no cshtml/xaml/css) | — | No UI files in slice |

### Findings
- **Fixed (P2):** `web-customers-plan.md` §9 over-broad "Do not edit `docs/legal/`" contradicted the intentional README flag. Now: flag in README; do not edit published three copies until sign-off.
- **Dismissed:** Stale "C6 not started" / "J11 not run" — none remain after slice (`grep` empty across skill set).
- **Recorded (P3):** Dev shop still has `J11 Client 002` (+233555722401) with 1 order from the journey keep-leg (`api/customers?q=J11`). Named smoke data; not product code.
- **Out of scope:** Photos, P6, staff/expenses extras; pre-existing code-gaps rows that still say Planned for already-built D1/OW/WC items.

### Teardown
No `.cursor/ralph/` directory created. Journey scripts remain under `/tmp/c6-j11/` (outside repo). Pre-existing Api on :5036 left running; Web from the slice run was already stopped. Postgres left running.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: J11 phone UI not clicked (sync pull + API order/undo instead); Unlimited stands in for Starter; import legal stays PROPOSED until sign-off; one named J11 customer left in dev DB.

## Ralph Balanced — S1 completion timestamps — 8 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): S1 working tree on `PlanNameCatalogue` (HEAD was `4edaba3`): Domain Order completion fields, migration `OrderCompletionTimes`, sync/dashboard/range report wiring, Team overview screen design in UI skills, tests. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/s1-team-overview-design-20261208-112500/`, `s1-completion-times-20261208-113000/`, `s1-ralph-20261208-113700/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:20.77) |
| Lint | PASS | `.github/workflows/ci.yml` has no format/lint step; warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | Domain 121, Application 637, Web 446, Mobile 466, Api 468 (2,138) — all PASS |
| Perf | N/A (class B) | Morning `TakeAsync` OrderBy column change and SetStatus write path; no `*Bench*` harness (`find` empty historically). No measurement |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `Order.SetStatus` / `ApplyCompletionTimes`; SyncService apply path; backfill SQL + psql invariants | P2: dashboard comment claimed null ReadyAt rows sort after stamped ones; code uses `ReadyAtUtc ?? DateModifiedUtc` | Sync push never writes ReadyAt from DTO (only `UpdateStatusAsync` → SetStatus). Backfill: 0 ReadyAt on non-Ready/Collected; 0 CollectedAt on non-Collected |
| 2 Edge cases | PASS | Domain tests; RangeReport average-days; psql backfill counts | P2: average days could go negative if CollectedAtUtc < CreatedAtUtc | Jump New→Collected leaves ReadyAt null (plan). Same-status Ready does not re-stamp. Cancel clears |
| 3 Security | PASS | `git diff` secrets grep; migration SQL static; tenancy on status API tests | — | Match was only test password fixture pattern (`Passw0rd!`). No injection in static backfill SQL. ReadyByUserId is assignee id string |
| 4 Senior | PASS | Migration Up/Down; SyncOrderDto optional trailing; LocalDbContext Ignore; skills/P-7 | — | Additive API/sync fields. Phone ignores columns. Perf class B, no harness → N/A |
| 5 UI | N/A | `git diff --name-only` — no cshtml/xaml/css; web-screens.md design docs only | — | S1 is data layer; overview page is S2–S4 |

### Findings
- **Fixed (P2):** `DashboardService.cs` ReadyAt comment aligned with `OrderBy(ReadyAtUtc ?? DateModifiedUtc)` (not “nulls after stamped”).
- **Fixed (P2):** `RangeReportCalculator.cs` clamps day delta with `Math.Max(0, …)` before averaging.
- **Dismissed:** Sync clients forging ReadyAtUtc — ApplyOrder only calls `UpdateStatusAsync` with Status; completion derived server-side (`SyncService.cs` statusChanged path).
- **Recorded (P3):** Backfill `ReadyByUserId` = current assignee (best effort); most Ready/Collected rows remain null assignee. ~1,123 Ready/Collected still null ReadyAt (no audit) — “Figures start from 22 Oct 2026”.
- **Out of scope:** S2–S4 Team overview page, P6, photos, E1; Range.cshtml does not yet surface Collected/AverageDays tiles.

### Teardown
No `.cursor/ralph/` directory created this run. Postgres `needlebase-postgres-1` left running (not started by this review). Slice committed `077287a`. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: perf class B unmeasured; ReadyByUserId backfill approximate; overview UI remains S2+.

## Ralph Balanced — S2 Team overview Right now + permissions — 8 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): S2 working tree on `PlanNameCatalogue` (HEAD was `3906d66`): Application `StaffTeamOverviewService`/`StaffTeamRules`, API `overview/now` + `permissions`, Web `/Staff/Overview`, Staff title link, Orders `assigned=unassigned`, tests + skill status. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/s2-team-overview-20261208-114500/`, `s2-docs-20261208-115500/`, `s2-ralph-20261208-121300/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:13.66 after fixes) |
| Lint | PASS | `.github/workflows/ci.yml` has no format/lint step; warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | Domain 121, Application 644, Web 447, Mobile 466, Api 471 (2,149) — all PASS |
| Perf | N/A (class B) | Right now loads open orders + line sums per shop (same shape as production workload); no `*Bench*` harness. No measurement |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `StaffTeamOverviewService`, Overview page model, StaffController routes | — | `justYou` clears people when solo; Unassigned first when count>0; Tailor 403 via policy + page `CanSeeStaff` |
| 2 Edge cases | PASS | Api Overview tests; deactivated staff; Starter Finished path | — | Deactivated omitted from Right now (by design); orders still assigned to leavers stay off Unassigned until reassigned (Staff page still shows open counts) |
| 3 Security | PASS | `git diff` secrets grep; Authorize policies; Razor `@` encoding | — | No secrets. `RequireManagerOrOwner` on both endpoints; `AllowWhenReadOnly` kept. Names rendered encoded |
| 4 Senior | PASS | DI registration; FakeApi stubs; route `permissions` vs `{userId}`; skills mark S2 | P2: no RenderTests for `/Staff/Overview` | Fixed: `Team_overview_renders_for_owner_and_refuses_a_tailor`. Perf class B → N/A |
| 5 UI | PASS | Read Overview.cshtml + site.css team cards; compare Insights table cells | P2: Person was `<th data-label>` but `.nb-table--cards` only labels `td::before` | Fixed: Person (and cells) use `td role="cell" data-label=…` (`Overview.cshtml:71`) |

### Findings
- **Fixed (P2):** Mobile card table Person column used `th` so `data-label` never showed (`Overview.cshtml:71` now `td role="cell"`).
- **Fixed (P2):** Added `RenderTests.Team_overview_renders_for_owner_and_refuses_a_tailor` — owner Right now + permissions + Finished stub, Starter Finished upsell, Tailor forbidden, Staff title link.
- **Dismissed:** Work stuck on deactivated assignees missing from Right now — design: "Deactivated people are not on Right now"; Staff list still shows open assigned counts.
- **Dismissed:** `NextDue` earliest including overdue — covered by Api test (`today.AddDays(-2)`); card still shows overdue count separately.
- **Recorded (P3):** Right now materialises all open orders in memory (mirrors Production workload); large shops unmeasured.
- **Out of scope:** S3 Finished + CSV, S4 balance bars, P6, photos, E1.

### Teardown
No `.cursor/ralph/` directory created this run. Postgres `needlebase-postgres-1` left running (not started by this review). Slice committed `7deca24`. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: perf class B unmeasured; Finished is stub/upsell until S3; orphaned leaver assignments stay off Right now by design.

## Ralph Balanced — S3 Team overview Finished + CSV — 8 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): S3 working tree on `PlanNameCatalogue` (HEAD was `de73e55`): Application Finished DTOs/rules/service, API `overview/finished` + `finished.csv`, Web Finished period UI + CSV handler, tests + skill status. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/s3-finished-20261208-135553/`, `s3-ralph-20261208-141031/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:03:03.92) |
| Lint | PASS | `.github/workflows/ci.yml` has no format/lint step; warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | Domain 121, Application 646, Web 447, Mobile 466, Api 475 (2,155) — all PASS |
| Perf | N/A (class B) | Finished loads Ready/Collected rows in the Accra window + line sums; no `*Bench*` harness. No measurement |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `StaffTeamOverviewService.GetFinishedAsync`, Overview page model, StaffController CSV | P2: CSV fail-redirect used unset `FinishedPreset` (`Overview.cshtml.cs` OnGetCsvAsync) | Named presets correctly win over stale from/to; credit via `ReadyByUserId`; former = inactive/missing membership |
| 2 Edge cases | PASS | Api finished tests; `TryResolveFinishedPeriod` unit tests; malformed date check | P2: non-blank malformed `from`/`to` previously became nulls → silent this-month on API | Empty period empty copy; ≤12 months rejected; Tailor 403 before deactivate |
| 3 Security | PASS | `git diff` secrets grep; `RequireManagerOrOwner` + `OfficeTools`; Razor encoding | — | No secrets (CancellationToken noise only). Starter `OFFICE_TOOLS_NOT_ALLOWED`. CSV audited. Staff names are expected Owner/Manager PII |
| 4 Senior | PASS | DI already registered; DocumentResponses BOM CSV; FakeApi + skills S3 | P2 High UX: period only in `nb-no-print` form so print lacked dates | Fixed print period + `nb-print-clean`. Perf class B → N/A |
| 5 UI | PASS | Read Overview.cshtml vs web-screens Finished; compare Orders `nb-print-clean` | P2: print period + plain table; assert period title + print-clean in RenderTests | Upsell path unchanged; `FinishedOnTime` naming avoids Razor `On*` handler trap |

### Findings
- **Fixed (P2):** Print-visible period via `StaffTeamRules.PeriodLabel` / `nb-section-title` and `nb-print-clean` on Finished table (`Overview.cshtml`).
- **Fixed (P2):** `OnGetCsvAsync` sets `FinishedPreset` from `TryResolveFinishedDates` before redirect (`Overview.cshtml.cs`).
- **Fixed (P2):** API rejects non-blank malformed dates with `STAFF_FINISHED_RANGE_INVALID` (`StaffController.TryParseFinishedDates`); test `Overview_finished_rejects_malformed_dates`.
- **Dismissed:** Always showing “Figures start from…” when any Ready exists — informative for partial backfill; design allows the note when history is incomplete.
- **Recorded (P3):** Finished materialises Ready/Collected rows for the window in memory (same class as Right now / Production); large shops unmeasured.
- **Out of scope:** S4 balance bars, P6, photos, E1; Privacy PROPOSED staff-performance line unchanged.

### Teardown
Removed `.cursor/ralph/` session artifact created this run. Postgres `needlebase-postgres-1` left running (not started by this review). Slice committed `82ccb35`. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: perf class B unmeasured; Figures-start note shown whenever earliest Ready exists; S4 balance still open.

## Ralph Balanced — S4 Team overview workload balance — 8 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): S4 working tree on `PlanNameCatalogue` (HEAD was `3c184c5`): Application `AveragePieces`/`IsBusy`/`BarPercent`, DTO fields, Web Workload section + `ShowBalance` OfficeTools gate, SVG bars, Reassign links, tests + skill status. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/s4-balance-20261208-142548/`, `s4-docs-20261208-142740/`, `s4-ralph-20261208-143854/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (00:02:30.10) |
| Lint | PASS | `.github/workflows/ci.yml` has no format/lint step; warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | Domain 121, Application 647, Web 447, Mobile 466, Api 476 (2,157) — all PASS |
| Perf | N/A (class B) | Right now already loads open orders + piece sums; S4 adds O(n) Busy stamps + one cached subscription read for `ShowBalance`. No `*Bench*` harness. No measurement |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `StaffTeamOverviewService.GetNowAsync`, `StaffTeamRules` Busy/Bar, Overview model | — | `JustYou` returns empty + AveragePieces 0; Busy stamped after average; `ShowBalance` fail-closed when status null (`Overview.cshtml.cs:147-150`) |
| 2 Edge cases | PASS | `StaffTeamRulesTests.Balance_average_busy_and_bar_percent`; Api Busy test; zero/exact-1.5× checks | — | Exactly 1.5× is not Busy (`pieces > avg * 1.5`); BarPercent 0 when pieces≤0 or max≤0; Unassigned included in mean (by design) |
| 3 Security | PASS | `git diff` secrets grep; OfficeTools gate; Razor `@` + SVG width from int | — | No secrets (CancellationToken/AccessToken noise only). Balance UI Workshop+ only; API Busy flag is derived from pieces Owner/Manager already see. CSP-safe SVG (no inline width styles) |
| 4 Senior | PASS | Additive DTO defaults; FakeApi stub; RenderTests Starter/Workshop; skills mark S4 | — | Perf class B → N/A. Helpers not named `On*` (Razor handler trap). Status via cached `ExpenseWeb.StatusAsync` |
| 5 UI | PASS | Read Overview.cshtml balance block vs web-screens; print.css `.nb-no-print` | P3: bars scale to max person, average is text + Busy | Design: bars + Busy + Reassign; print keeps piece counts, hides bars/links (`Overview.cshtml:182-187`) |

### Findings
- **Fixed:** none this iteration (slice already green under gates; no P0/P1/P2 High).
- **Dismissed:** API returns `IsBusy`/`AveragePieces` on Starter — web hides balance without OfficeTools; flag adds no new PII beyond Right now pieces.
- **Dismissed:** Owner with 0 pieces dilutes average — Right now lists all active members; Busy uses that shop mean (plan: "shop average").
- **Recorded (P3):** Horizontal bars are relative to the busiest person (`BarPercent`); "vs average" is conveyed by the Team average note and Busy (>1.5×), not a bar marker at the mean (`StaffTeamRules.cs:160-179`).
- **Recorded (P3):** Journey J12 (staff review) not run.
- **Out of scope:** P6 shop display, photos, E1 expenses extras; Privacy PROPOSED staff-performance line unchanged.

### Teardown
No `.cursor/ralph/` directory created this run. Postgres `needlebase-postgres-1` left running (not started by this review). Slice committed `eff0e21`. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: perf class B unmeasured; bars vs max (Busy vs average); J12 not run.

## Ralph Balanced — E1 Expenses extras (range + CSV + print) — 8 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): E1 working tree on `PlanNameCatalogue` (HEAD was `e4bd988`): Application From/To + ByMonth + CsvAsync, API `api/expenses.csv` + range bind, Web custom dates / Print / CSV / Spent by month, tests + skill status. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/e1-ralph-20261208-150723/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (post-fix 00:02:28.27) |
| Lint | PASS | `.github/workflows/ci.yml` has no format/lint step; warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | Domain 121, Application 647, Web 450, Mobile 466, Api 477 (2,161) — all PASS |
| Perf | N/A (class B) | List/CSV/ByMonth are filtered reads; ByMonth materialises window rows then groups in memory. No `*Bench*` harness. No measurement |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read ExpenseService TryFilter/Csv/ByMonth, ExpensesController, Index model | P2: ForExpense fell through ExpenseFilterInvalid to save title (`ApiProblems.cs:146`) | Custom from/to wins over month; voided excluded from totals/ByMonth; CSV uses same filter not one page |
| 2 Edge cases | PASS | Api range/CSV test; web bad-range RangeError; ReportRules.TryResolveRange | — | >24 months → 400; malformed/partial dates fail; ByMonth caps custom ranges at 12 months ending at `to` |
| 3 Security | PASS | `git diff` secrets grep; RequireStaff + AccessAsync + OfficeTools; CsvCell formula guard | — | No secrets. Starter CSV → `EXPENSES_NOT_ALLOWED` (plan before OfficeTools). Notes only on Owner/Manager path. BOM + formula guard via DocumentResponses/CsvWriter |
| 4 Senior | PASS | Additive ExpenseListResponse fields; DocumentAudit; FakeApi DownloadDocument; skills E1 | Perf class B → N/A | Lapsed shop may GET CSV; accountant-pack expenses.csv unchanged |
| 5 UI | PASS | Read Index.cshtml vs web-screens Expenses extras; RenderTests print/CSV/by-month | P3: button label "Custom dates" vs design table "Apply" | Print/CSV when rows + OfficeTools (same as Orders); `nb-no-print` / `nb-print-clean`; Spent by month in `<details>` |

### Findings
- **Fixed (P2):** `ExpenseFilterInvalid` → title "Check the filter" and default detail mentions dates (`ApiProblems.cs`, `RecordErrorMessages.cs`); Api + Application tests assert title/detail.
- **Dismissed:** Print/CSV hidden when current page has 0 rows — matches Orders (`Index.cshtml:11`) and design "when there are rows".
- **Dismissed:** Starter CSV code is `EXPENSES_NOT_ALLOWED` not `OFFICE_TOOLS_NOT_ALLOWED` — AccessAsync runs first by design (web-screens / web-plan E1).
- **Recorded (P3):** ByMonth loads matching window rows into memory before grouping (`ExpenseService.ByMonthAsync`); large shops unmeasured.
- **Recorded (P3):** Custom-range submit button copy is "Custom dates"; design table also lists "Apply".
- **Out of scope:** P6 shop display, photos, Privacy PROPOSED download line unchanged.

### Teardown
No `.cursor/ralph/` directory created this run. Removed `/tmp/e1-ralph-backup-path.txt` pointer only. Postgres `needlebase-postgres-1` left running (not started by this review). Slice committed `59b1c9f`. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: perf class B unmeasured; ByMonth in-memory group; Custom dates vs Apply wording.

## Ralph Balanced — P6 Shop display — 8 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): P6 working tree on `PlanNameCatalogue` (HEAD was `946b1d4`): Domain `DisplayToken`, Application `ShopDisplayService`/`Rules`/DTOs, Api display-tokens + anonymous board + rate limit, Web Settings + TV page + `shop-display.js`, migration `DisplayTokens`, tests + skill status. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/p6-ralph-20261208-154744/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → exit 0, `Build succeeded. 0 Warning(s) 0 Error(s)` (post-fix 00:02:23.70) |
| Lint | PASS | `.github/workflows/ci.yml` has no format/lint step; warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | Domain 121, Application 651, Web 454, Mobile 466, Api 481 (2,173) — all PASS |
| Perf | N/A (class B) | Board: three counts + capped joins; each poll `Touch` SaveChanges. No `*Bench*` harness. No measurement |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `ShopDisplayService`, `ProductionController`, `shop-display.js`, WriteGuard | P1: revoke POST blocked when read-only (`SubscriptionWriteGuard`) vs design “list and revoke still work”; P2: poll kept running after switched-off | Create uses tenancy filter; board uses `IgnoreQueryFilters` + `BusinessId` predicate; empty `UserId` would throw on Create (authenticated path always has id) |
| 2 Edge cases | PASS | Api create/revoke/plan/isolation/bad-token + new read-only test; Rules hash/cap tests | — | Cap 5; Workshop → `SHOP_DISPLAY_NOT_ALLOWED`; Ready can also appear in Due/Overdue when due matches (by design sections) |
| 3 Security | PASS | `git diff` secrets grep; AllowAnonymous board; hash-only storage; Razor `@` + JS `escapeHtml` | — | No secret literals. Token in query string is the designed secret. FakeApi/`AccessToken` noise only. Cross-shop revoke → 404 |
| 4 Senior | PASS | Additive migration + unique `TokenHash`; FakeApi stubs; skills mark P6 built; Protect in SetPlanAsync for lapse | Perf class B → N/A | Create stays write-guarded; revoke `[AllowWhenReadOnly]`; audit create/revoke via `IAuditLog` (Touch not change-captured) |
| 5 UI | PASS | Read Settings/Display cshtml vs web-screens; RenderTests antiforgery/`data-nb-confirm`/no inline style | — | Upsell Workshop; one-time URL panel; TV `_DisplayLayout` no sidebar; CSP-safe script file |

### Findings
- **Fixed (P1):** `[AllowWhenReadOnly]` on `RevokeDisplayToken` (`ProductionController.cs`) so a lapsed Production shop can switch off a TV; Api test `ReadOnly_shop_can_revoke_but_not_create`.
- **Fixed (P2):** `shop-display.js` `clearInterval` in `showOff` so polling stops after switched-off (design: stop polling).
- **Dismissed:** Anonymous Display vs `AuthorizeFolder("/")` — `[AllowAnonymous]` on `DisplayModel` + `ShopDisplayRenderTests` GetAnonymousAsync returned 200 with board HTML.
- **Dismissed:** TokenRefreshHandler without cookie — skips bearer when unauthenticated (`TokenRefreshHandler.cs:50-52`); Api board is AllowAnonymous.
- **Recorded (P3):** Board GET writes `LastUsedAt` every poll (60s); unmeasured write amplification.
- **Recorded (P3):** Concurrent create can race past the active-count cap (no transactional serialisation).
- **Out of scope:** Order photos; Privacy PROPOSED shop-display line unchanged (not published).

### Teardown
No `.cursor/ralph/` directory created this run. Postgres `needlebase-postgres-1` left running (not started by this review). Slice committed `334e037`. This log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: perf class B unmeasured; LastUsed Touch on poll; create-cap race.


## Ralph Balanced — Landing polish + Sideload OTA — 9 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): mixed working tree on `PlanNameCatalogue` (HEAD `c4c3a90`): (A) landing Index/css/js + LandingPageTests; (B) OTA UpdateNetwork/Rollout/Manifest/Policy/AppUpdateService/UpdatePage/Prompter, Api MobileUpdateFeed+Metrics, update-manifest.sh, android-release.md, AppUpdateTests/MobileUpdateFeedTests. Commit authorization: granted by the Ralph prompt. Backups: `~/.cache/needlebase-ci/backups/ota-ralph-20261209-084849/` (+ prior implement backup `ota-improvements-20261209-083445/`). Postgres `needlebase-postgres-1` already on 5435 (not started/stopped by this review). Split into two product commits (landing, then OTA) then this log.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → `Build succeeded. 0 Warning(s) 0 Error(s)` (~2m34s; one transient NETSDK1047 until Mobile restore settled) |
| Lint | PASS | `.github/workflows/ci.yml` has no format/lint step; warning gate is `-warnaserror`: 0 warnings |
| Test | PASS | Domain 121, Application 651, Web 454, Mobile 473, Api 482 (2,181) — all PASS; `test-scripts.sh` 84 passed |
| Perf | N/A (class B) | OTA check/prefetch not a measured hot path; landing scroll reveal is client-only. No `*Bench*` harness |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read AppUpdateService/UpdatePolicy/MobileUpdateFeed/UpdatePage; `dotnet test` AppUpdate+Feed | P2: UpdatePage metered “download on mobile data” when APK already ready | Gate acquire/release on check vs prefetch WaitAsync(0); Required ignores rollout |
| 2 Edge cases | PASS | AppUpdateTests network/rollout/prefetch/last_error; Feed metrics stale/unavailable; script `--rollout` | — | rollout 0/100; empty ConnectionProfiles → metered; IsReadyToInstall size-only (install re-hashes) |
| 3 Security | PASS | `git diff` secrets grep; landing.js no innerHTML/eval; feed asset URL still requires `https://api.github.com/` | — | Fixture “token” in Feed tests only; anonymous update feed unchanged (by design); SHA-256 rollout bucket not a secret |
| 4 Senior | PASS | DI metrics singleton; schema unchanged + optional rolloutPercent; docs/scripts/tests aligned | P2: IsReadyToInstall XML said “hash-verified” but only size | Perf class B → N/A; LogInformation on every cache hit (P3 noise) |
| 5 UI | PASS | UpdatePage copy paths; landing reveal/focusin/reduced-motion tests | P2 metered copy when ready (fixed) | Landing: no hero `data-lp-reveal`; CSP-safe external landing.js |

### Findings
- **Fixed (P2):** `UpdatePage.cs` — skip metered “download on mobile data” copy when `IsReadyToInstall` (ready → size / Install now only).
- **Fixed (P2):** `AppUpdateService.cs` — `IsReadyToInstall` docs match size-on-disk behaviour; install path still verifies hash/signers.
- **Dismissed:** Prefetch + ShowAsync double PrefetchInBackground — second WaitAsync(0) no-ops while gate held; silent failures by design.
- **Dismissed:** Landing `innerHTML` XSS — grep found no innerHTML/eval/document.write in `landing.js`.
- **Recorded (P3):** MobileUpdateFeed `LogInformation` on every fresh cache hit may be chatty under many devices.
- **Recorded (P3):** `IsReadyToInstall` does not hash; wrong-size-matching corrupt file could briefly show Install now until DownloadAndInstall rejects.
- **Out of scope:** Google Play IAU; delta/split APKs.

### Teardown
No `.cursor/ralph/` directory created this run. Postgres left running. Slice commits: landing then OTA; this log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: perf class B unmeasured; feed cache-hit log volume; size-only ready check.

## Ralph Balanced — Re-verify unpushed landing + OTA — 9 Dec 2026
Iteration 1 (re-verify). Snapshot: clean working tree on `PlanNameCatalogue`; unpushed `3e2e94e` (landing), `77069ad` (OTA), `af3ad83` (prior REVIEW_LOG). Commit authorization: re-verify may commit REVIEW_LOG only; product code left unchanged (slice clean). Backup: `~/.cache/needlebase-ci/backups/ota-reverify-20261209-085844/`. Postgres `needlebase-postgres-1` already on 5435 (not started/stopped).

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → `Build succeeded. 0 Warning(s) 0 Error(s)` (~2m32s) |
| Lint | PASS | `-warnaserror` warning gate; no separate CI lint → 0 warnings |
| Test | PASS | Domain 121, Application 651, Web 454, Mobile 473, Api 482 (2,181); `test-scripts.sh` 84 passed |
| Perf | N/A (class B) | No `*Bench*` harness; OTA/landing not measured |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | `git show 77069ad` AppUpdateService/UpdatePolicy; UpdatePage ready/metered paths | none new | Prior P2 ready/metered + IsReadyToInstall docs present in committed tree |
| 2 Edge cases | PASS | Read UpdatePolicy rollout/Required; Feed stale/unavailable path | none new | Prior P3 size-only ready still recorded |
| 3 Security | PASS | secrets grep on `origin/PlanNameCatalogue...HEAD`; landing.js sink grep | none | Fixture token params; no innerHTML/eval |
| 4 Senior | PASS | Feed metrics + DI still wired; tests green | none new | Prior P3 cache-hit LogInformation noise |
| 5 UI | PASS | UpdatePage ready vs metered branches; landing reveal (committed) | none new | — |

### Findings
- **Fixed:** none (product code unchanged this re-verify).
- **Dismissed / carried:** same as prior landing+OTA review; no new P0/P1.
- **Open (P3 residual):** feed cache-hit log volume; size-only `IsReadyToInstall`.
- **Out of scope:** Play IAU; delta APKs.

### Teardown
No `.cursor/ralph/` created. Postgres left running. Product commits untouched; this log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — gates PASS; no open P0/P1; residuals unchanged from prior review.

## Ralph Balanced — Production SMTP deploy wiring — 15 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): mixed working tree on `PlanNameCatalogue` (HEAD `78a60da`). Slice: `.github/scripts/iis-deploy/WebDeploy.psm1`, `.github/scripts/test-iis-deploy.ps1`, `.github/workflows/release.yml`, `docs/ci-cd.md` (write `Email__*` from `EMAIL_HOST`/`EMAIL_USERNAME`/`EMAIL_PASSWORD` into the site package). Out of slice (left unstaged): `NeedleBase.Infrastructure.csproj` Identity 10.0.15→10.0.16, `NeedleBase.Web.Tests.csproj` +`Microsoft.Bcl.Cryptography` 11.0.0-rc.3, untracked `scripts/load/`. Commit authorization: granted by the Ralph prompt; **commit withheld** (build gate FAIL). Backup: `~/.cache/needlebase-ci/backups/ralph-email-deploy-20261215-091730/`. Postgres `needlebase-postgres-1` was Exited; this review started it (5432 accepting). No `.cursor/ralph/` directory.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | FAIL | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → `Build FAILED. 0 Warning(s) 4 Error(s)` (~3.45s). All four `NU1903` on transitive `Microsoft.Bcl.Cryptography` 10.0.2, GHSA-jhxf-6qff-p2jg, in Web, Api, Infrastructure, Api.Tests — not in the slice files |
| Lint | FAIL | Same command is the warning gate; NU1903 treated as errors. No separate CI format step |
| Test | BLOCKED | No `--no-build` suite after a failed restore. In-slice: `docker … powershell:latest` → `iis-deploy: 76 passed, 0 failed`. `.github/scripts/test-scripts.sh` → `84 passed, 0 failed` (local WARN: pwsh missing, iis-deploy skipped there) |
| Perf | N/A (class C) | Deploy-time PowerShell writes env into `web.config`. No `*Bench*` harness; not a request hot path |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `Get-ApiServerEnvironment` WebDeploy.psm1:154-208; release.yml:555-586; docker iis-deploy tests | none in slice | All-or-none email matches Api `EmailOptions.IsConfigured`; empty GitHub secret → omit (test `email omitted by default`) |
| 2 Edge cases | PASS | test-iis-deploy.ps1:127-135 (spaces stripped, default 587, half-set, port 99999, From fields) | none blocking | Password groups `abcd efgh ijkl mnop` → `abcdefghijklmnop` (line 187 `-replace '\s'`) |
| 3 Security | PASS | Grep mask/write; GHSA lookup; csproj diffs | Out-of-slice NU1903 / dirty RC pin | Password written to `web.config` same allow-list pattern as JWT/DB; `::add-mask::` on `Email__Password` and `Email__Username` (release.yml:576-577); log prints **keys** only (line 586) |
| 4 Senior | PASS | ci-cd.md secrets table; PackageEnvironmentAllowList; detect-changes maps iis-deploy → web | P2 docs said “production” only | Perf class C; WhatsApp still unwired (documented) |
| 5 UI | N/A | `git diff --stat` — no cshtml/xaml/css/js | — | Portal Forgot password already built; this slice is deploy config |

### Findings
- **Fixed (P2):** `docs/ci-cd.md:66` — EMAIL secrets “Where” is `repo or production` (repository Actions secrets work; `production` environment secrets also work). Deploy reads `secrets.EMAIL_*`.
- **Dismissed:** XML injection via App Password — `SetAttribute('value', …)` on `XmlElement` (WebDeploy.psm1 Set-PackageEnvironment).
- **Dismissed:** Half-configured SMTP starting the Api — deploy throws `Set all of EMAIL_HOST, EMAIL_USERNAME and EMAIL_PASSWORD, or none.` (`WebDeploy.psm1:191-193`); tests `half email refused`.
- **Open (out of slice, blocks gates):** `NU1903` / GHSA-jhxf-6qff-p2jg on `Microsoft.Bcl.Cryptography` 10.0.2 (affected ≤10.0.15, patched **10.0.16**). Dirty `Web.Tests` pin of `11.0.0-rc.3` is in the 11.0.0 affected range (patched 11.0.1) and must not be committed. Dirty Identity `10.0.16` bump is also out of this slice.
- **Open (P3):** EMAIL_HOST is not hostname-validated (operator already has GitHub secret write).
- **Out of scope:** `scripts/load/`; MonsterASP outbound SMTP; live `emailEnabled` until this ships to `main`.

### Teardown
No `.cursor/ralph/` created or left. Postgres `needlebase-postgres-1` left running (started by this review). Slice **not committed**. REVIEW_LOG appended only. Not pushed. Unrelated dirty csproj and `scripts/load/` untouched.

### Status
**BLOCKED** — mandatory build/lint FAIL on NU1903 (CVE-2026-128145) outside the slice; no P0/P1 in the SMTP wiring; commit withheld until the Bcl.Cryptography pin (10.0.16, not the 11 RC) is a separate change and the Release build is green.

## Ralph Balanced — Package pin + production SMTP deploy — 15 Dec 2026
Iteration 1 (second loop). Snapshot (`git status --porcelain` / `git diff --stat`): mixed tree on `PlanNameCatalogue` (HEAD was `78a60da`). Dirty: pin csprojs (Bcl 10.0.16 + Identity.EF 10.0.16), SMTP deploy files, this REVIEW_LOG, untracked `scripts/load/`. Commit authorization: granted by the Ralph prompt. Backup: `~/.cache/needlebase-ci/backups/ralph-smtp-pin-20261215-093000/`. Postgres `needlebase-postgres-1` Up (left running; this loop did not start/stop it). No `.cursor/ralph/`. Split: pin commit then SMTP then this log.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → `Build succeeded. 0 Warning(s) 0 Error(s)` (`Time Elapsed 00:02:25.34`) |
| Lint | PASS | Same warning gate; no separate CI format step; 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` Domain 121, Application 651, Web 454, Mobile 473, Api 482 (2,181). `docker … powershell:latest` `test-iis-deploy.ps1` → `iis-deploy: 76 passed, 0 failed`. `.github/scripts/test-scripts.sh` → `84 passed, 0 failed` (WARN: local pwsh missing; iis-deploy skipped in that wrapper) |
| Perf | N/A | Pin: class C (restore/audit, not request hot path). SMTP: class C (deploy-time `web.config` write). No `*Bench*` files (`Glob **/*Bench*` → 0) |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `Get-ApiServerEnvironment` WebDeploy.psm1:184-207; release.yml:563-584; docker iis-deploy 76 passed | none blocking | All-or-none email (`:192`); omitted when secrets empty |
| 2 Edge cases | PASS | test-iis-deploy email tests (spaces, default 587, half-set, port 99999, From) | none blocking | `$emailPass = ($EmailPassword -replace '\s', '').Trim()` `:187` |
| 3 Security | PASS | `dotnet list … package --vulnerable --include-transitive` Infrastructure: none; mask keys in release.yml:576-577; no `11.0.0-rc` in csproj | P3 mixed Identity 10.0.16 vs JwtBearer/EF 10.0.15 | Password to `web.config` same allow-list as JWT; log prints keys not values |
| 4 Senior | PASS | ci-cd.md EMAIL table; PackageEnvironmentAllowList `:233`; Identity bump with Bcl pin so gates stay green | P3 mixed 10.0.15 remaining | Stay on net10 line (not 11 RC) |
| 5 UI | N/A | `git diff --stat` — csproj + deploy scripts + docs; no cshtml/xaml/css/js | — | Portal Forgot password already built |

### Findings
- **Fixed (P1/P2, pin `7d69c64`):** `NeedleBase.Infrastructure.csproj:14` `Microsoft.Bcl.Cryptography` `10.0.16` (and Api, Web, Api.Tests, Web.Tests) — NU1903 GHSA-jhxf-6qff-p2jg on transitive 10.0.2. `:16` `Microsoft.AspNetCore.Identity.EntityFrameworkCore` `10.0.16` — NU1902/NU1903 GHSA-47j5-f64q-w7xc / GHSA-fq9x-gv3c-8fxr. Did not commit 11.0.0-rc.3 (grep `11.0.0-rc` → no matches).
- **Fixed (P2, SMTP `ca535f4`):** `WebDeploy.psm1:184-207` + allow-list `:233`; `release.yml:563-584` `secrets.EMAIL_*` + `::add-mask::` on `Email__Password`/`Email__Username`; `docs/ci-cd.md` “repo or production”. Tests: `email env written`, `email on with default port`, `half email refused`.
- **Dismissed:** XML injection via App Password — `SetAttribute('value', …)` on `XmlElement`. Half SMTP config starting Api — deploy throws `:192`.
- **Open (P3):** `JwtBearer` still `10.0.15` (`Infrastructure.csproj:15`) while Identity.EF is 10.0.16; EF Design still 10.0.15. EMAIL_HOST is not hostname-validated (operator has GitHub secret write).
- **Out of scope:** untracked `scripts/load/`; MonsterASP outbound 587; live `emailEnabled` until merge to `main` + Release.

### Teardown
No `.cursor/ralph/` created or left. Postgres left running. `scripts/load/` left untracked. Slice commits `7d69c64` then `ca535f4`; this log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: mixed 10.0.15 remaining packages; EMAIL_HOST not hostname-validated; production Forgot password still off until deploy.

## Ralph Balanced — JwtBearer/EF Design 10.0.16 + EMAIL_HOST check — 15 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): `PlanNameCatalogue` HEAD `5958191`. Dirty: Infrastructure/Api csproj (JwtBearer + EF Design 10.0.16), `WebDeploy.psm1` hostname regex, `test-iis-deploy.ps1` (+2 checks). Untracked `scripts/load/` left out. Commit authorization: granted. Backup: `~/.cache/needlebase-ci/backups/ralph-p3-align-20261215-104000/`. Postgres `needlebase-postgres-1` Up About an hour (not started/stopped). No `.cursor/ralph/`. Split: pin `c218bad` then host `043db89` then this log.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → `Build succeeded. 0 Warning(s) 0 Error(s)` (`Time Elapsed 00:02:44.81`) |
| Lint | PASS | Same warning gate; no separate CI format step; 0 warnings |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` Domain 121, Application 651, Web 454, Mobile 473, Api 482 (2,181). `docker … powershell:latest` `test-iis-deploy.ps1` → `iis-deploy: 78 passed, 0 failed` |
| Perf | N/A (class C) | Package patch + deploy-time host regex. No `*Bench*` (`Glob **/*Bench*` → 0) |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read WebDeploy.psm1:194-198; git diff; iis-deploy 78 | none blocking | Host check only after all-or-none; `smtp.gmail.com` still accepted |
| 2 Edge cases | PASS | Tests scheme `smtp://…` and `smtp.gmail.com:587`; regex vs `h` single-label | P3 IPv6/IDN/trailing-dot refused | Consecutive dots fail the regex (no extra test) |
| 3 Security | PASS | git diff; NuGet 10.0.16 exists for JwtBearer and EF Design | none in slice | Operator still chooses the host; check blocks scheme/port/path/userinfo |
| 4 Senior | PASS | sln -warnaserror; Identity.EF already 10.0.16 | P3 remaining 10.0.15 OpenApi/Mvc.Testing/Application EF | Stay on net10 line |
| 5 UI | N/A | `git diff --stat` — csproj + psm1 + tests; no cshtml/xaml/css/js | — | — |

### Findings
- **Fixed (P3, `c218bad`):** `Infrastructure.csproj:15` JwtBearer `10.0.16`; `:17` EF Design `10.0.16`; Api `NeedleBase.Api.csproj` EF Design `10.0.16`.
- **Fixed (P3, `043db89`):** `WebDeploy.psm1:196-198` hostname regex; tests `email host with scheme refused`, `email host with port refused`.
- **Dismissed:** Path/userinfo separately — `:` `/` `@` fail the same regex (`^[A-Za-z0-9]…$`).
- **Open (P3):** OpenApi, Mvc.Testing, Application EF, Mobile Sqlite still 10.0.15. IPv6 SMTP hosts and raw IDN refused.
- **Out of scope:** `scripts/load/`; live `emailEnabled` until merge to `main` + Release.

### Teardown
No `.cursor/ralph/` created or left. Postgres left running. `scripts/load/` left untracked. Not pushed.

### Status
**COMPLETE WITH NOTES** — gates PASS; no open P0/P1. Notes: remaining 10.0.15 packages; IPv6/IDN hosts refused.

## Ralph Balanced — Register terms checkbox — iteration 1 — 15 Dec 2026

### Discovery
- Repo: `/home/helmut/Documents/My Projects/NeedleBase`
- Branch: `PlanNameCatalogue`
- Slice: WT register terms (web `[Range(typeof(bool))]` + mobile `TwoWay`); EMAIL_FROM_NAME already `64349e2`
- Build/lint: `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (CI has no format step; lint = `-warnaserror`)
- Test: `dotnet test NeedleBase.sln -c Release --no-build`
- Runtime: `needlebase-postgres-1` Up 4 hours (`localhost:5435`); JBR present; no `pwsh` used
- Commit auth: yes (RALPH BALANCED prompt: `commit: authorized`)
- Projects: Web, Mobile, Web.Tests, Mobile.Tests

### Snapshot
```
cmd: git status --porcelain
out: M Register.cshtml(.cs), RegisterPage.xaml, FreeUpgradePage.cs, LegalPagesTests, LicensePageTests, PasswordToggleViewModelTests; ?? scripts/load/
cmd: git diff --stat
out: 7 files changed, 49 insertions(+), 5 deletions(-) (cshtml later identical to HEAD after dropping dead data-val-required)
```

### Pass ledger
| pass | state | tools | findings | dismissals |
|------|-------|-------|----------|------------|
| 1 Bugs | PASS | Read Register.cshtml.cs:67-89; jquery.validate.js:1543; unobtrusive.js:384-388; git diff | P1 Range on bool; P2 data-val-required skipped on checkboxes | Mobile has no Range; VM `if (!AcceptTerms)` is C# |
| 2 Edge | PASS | LicensePageTests Register_without_terms; LegalPages GET HTML | none | No-JS: OnPost still refuses unticked |
| 3 Security | PASS | grep Range(typeof(bool)); terms still not on API DTO | none | Direct `POST /api/auth/register-business` still skips terms (pre-existing, documented client gate) |
| 4 Senior | PASS | class C; sln -warnaserror; Api retest | first sln test flake then 482/482 | Test lives in PasswordToggleViewModelTests (name mismatch, P3) |
| 5 UI/UX | PASS | Read Register.cshtml:83-89; RegisterPage.xaml:233-239; validation.md terms gate | copy unchanged; square still the only tick target on phone | Label links still open Terms/Privacy |

### Gate state table
| gate | state | command | tail |
|------|-------|---------|------|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` 00:02:29.54 |
| Lint | PASS | same `-warnaserror` | `0 Warning(s)` |
| Test | PASS | sln `--no-build` then Api re-run | Domain 121, Application 651, Web 455, Mobile 474, Api 482 (2,183). First sln: Api 1 fail `TailorOfflineCreate_PastNew_ForSomeoneElse` (`QueryCountTests.cs:193` "order not in pull"); same test then Api 482/482 PASS |
| Perf | N/A | class C (auth form, not hot path); no `*Bench*` harness | — |

### Findings
**Fixed (P1, `8657bd0`):** `Register.cshtml.cs:67-73` — removed `[Range(typeof(bool), "true", "true")]` so jQuery `range` no longer compares checkbox `"true"` to min `"True"` and block a ticked submit. Server `OnPost` still uses `AgreeTermsMessage` (`Register.cshtml.cs:84-88`).
**Fixed (P2):** Dropped `data-val-required` on the checkbox (`Register.cshtml`) after `jquery.validate.unobtrusive.js:384-388` (`adapters.add("required")` skips `input[type=checkbox]`). GET HTML must not claim a client required rule. `LegalPagesTests` asserts `name="Input.AcceptTerms"` and `DoesNotContain("data-val-range")`.
**Fixed (P2/precaution):** `RegisterPage.xaml:235` and `FreeUpgradePage.cs:71` `Mode=TwoWay` (MAUI CheckBox default is already TwoWay).
**Dismissed:** Phone does not use jQuery Range; same copy is `RegisterViewModel.cs:183-186` after `AcceptTerms` is false.
**Open:** none in-slice P0/P1.
**Out-of-scope:** `scripts/load/`; `QueryCountTests.cs:193` flake on first sln run; API register without terms (existing design); WhatsApp/CreateOrder CheckBox bindings.

### Teardown
No `.cursor/ralph/` created. Postgres left running. `scripts/load/` left untracked. Not pushed.

### Status
**COMPLETE WITH NOTES** — gates PASS; no open P0/P1. Notes: first Api run flake (`TailorOfflineCreate_PastNew_ForSomeoneElse`); terms test sits in `PasswordToggleViewModelTests`; client terms check is server round-trip (unobtrusive skips checkbox `required`).

## Ralph Balanced — In-process API HttpContext isolation — 16 Dec 2026
Iteration 1. Snapshot (`git status --porcelain` / `git diff --stat`): branch `PlanNameCatalogue`, HEAD `41f9da4`; slice: M `src/NeedleBase.Api/Hosting/EmbeddedApi.cs` (+6), untracked `src/NeedleBase.Api/Hosting/IsolatedHttpContextAccessor.cs` (38) and `tests/NeedleBase.Web.Tests/InProcessHttpContextIsolationTests.cs` (93); out of slice left untracked `scripts/load/`. Commit authorization: granted by the Ralph prompt. Runtime: `needlebase-postgres-1` was Exited; started with `docker compose up -d` (localhost:5435), left running. JBR present (`/opt/android-studio/jbr`). No `.cursor/ralph/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → `Build succeeded. 0 Warning(s) 0 Error(s)`, `Time Elapsed 00:02:39.31` |
| Lint | PASS | Same `-warnaserror` warning gate; no separate CI format/lint command (grep `.github/workflows`/`README.md` found only release `--format` args); `git diff --check` exit 0 |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build --logger "console;verbosity=minimal"` → Domain 121, Application 652, Web 456, Mobile 474, Api 484 (2,187), 0 failed. Targeted `InProcessHttpContextIsolationTests`: FAIL without registration (`Expected: OK / Actual: InternalServerError`), PASS restored (`1 passed`) |
| Perf | N/A (class C) | No material impact: same per-request AsyncLocal get/set and holder allocation as built-in accessor (`IsolatedHttpContextAccessor.cs:14-36`); singleton registration once at startup (`EmbeddedApi.cs:65`). `find ... -iname '*Bench*'` → empty |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | Read `EmbeddedApi.cs:53-68`, `IsolatedHttpContextAccessor.cs:12-37`, `InProcessApiHandler.cs`, `InProcessHttpContextIsolationTests.cs:48-91`, `TokenRefreshHandler.cs:49-63`; disabled-accessor repro | Slice closes P1 401 chain: shared static accessor cleared Web context, so later parallel calls skipped bearer token | Registration wins over `AddHttpContextAccessor` TryAdd (`DependencyInjection.cs:28`); test fail/pass proves it |
| 2 Edge | PASS | `InProcessHttpContextIsolationTests.cs:58-64` (4 parallel nested calls); setter null/clear path `IsolatedHttpContextAccessor.cs:21-30` | P3 stale test comment at `InProcessHttpContextIsolationTests.cs:27` says sign-in page requested though test only calls health | Null/cleared context matches built-in holder semantics; request disposal path exercised by test |
| 3 Security | PASS | `git diff --name-only`; secret grep on slice files; read `IsolatedHttpContextAccessor.cs` | none | No secrets/tokens stored; no auth/JWT policy change; fixes cross-host HttpContext bleed rather than weakening checks; test uses test-only key and loopback invalid DB |
| 4 Senior | PASS | Release build `-warnaserror`; full solution tests; no csproj/DTO/schema changes; bench find | none | Perf class C; no new dependencies/config; small hosting-local test |
| 5 UI/UX | N/A | `git status --porcelain` / path list: only `.cs` hosting + test files | — | No cshtml/xaml/css/js touched |

### Findings
- **Fixed (P1, High, commit `145fe11`):** `src/NeedleBase.Api/Hosting/EmbeddedApi.cs:65` + `src/NeedleBase.Api/Hosting/IsolatedHttpContextAccessor.cs:12-37` — embedded Api uses its own `AsyncLocal` accessor, so nested `/api` calls cannot overwrite/clear the Web request `HttpContext`; later parallel calls keep the signed-in user/bearer token. Regression test `tests/NeedleBase.Web.Tests/InProcessHttpContextIsolationTests.cs:86`.
- **Dismissed:** missing `AddHttpContextAccessor` override — `DependencyInjection.cs:28` uses `AddHttpContextAccessor()` (TryAdd), existing registration wins; test fails without line 65 and passes with it.
- **Dismissed:** setter clears shared holder in child flow — per-instance `AsyncLocal` bounds mutation to the Api host; matches built-in holder pattern (`IsolatedHttpContextAccessor.cs:19-31`).
- **Open (P3):** `tests/NeedleBase.Web.Tests/InProcessHttpContextIsolationTests.cs:27` comment mentions sign-in page but test only requests `/api/health/live`; cosmetic, no behavior impact.
- **Out of scope:** untracked `scripts/load/` left untouched and uncommitted.

### Teardown
No `.cursor/ralph/` created or left. Temp backup `/tmp/opencode/ralph-embeddedapi.bak` removed by trap (`backup removed` verified). `needlebase-postgres-1` started this run and left running on 5435. `scripts/load/` left untracked. Slice commit `145fe11`; this log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: P3 stale comment in new test; perf class C (no material impact, no benchmark harness).

## Ralph Balanced — Re-verify unpushed HttpContext isolation commits — 16 Dec 2026
Iteration 1 (re-verify unpushed). Snapshot (`git branch -vv` / `git status --porcelain` / `git diff --stat origin/PlanNameCatalogue..HEAD`): branch `PlanNameCatalogue`, ahead 2 of `origin/PlanNameCatalogue`: `145fe11` (slice) and `98d48c7` (log). Unpushed diff: `EmbeddedApi.cs` +6, `IsolatedHttpContextAccessor.cs` 38, `InProcessHttpContextIsolationTests.cs` 93, `REVIEW_LOG.md` +33. Working tree only `?? scripts/load/` (out of slice, untouched). Commit authorization: granted (re-verify commits log only; product code unchanged). Runtime: `needlebase-postgres-1` Up on 5435 (left running); JBR present. No `.cursor/ralph/`.

### Gate state
| Gate | State | Evidence |
|---|---|---|
| Build | PASS | `JAVA_HOME=/opt/android-studio/jbr dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` → `Build succeeded. 0 Warning(s) 0 Error(s)`, `Time Elapsed 00:02:19.52` |
| Lint | PASS | Same `-warnaserror` warning gate; no separate CI format/lint command; `git diff --check` exit 0 |
| Test | PASS | `dotnet test NeedleBase.sln -c Release --no-build` → Domain 121, Application 652, Web 456, Mobile 474, Api 484 (2,187), 0 failed. Disabled-registration repro: targeted `InProcessHttpContextIsolationTests` FAIL (`Expected: OK / Actual: InternalServerError`); restored full Web suite 456/456 includes the test PASS |
| Perf | N/A (class C) | Same per-request AsyncLocal get/set and holder allocation as built-in accessor (`IsolatedHttpContextAccessor.cs:14-36`); singleton registration once at startup (`EmbeddedApi.cs:65`); `find ... -iname '*Bench*'` empty |

### Pass ledger
| Pass | State | Tools | Findings | Dismissals |
|---|---|---|---|---|
| 1 Bugs | PASS | `git diff origin/PlanNameCatalogue..HEAD -- src tests`; read `EmbeddedApi.cs:53-68`, `IsolatedHttpContextAccessor.cs:12-37`, `InProcessHttpContextIsolationTests.cs:48-91`, `TokenRefreshHandler.cs:49-63`; disabled-accessor repro | none new; existing slice still closes P1 401 chain | Registration wins over `AddHttpContextAccessor` TryAdd (`DependencyInjection.cs:28`); repro fail/pass proves |
| 2 Edge | PASS | `InProcessHttpContextIsolationTests.cs:58-64` (4 parallel nested calls); setter null/clear `IsolatedHttpContextAccessor.cs:21-30` | P3 stale test comment carried at `InProcessHttpContextIsolationTests.cs:27` | Null/clear semantics match built-in holder; request lifecycle covered by passing test |
| 3 Security | PASS | `git diff --stat origin/PlanNameCatalogue..HEAD`; secret grep (`password|secret|api[_-]?key`) on slice sources/tests | none | No secrets/tokens stored; no auth/JWT policy or dependency changes; removes cross-host context bleed |
| 4 Senior | PASS | Release build `-warnaserror`; full sln tests; no csproj/DTO/schema changes; bench find | none | Perf class C; no new dependencies/config; regression test is hosting-local |
| 5 UI/UX | N/A | `git diff --stat` / status: only `.cs` hosting + test + log | — | No cshtml/xaml/css/js touched |

### Findings
- **Fixed:** none new this iteration; verified existing P1 fix in unpushed `145fe11` (`EmbeddedApi.cs:65`, `IsolatedHttpContextAccessor.cs:12-37`, `InProcessHttpContextIsolationTests.cs:86`).
- **Dismissed:** missing `AddHttpContextAccessor` override — TryAdd at `DependencyInjection.cs:28`; test fails with line 65 disabled and passes restored.
- **Dismissed:** setter clears child-flow holder — per-instance `AsyncLocal` bounds mutation to Api host (`IsolatedHttpContextAccessor.cs:19-31`).
- **Open (P3):** `tests/NeedleBase.Web.Tests/InProcessHttpContextIsolationTests.cs:27` comment mentions sign-in page although test only calls health endpoint; cosmetic.
- **Out of scope:** untracked `scripts/load/` left untouched.

### Teardown
No `.cursor/ralph/` created or left. Temp backup `/tmp/opencode/ralph-reverify.bak` removed by trap (`backup removed` verified). `needlebase-postgres-1` left running on 5435. `scripts/load/` left untracked. Product commits `145fe11` untouched; this re-verify log committed separately. Not pushed.

### Status
**COMPLETE WITH NOTES** — build/lint/test PASS; no open P0/P1. Notes: P3 stale test comment; perf class C.
