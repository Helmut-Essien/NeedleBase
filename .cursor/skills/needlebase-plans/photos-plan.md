# Order photos — implementation plan (plan step 7c)

**Status: plan written and decisions accepted 1 Dec 2026, not started.** Single source of truth for photos. Other skills only point here. Do not start coding until the user asks; check §15 "Still to verify before building" first. Before chunk 1, write the phone and web photo screens into the UI skills against the current phone and desktop layout. §5.5, §6 and §9 stay the product decisions; they are not yet that screen design. See [web-plan.md](web-plan.md) "Screen design before a chunk". Follow [standing-rules.md](../standing-rules.md) and the [add-entity checklist](../needlebase-domain/SKILL.md#add-entity-checklist-single-source). Legal wording in §10 is **PROPOSED, not applied**.

Why: the Terms and landing page sell photos as a Workshop/Production feature (landing shows "Coming soon: photos", `LandingSalesInfo.cs`). Plans SKILL says don't sell Workshop or Production until 7c works. Photos help a tailor, seamstress or dressmaker remember the style a customer asked for, the fabric they brought and what was handed over, which cuts down "this is not what I ordered" arguments.

## 1. Decisions (user, 1 Dec 2026; all decided — the user accepted every recommendation)

| # | Decision | Status |
|---|----------|--------|
| D1 | Storage is **Cloudflare R2** (S3-compatible, private bucket). | Decided |
| D2 | Photos attach to **orders only**: style references, fabric, fittings, finished work. | Decided |
| D3 | **No customer profile photo at all.** `Customer.PhotoRef` stays unused (see §2.4). | Decided |
| D4 | Photo shrunk on the phone before upload: long edge **1,280 px**, JPEG (quality ~80), about **150–300 KB**. | Decided 1 Dec 2026 |
| D5 | Per order: **5** photos on Workshop, **10** on Production. | Decided 1 Dec 2026 (caps kept); numbers live in `PlanCatalog` |
| D6 | Per shop total: **2 GB** Workshop, **10 GB** Production. | Decided 1 Dec 2026 (caps kept); numbers live in `PlanCatalog` |
| D7 | Free and Starter: **no photos**. Upsell: "Photos come with Workshop". | Decided 1 Dec 2026 |
| D8 | At a cap: can't add more; existing photos stay visible; the message names the limit. Deleting frees space. | Decided 1 Dec 2026 |
| D9 | Downgrade or lapsed licence: existing photos stay viewable, no new ones (same as other plan limits). | Decided 1 Dec 2026 |
| D10 | Cost note: R2 about **$0.015 per GB-month**, **free egress**, about **10 GB-month free**. From memory — **re-check Cloudflare's current R2 pricing before launch.** | Decided; price **to verify** (§15) |
| D11 | Keyless and complimentary (Unlimited) shops get **Production's caps**: 10 photos per order, 10 GB per shop (cost guard). | Decided 1 Dec 2026 |
| D12 | `Customer.PhotoRef` left **dormant** in 7c; removed in a later clean-up release (§2.4). | Decided 1 Dec 2026 |
| D13 | R2 bucket in Cloudflare's **EU jurisdiction**, if the account offers it (matches the database in Europe). | Decided 1 Dec 2026; availability to verify (§15) |
| D14 | **No web upload** in 7c (web is view + delete). Later item, out of scope. | Decided 1 Dec 2026 |
| D15 | R2 access through the **AWS S3 SDK (`AWSSDK.S3`)** on the API server for presigning, HEAD and delete. No hand-rolled signing. | Decided 1 Dec 2026 |
| D16 | **"Share to WhatsApp"** button in the photo viewer (Android share sheet, tap-to-send) as optional **chunk 11**, after 7c ships. | Decided 1 Dec 2026 |
| D17 | **Photo files not in the export** download in 7c (metadata only). ZIP export is a later item, out of scope. | Decided 1 Dec 2026 |
| D18 | **No weekly backup copy** of photos for now (Postgres backups cover metadata only). | Decided 1 Dec 2026 |
| D19 | **Tailors delete only photos they added**; Owner and Manager can delete any photo. | Decided 1 Dec 2026 |
| D20 | Presigned URLs issued by the API (R2 secrets never on the phone or web); photos are deletable (not append-only); photos never go into receipts, PDFs or emails. | Decided 1 Dec 2026 (part of the accepted plan) |

All rows above are decided; the user accepted every recommendation on 1 Dec 2026 ("go with your recommendations").

## 2. Product scope

**In:** take a photo or pick one from the phone's gallery on Order detail; up to the plan's per-order cap; optional short caption (e.g. "Style from Instagram", "Fabric", "Finished"); thumbnail strip on Order detail (phone and web); full-screen viewer with swipe; delete; works offline (saved on the phone, uploaded later); plan gating, caps and usage meter; shop and account deletion remove the files.

**Not in scope (now):** customer profile photos (D3); web upload (D14); Share to WhatsApp (optional chunk 11, D16); photos on measurements, payments or expenses; video; drawing/annotating; web upload (web is view + delete only, §6); photos in receipts/PDF/email; automatic WhatsApp of photos; AI/background removal; photo files inside the "Save a copy" / export download (metadata only, §7); Free plan photos.

### 2.1 Plan gating

Existing flags already in `Application/Licensing/PlanCatalog.cs`: `PlanEntitlements.Photos` (Workshop, Production, Unlimited = true) and `ExtraPhotoStorage` (Production, Unlimited). Plan: keep `Photos` as the gate and **replace the bool `ExtraPhotoStorage` with two numbers** so caps are data, not code branches:

| Field (new on `PlanEntitlements`) | Starter | Workshop | Production | Unlimited (keyless/complimentary) |
|-----|---------|----------|------------|-----------|
| `Photos` (exists) | false | true | true | true |
| `MaxPhotosPerOrder` (int?) | 0 | 5 | 10 | 10 (D11) |
| `MaxPhotoStorageBytes` (long?) | 0 | 2 GB (2,147,483,648) | 10 GB | 10 GB (D11) |

`ExtraPhotoStorage` is removed (its only meaning was "more storage"); update `PlanCatalogTests`. Trial key → Starter (no photos); unknown plan → Starter (fail closed), as today.

| Shop | Photos |
|------|--------|
| Workshop, Production, keyless/complimentary | Add, view, delete within caps |
| Starter, trial, unknown plan | API 403 `PHOTOS_NOT_ALLOWED`; phone/web show the upsell, no add button. Existing photos from an earlier Workshop period stay **viewable** (D9) |
| Free (phone only) | No photo section at all except a small upsell line on Order detail; no table rows |
| Lapsed / read-only | View only. Add/delete blocked by `SubscriptionWriteGuard` (API 403 `SUBSCRIPTION_READ_ONLY`) and `LocalSubscriptionGate.IsReadOnly` on the phone |
| R2 not configured on the server | API 503 `PHOTOS_UNAVAILABLE`; phone keeps photos waiting; web hides the section ("Photos aren't available right now.") — same pattern as SMTP-off for email |

`SubscriptionStatusDto` gains `CanPhotos`, `MaxPhotosPerOrder`, `PhotoStorageBytesMax`, `PhotoStorageBytesUsed` (init props; old servers → defaults false/0 so old phones hide photos). Doc comments say "order photos".

**Upgrade/downgrade:** Starter → Workshop: add button appears after the next status refresh. Workshop → Starter: photos stay in R2 and the database, still pulled and viewable; new uploads refused; pending phone uploads stay "Waiting for the Workshop plan" (staff-only wording) until re-upgrade or the user deletes them. Production → Workshop over 2 GB: nothing deleted; adding refused with `PHOTO_STORAGE_LIMIT` until under the cap. Free → paid: Free can't take photos, so nothing to upload; still add `"OrderPhotos"` to `FreeUpgradeLocalService.RemapBusinessIdAsync`'s table list (defensive, like Expenses).

### 2.2 Roles

| Role | Add | View | Delete | Why |
|------|-----|------|--------|-----|
| Owner | any order | any order | any photo | runs the shop |
| Manager | any order | any order | any photo | same as payments/expenses (`PaymentRules.CanManage`) |
| Tailor | orders they can see (assigned, per domain rules) | orders they can see | **only photos they added** | the tailor at the table is the one who photographs the style and the finished garment; they must be able to fix a wrong shot, but must not remove the Owner's evidence |

`PhotoRules.CanAdd(role, order visible)`, `CanDelete(role, isOwnPhoto)`. Server checks visibility with the same query the order endpoints use (`AssignedToUserId` for Tailors). A Tailor who loses access to an order stops seeing its photos at the next pull (rows pruned locally; files removed from cache).

### 2.3 Language and formats

Plain words for tailors, seamstresses, dressmakers and fashion workshop owners (never "sewing shops"); UK spelling; GH₵ via `Money.Format`; dates `dd MMM yyyy`; sizes as "120 MB of 2 GB" (one decimal above 1 GB: "1.4 GB"). Exact strings in §9.

### 2.4 `Customer.PhotoRef` (decision D3)

Facts: `Customer.PhotoRef` (≤ 500, `FieldLimits.PhotoRef`) exists in Domain, EF, the server migration history, local SQLite (v1 schema), sync DTOs, `CustomerService`, `CustomerLocalService`, `SyncEngine`, and `AuditCapture` masks it. No screen sets it. Privacy §2 has a "Photo reference" bullet saying the screens can't take a photo.

**Decided (D12, 1 Dec 2026):** leave it **dormant** in 7c: no UI and no new code writes it; the server and sync keep accepting the field so older app versions don't break. Remove in a later clean-up release once every active phone is on a version without it (needs a server migration, local schema step and sync-DTO compatibility window). Update the Privacy "Photo reference" bullet when photos ship (§10). Also fix `needlebase-uiux/mobile-screens.md` Customers Add/Edit row, which still lists "optional photo" (doc drift from before D3).

## 3. Domain and database

### 3.1 `Domain/Entities/OrderPhoto.cs` (`Entity, IBusinessScoped`)

| Field | Type | Rule |
|-------|------|------|
| `Id` | string ULID (26) | client-generated on the phone; idempotency key; also the R2 object name |
| `BusinessId` | string (26) | tenant; fail-closed query filter |
| `OrderId` | string (26) | required; order of the same shop |
| `StorageKey` | string (≤ 200) | `b/{businessId}/o/{orderId}/{photoId}.jpg`; server-built, never from the client |
| `ThumbKey` | string (≤ 200) | `…/{photoId}_t.jpg` |
| `SizeBytes`, `ThumbSizeBytes` | int | > 0; full ≤ 1,048,576 (1 MB hard ceiling; normal 150–300 KB); thumb ≤ 131,072 |
| `Width`, `Height` | int | 1–4,096; long edge ≤ 1,280 after the phone resizes (server rejects > 2,048 as a sanity bound) |
| `ContentType` | string (16) | `image/jpeg` only |
| `Caption` | string? (≤ 120, `FieldLimits.PhotoCaption`) | `CleanText`, empty → null |
| `State` | string (16) | `Pending` (URLs issued, bytes not confirmed) → `Ready` (both objects verified). Only `Ready` rows sync to other devices |
| `TakenAtUtc` | DateTimeOffset | from the phone (clamped to now); shown as `dd MMM yyyy` |
| `CreatedByUserId` | string? (450) | server sets from the caller |
| `CreatedAtUtc`, `DateModifiedUtc` | DateTimeOffset | `SyncTime.Normalize` |
| shadow `SyncModifiedUtc`, `SyncTxId` | | same as other synced entities |

**Delete semantics (decision): real delete, not void.** Photos are not money records, may show a person, and the user wants deleting to free space. Delete = remove the row, write a `DeletedItem` tombstone (`SyncEntityType.OrderPhoto`) so other phones drop it in the existing deletes phase, and enqueue the two R2 objects for deletion (§4.6). Audit keeps "photo deleted" without the image. Idempotent: deleting an already-deleted id → 204.

Methods: `CreatePending(id, businessId, orderId, sizes, w, h, caption, takenAt, createdBy, utcNow)` (builds keys), `MarkReady(utcNow)` (idempotent), `SetCaption(caption, utcNow)` (only edit allowed). Shared `PhotoRules` in Domain/Application for limits (`MaxEdgePx = 1280`, `ThumbEdgePx = 320`, `MaxBytes`, `MaxThumbBytes`, `CaptionMax = 120`).

### 3.2 EF (`ApplicationDbContext`)

- `DbSet<OrderPhoto> OrderPhotos`; table `OrderPhotos`; max lengths from `FieldLimits`.
- Indexes: `(BusinessId, OrderId, CreatedAtUtc)`; `(BusinessId, State, CreatedAtUtc)` for the cleanup job; shared sync indexes by adding `typeof(OrderPhoto)` to the synced-type loop.
- FKs: Business cascade; Order **cascade at DB level is not enough** (R2 objects must go too) → order delete deletes photo rows in the service and enqueues R2 deletes (§4.5).
- Add `OrderPhoto => SyncEntityType.OrderPhoto` to the SaveChanges sync-type switch; `UPDATE "OrderPhotos" SET "SyncTxId" = …` in `BumpSyncEpochAsync`.
- New table `PhotoDeletions(Id, BusinessId, StorageKey, EnqueuedAtUtc, Attempts, LastError)` — the R2 delete outbox (not business-scoped filter; worker uses `IgnoreQueryFilters`).
- Migration `yyyyMMddHHmmss_OrderPhotos` (after `20261127084705_Expenses`): tables, indexes, `SyncTxId` column, trigger `trg_orderphotos_sync_tx` copied from the Expenses migration; `Down` drops them. Regenerate `migrations.sql` per `docs/deployment.md`.
- `AuditCapture`: `case OrderPhoto p`: Added (when Ready) → `photo.added` "Added a photo to order #ABCD1234"; Deleted → `photo.deleted` "Deleted a photo from order #ABCD1234". Captions are **masked** like notes (add `"Caption"` to the masked field list next to `"Notes", "Note", "PhotoRef", "Email"`). Image bytes and keys never logged.
- `AuthService.DeleteAccount.PurgeShopRecordsAsync`: delete `OrderPhotos` and `PhotoDeletions` rows **and** enqueue a prefix delete `b/{businessId}/` (§4.6).

### 3.3 Storage accounting

Used bytes = `SUM(SizeBytes + ThumbSizeBytes)` over the shop's `OrderPhotos` (Pending + Ready, so in-flight uploads reserve space). One indexed aggregate per request; no counter column to drift. Shown as `PhotoStorageBytesUsed`.

## 4. Application, API and R2

### 4.1 R2 access (decision: presigned URLs from the API)

- Bucket **private**, no public access, no `r2.dev` URL. R2 credentials (account id, access key id, secret, bucket) live only on the API server (`Photos:R2:*` config; GitHub `production` environment secrets → MonsterASP env vars; never in the repo, never on the phone or web).
- `Infrastructure/Photos/R2PhotoStorage` (`IPhotoStorage`): `PresignPut(key, contentType, contentLength, ttl)`, `PresignGet(key, ttl)`, `HeadAsync(key)`, `DeleteAsync(key)`, `DeletePrefixAsync(prefix)`. Library: **AWSSDK.S3** with `ServiceURL = https://{accountId}.r2.cloudflarestorage.com`, `AuthenticationRegion = "auto"` (Cloudflare documents this setup). Decided (D15); no hand-rolled signing.
- PUT URLs: 15 min TTL; **Content-Type and Content-Length signed** so the phone can't upload a different size or type. R2 has no POST-policy size range, so the server **verifies with HEAD** on `complete` and deletes anything that doesn't match.
- GET URLs: 10 min TTL, thumbnails and full size separately. URLs are never stored or logged.
- No CORS rules needed: the phone uses plain HTTP (not a browser) and the web uses `<img src>` (no CORS for simple image GETs). Add CORS only if web upload is ever added.
- `PhotosOptions.IsConfigured` false → every photo endpoint returns 503 `PHOTOS_UNAVAILABLE`; status DTO `CanPhotos` stays plan-based but phones show "Photos aren't available right now." on add.

### 4.2 Contracts (`Application/Contracts/Photos/PhotoDtos.cs`)

- `StartPhotoUploadRequest(Id, SizeBytes, ThumbSizeBytes, Width, Height, Caption?, TakenAtUtc)`
- `PhotoUploadTicket(Id, PutUrl, ThumbPutUrl, ExpiresAtUtc)` (headers to send: `Content-Type: image/jpeg`, exact `Content-Length`)
- `OrderPhotoDto(Id, OrderId, Width, Height, SizeBytes, Caption, TakenAtUtc, CreatedByName?, IsOwn, ThumbUrl?, FullUrl? (on request), CreatedAtUtc, DateModifiedUtc)`
- `OrderPhotosResponse(Items, int Max, int Count, long StorageUsed, long StorageMax)`
- `SetPhotoCaptionRequest(Caption?)`

### 4.3 Endpoints (`OrderPhotosController`, `[Authorize(Policy = "RequireStaff")]`, plan/role/tenant checks in `PhotoService`)

| Route | Does |
|-------|------|
| `POST api/orders/{orderId}/photos` | Start upload. Checks in order: R2 configured → plan `Photos` (`PHOTOS_NOT_ALLOWED` 403) → read-only (guard) → role/visibility (`PHOTOS_FORBIDDEN` 403) → order exists in shop (`PHOTO_ORDER_INVALID` 400) → sizes/dimensions (`PHOTO_INVALID` 400) → per-order count incl. Pending (`PHOTO_ORDER_LIMIT` 409) → shop bytes + this upload ≤ max (`PHOTO_STORAGE_LIMIT` 409). Creates the `Pending` row and returns a ticket. **Idempotent:** same id + same sizes → fresh URLs for the same keys (200); same id, different content → 409 `PHOTO_CONFLICT`; advisory lock on id like expenses. |
| `POST api/photos/{id}/complete` | HEAD both objects; size and type must match → `Ready` (sync-stamped, audited); missing → 409 `PHOTO_NOT_UPLOADED` (phone retries the PUT); mismatch → delete objects + row, 400 `PHOTO_INVALID`. Idempotent on Ready. |
| `GET api/orders/{orderId}/photos` | Ready photos (Owner/Manager any order; Tailor visible orders), each with a 10-min `ThumbUrl`; counts and storage for the meter. Allowed when read-only or downgraded (D9). |
| `GET api/photos/{id}/url?size=full|thumb` | Fresh presigned GET. |
| `PATCH api/photos/{id}` | Caption. Same delete rights. |
| `DELETE api/photos/{id}` | Owner/Manager any; Tailor own only (`PHOTOS_FORBIDDEN`); blocked when read-only. Row removed, tombstone, R2 deletes enqueued. 204, idempotent. |

`ApiProblems` + `RecordError` mappings; error codes in `Application/Contracts/Errors/PhotoErrorMessages.cs` with the copy from §9. Tenant safety: every query filtered by `CurrentBusinessId`; a photo id from another shop → 404, never 403 (no existence leak), as for payments.

### 4.4 Sync (server)

Bytes never travel through sync — only metadata.
- `SyncEntityType.OrderPhoto = "orderPhoto"` (joins `All` in chunk 4).
- `SyncOrderPhotoDto(Id, OrderId, Width, Height, SizeBytes, ThumbSizeBytes, Caption, TakenAtUtc, IsOwn?, CreatedAtUtc, DateModifiedUtc)` — user ids server-only; `IsOwn` computed per caller.
- **Pull:** new phase `PhaseOrderPhotos = 6` after expenses; `PhaseLast = PhaseOrderPhotos`; cursor key `"f"` (next unused letter; `x` is the cap, `z` expenses); `SyncCursor.CurrentVersion` stays 2 (old cursors lack the key). Only `Ready` rows. Skipped (and position reset) only when the Tailor can't see the order; **not** skipped on downgrade (D9: viewable). Deletes ride the existing deletes phase via `DeletedItem` tombstones (`TombstoneCleanupService` retention applies).
- **Push:** photos are **not** created or deleted through `SyncPush`; the phone uses the REST endpoints above from the sync engine (a two-step upload needs URLs and a confirm, which doesn't fit one push op). A stray `orderPhoto` push op → Failed `SYNC_PAYLOAD_INVALID`.
- Caption edits: REST `PATCH` from the phone's engine, last write wins by `DateModifiedUtc` (captions are low-stakes).

### 4.5 Order delete and other cascades

- Orders with payments or expenses can't be deleted (`ORDER_HAS_PAYMENTS` / `ORDER_HAS_EXPENSES`, existing). Photos **don't block** deletion (they're not money); `OrderService` delete (API and sync delete op) removes the order's photo rows, writes their tombstones and enqueues their R2 objects. Phone order-delete confirm adds "Its photos will be deleted too." when the order has photos.
- Customer delete follows existing rules (orders first); nothing extra.
- Shop close / Owner account delete: `PurgeShopRecordsAsync` + prefix delete (§4.6).
- Lapsed shops: photos follow the Terms' one-year hosted retention for lapsed paid shops — whatever job purges a lapsed shop's records must also enqueue its prefix (no such purge job exists yet; note in the retention work).

### 4.6 Background jobs (`Infrastructure/Photos/PhotoCleanupWorker : BackgroundService`)

- Drain `PhotoDeletions` (batch 100, exponential back-off, give up after 20 attempts → log error, keep row for manual review).
- Prefix deletes for closed shops (list + batch delete 1,000 keys per call).
- `Pending` rows older than 24 h: delete objects (if any) + row → frees the reservation; phone re-starts with the same id if it still has the file.
- Weekly orphan sweep (optional, chunk 9): list `b/` prefixes and delete objects with no row older than 48 h (catches crashes between PUT and complete-failure).
- Runs only when R2 is configured; single instance (MonsterASP runs one app instance today; add a Postgres advisory lock so a second instance can't double-run).

## 5. Phone (`Mobile.Data` + MAUI)

### 5.1 Capture pipeline (platform code, `Mobile/Platforms/Android/Photos/`)

1. **Pick or take:** MAUI `MediaPicker.CapturePhotoAsync` / `PickPhotoAsync`. Manifest today has only `INTERNET` and `ACCESS_NETWORK_STATE` and no `IMAGE_CAPTURE` query — add `<uses-permission android:name="android.permission.CAMERA" />` and a `<queries><intent><action android:name="android.media.action.IMAGE_CAPTURE" /></intent></queries>` entry. **Do not** add `READ_MEDIA_IMAGES` / `READ_EXTERNAL_STORAGE`: Google Play's Photo and Video Permissions policy restricts them to apps whose core purpose is media; use the system photo picker (verify which picker the MAUI `MediaPicker` uses on Android 13+ and older; on old Android without the picker, `ACTION_GET_CONTENT` needs no permission). minSdk is 24 (`SupportedOSPlatformVersion`).
2. **Decode safely:** read bounds first, then decode with `inSampleSize` so a 48 MP photo never loads full-size (OOM on 2 GB phones).
3. **Orientation:** read EXIF orientation (`AndroidX.ExifInterface`) and rotate the bitmap, because step 5 drops EXIF.
4. **Resize:** long edge 1,280 px (full) and 320 px (thumb), bilinear filter.
5. **Re-encode JPEG** (full q80, thumb q70). `Bitmap.Compress` writes no EXIF, so **GPS location, camera serial and time metadata are stripped** (privacy). Unit-test with a fixture JPEG carrying GPS tags: output has no APP1/EXIF segment.
6. Reject if full > 1 MB after encode (retry once at q65), or if the image is smaller than 200 px on the long edge ("This picture is too small to be useful.").
7. Save to `FileSystem.AppDataDirectory/photos/{businessId}/{photoId}.jpg` and `{photoId}_t.jpg` (app-private; not in the gallery; `allowBackup=false` already keeps it out of device backups).

Shared non-platform part (`Mobile.Data/Photos/PhotoProcessor` interface + rules) so the rules are unit-testable on net10.0.

### 5.2 Local data

- `LocalDbContext`: `DbSet<OrderPhoto>` mirror + local-only columns `LocalState` (`Waiting`, `Uploading`, `Uploaded`, `Failed`, `HeldByPlan`), `LocalPath`, `LocalThumbPath`, `CachedAtUtc`, `LastError`. Indexes `(BusinessId, OrderId)`, filtered `(LocalState) WHERE LocalState <> 'Uploaded'`.
- `LocalSchemaMigrator` **version 14** = `OrderPhotos` table + indexes (forward-only; v13 Expenses is the latest today).
- `IOrderPhotoLocalService`: `AddAsync(orderId, processed, caption)` (checks the local copy of caps from `LocalSubscriptionGate`: per-order count incl. waiting ones, storage estimate; Free/Starter → refuse with the upsell), `ListAsync(orderId)`, `DeleteAsync(id)` (local waiting photo → delete file + row, no server call; uploaded → queue delete), `SetCaptionAsync`, `PurgeHiddenAsync` (Tailor lost access), `RemoveFilesAsync` on sign-out.
- **Sign-out wipe:** `LocalDatabaseService.WipeAsync` deletes the database file only today — it must also delete `AppDataDirectory/photos/` (test it). Same for the Free-mode "start again" wipe.
- **Order delete on the phone:** removes local photo rows/files; server cascade handles the rest when the delete syncs.

### 5.3 Upload engine (inside `SyncEngine.RunAsync`, after pushes/pulls)

- For each `Waiting` photo whose order is known to the server (order synced first; otherwise wait): `POST …/photos` → PUT full + thumb (HttpClient, 60 s timeout each, no auth header on R2 URLs) → `POST complete` → `LocalState = Uploaded`.
- Retry: network errors / 5xx → stay `Waiting`, exponential back-off (30 s → 30 min); expired URL → start again with the same id (idempotent); `PHOTO_NOT_UPLOADED` → re-PUT.
- Refusals: `PHOTOS_NOT_ALLOWED` / `SUBSCRIPTION_READ_ONLY` → `HeldByPlan` (retried after the status changes); `PHOTO_ORDER_LIMIT` / `PHOTO_STORAGE_LIMIT` → `Failed` with the §9 message, user can delete it; `PHOTO_INVALID` → `Failed`; `PHOTOS_FORBIDDEN` → `Failed`.
- Only on Wi-Fi? **No** by default (photos are small); one at a time; pause when battery saver is on? not in v1.
- Deletes of uploaded photos: `DELETE api/photos/{id}` from the engine; 404 = done.
- Sync details (`SyncStatusViewModel`) lists waiting/failed photos: "Photo for order #ABCD1234 — Waiting to upload".

### 5.4 Viewing, cache and lazy loading

- Order detail requests thumbnails only for photos on screen; full size only in the viewer. Own photos show from the local file immediately (no network).
- Others' photos: fetch the presigned URL from `GET …/photos` (fresh when older than 8 min) and cache the bytes under `AppDataDirectory/photo-cache/`. **Cache cap 150 MB**, LRU eviction; own unsent photos are never evicted. "Clear photo cache" not needed in v1 (cache is bounded).
- Offline and not cached: grey tile with "Photo not on this phone yet" (no spinner forever).

### 5.5 Screens (MAUI, code-only pages like Expenses)

- **Order detail → "Photos" section** (below garments, above payments): heading "Photos (2 of 5)"; horizontal strip of 88 dp thumbnails; last tile "Add photo" (camera icon + label); tap → bottom sheet "Take photo" / "Choose from gallery" / "Cancel"; caption field optional ("What is this? e.g. Style, Fabric, Finished").
- **Upload badges on thumbnails (staff only):** "Waiting to upload", "Uploading…", "Couldn't upload — tap for details", "Waiting for the Workshop plan". Never shown to customers (photos never leave the app in v1).
- **Viewer** (`OrderPhotoViewerPage`): full screen, swipe between the order's photos, pinch-zoom, caption, "Added by Kofi · 12 Nov 2026", Delete (when allowed) with confirm "Delete this photo? It will be removed from every phone and the website." Buttons "Delete photo" / "Keep".
- **Empty state:** "No photos yet. Add the style, the fabric or the finished garment so everyone works from the same picture."
- **Limit states:** per-order cap → Add tile replaced by "5 of 5 photos" note + message in §9; storage cap → message in §9 + "See usage" link to More.
- **Free / Starter:** one line in place of the section: "Photos come with Workshop. See plans" (Free: opens landing plans like other "See plans" links; Starter: Owner sees "See plans", staff see "Ask the shop owner about the Workshop plan.").
- **Permission rationale** (before the Android camera prompt, once): "NeedleBase uses the camera only when you tap Take photo, to add a picture to this order." Denied → "Camera is off for NeedleBase. You can still choose a photo from the gallery, or turn the camera on in Settings." with "Open settings".
- **Accessibility:** each thumbnail `SemanticProperties.Description` = caption or "Photo 2 of 5, added 12 Nov 2026"; Add tile "Add photo to this order"; viewer announces position; 48 dp touch targets; no icon-only buttons; TalkBack order: heading → thumbnails → Add.
- **More → Usage:** "Photos: 120 MB of 2 GB used" bar for Owner/Manager (hidden for Tailor and on Free/Starter).

## 6. Web (Razor, HTTP-only to the API, strict CSP)

- `/Orders/Details`: "Photos" card with thumbnails (presigned `ThumbUrl`), click → full-size view (`/Orders/Photo/{id}` page with prev/next links, no JS needed) and "Delete photo" form for Owner/Manager (and Tailor own) with antiforgery + confirm checkbox "I understand this removes it from every phone". Hidden when read-only (delete) and when the API says `PHOTOS_UNAVAILABLE`.
- **CSP:** today `img-src 'self' data:` (`Web/Program.cs`). Add exactly the R2 endpoint origin `https://{accountId}.r2.cloudflarestorage.com` from config (no wildcard). Alternative: a Web proxy endpoint streaming bytes (keeps CSP tight but doubles traffic through MonsterASP) — not chosen.
- URLs expire in 10 min; page shows "Refresh the page to see the photos again." if an image fails to load (`onerror` is inline JS → not allowed; use a nonce'd script file or skip the message).
- Starter: card shows "Photos come with Workshop." with link to `/License` for the Owner.
- `/License` (Owner): "Photos: 120 MB of 2 GB used · up to 5 photos per order".
- No web upload in 7c (D14, out of scope; a later item).

## 7. Receipts, emails, WhatsApp, export

- **Not in receipts, PDFs or emails (decision).** Reasons: receipts are money documents and must stay small (~38 KB PDF) for WhatsApp; a photo may show the customer, and customer email consent covers status and receipts, not images; avoids sending private shop pictures to the wrong address.
- **WhatsApp:** none in chunks 1–10. Optional **chunk 11** (D16): a "Share to WhatsApp" button in the viewer using the Android share sheet with the local file (tap-to-send, the tailor chooses the chat; nothing automatic).
- **Export ("Save a copy" / paid export, `BusinessExportService`):** add `orderPhotos` metadata (id, order, caption, taken date, size) — no image files (size). Copy in export notes: "Photo files are not in this download." Photo files in the export are out of scope (D17); a ZIP export is a later item.

## 8. Plan gating, usage and upsell

- Server: `PhotoService` resolves plan via `IPlanAccess`/`PlanCatalog.Resolve`; caps from `PlanEntitlements`; read-only via the existing guard.
- Phone: `LocalSubscriptionGate.Current` gains the four fields; Free mode → photos off.
- Landing: remove "Coming soon: photos" (`LandingSalesInfo.cs`) only after J7 passes and the legal wording is applied (user sign-off). Workshop highlight can then say "Order photos (up to 5 per order)" and Production "More photo storage (10 per order, 10 GB)" — numbers only once the caps are final (no invented numbers).

## 9. Copy (exact strings)

| Key | Text |
|-----|------|
| Section | "Photos" · "Photos (2 of 5)" |
| Add | "Add photo" · sheet: "Take photo" / "Choose from gallery" / "Cancel" |
| Caption hint | "What is this? e.g. Style, Fabric, Finished" |
| Empty | "No photos yet. Add the style, the fabric or the finished garment so everyone works from the same picture." |
| Saved offline | toast "Photo saved on this device. It will upload when you're online." |
| Badges (staff only) | "Waiting to upload" · "Uploading…" · "Couldn't upload — tap for details" · "Waiting for the Workshop plan" |
| `PHOTOS_NOT_ALLOWED` | "Photos come with the Workshop and Production plans." (+ "See plans" for Owner) |
| `PHOTO_ORDER_LIMIT` | "This order already has 5 photos, the most your plan allows. Delete one to add another." (number from the plan) |
| `PHOTO_STORAGE_LIMIT` | "Your shop has used its 2 GB of photo space. Delete old photos to add new ones, or move to Production for 10 GB." (Production: "…its 10 GB of photo space. Delete old photos to add new ones.") |
| `PHOTOS_FORBIDDEN` | "You can only change photos on orders assigned to you." / delete: "Only the shop owner, a manager or the person who added it can delete this photo." |
| `PHOTO_INVALID` | "This picture couldn't be used. Try taking it again." |
| Too small | "This picture is too small to be useful." |
| `PHOTOS_UNAVAILABLE` | "Photos aren't available right now. Your photo is saved on this device and will upload later." |
| Read-only | existing "Your plan has ended…" text; photos stay visible |
| Delete confirm | "Delete this photo? It will be removed from every phone and the website." · "Delete photo" / "Keep" |
| Deleted | "Photo deleted." |
| Order delete note | "Its photos will be deleted too." |
| Not cached | "Photo not on this phone yet" |
| Camera rationale | "NeedleBase uses the camera only when you tap Take photo, to add a picture to this order." |
| Camera denied | "Camera is off for NeedleBase. You can still choose a photo from the gallery, or turn the camera on in Settings." |
| People hint (add sheet, small) | "Photograph the garment or fabric. Ask the customer first before taking a picture of them." |
| Usage | "Photos: 120 MB of 2 GB used" |
| Starter upsell | "Photos come with Workshop. See plans" · staff: "Ask the shop owner about the Workshop plan." |

## 10. Legal and compliance (PROPOSED, not applied — needs user sign-off, then lawyer review)

Order photos are **personal data** when they show a person (a customer in a fitting, a face) and may be business-confidential otherwise. Data stored in Cloudflare R2 (a US company; choose the R2 **EU jurisdiction** bucket if available for the account — matches the database being in Europe; D13, availability to verify).

**Privacy Policy (all three copies: `docs/legal/privacy-policy.md`, web `/Privacy`, MAUI `PrivacyPage`):**
- Replace the "Photo reference" bullet with: "**Order photos:** on the Workshop and Production plans, staff can add photos to an order, such as the style the customer wants, the fabric or the finished garment. Photos are shrunk on the phone and location details are removed before upload. They are stored privately with Cloudflare R2 and can be seen only by staff of that workshop who can see the order. A photo may show a customer; staff should ask the customer first. Photos are deleted when a member of staff deletes them, when the order is deleted, or when the shop is closed or the Owner deletes their account."
- Sharing list: add "with **Cloudflare** (R2 storage), which stores order photos for the workshop".
- Uses: add "store order photos the workshop adds".
- Retention: add "Order photos are kept until deleted as above, or for one year after a paid shop's licence lapses, like other shop records."
- Remove "The current app screens do not include a way to take or upload a customer photo" sentence (and the test that asserts it, `LegalPagesTests`).

**Terms (three copies):** "Business Data" definition: add "order photos"; third-party list: add "**Cloudflare** (R2 storage) for order photos"; acceptable use: "You must have the right to upload each photo and, where it shows a person, their permission. Do not upload photos unrelated to orders."

**Play Store Data safety form:** Photos and videos → Photos: **collected**, not shared with third parties for their own use (processor only), purpose "App functionality", optional (user-initiated), encrypted in transit, deletable (in app + account deletion URL). Camera permission declared; no media-read permission.

**Data Protection Commission (Act 843):** the controller registration should list photographs among the data categories and Cloudflare among processors/overseas transfers. Still open: registration not confirmed (last note 12 Nov 2026).

**Lawyer review flag:** consent for photographing customers, overseas storage, retention period.

## 11. Ops

- **R2 setup:** one bucket `needlebase-photos` (staging: `needlebase-photos-dev`), private, EU jurisdiction if offered, API token scoped to that bucket with Object Read & Write only. No public domain. No CORS. Lifecycle: abort incomplete multipart uploads after 1 day (defensive; we use single PUTs).
- **Secrets:** `Photos__R2__AccountId`, `Photos__R2__AccessKeyId`, `Photos__R2__SecretAccessKey`, `Photos__R2__Bucket` in the GitHub `production` environment (G3, not yet created) → deployed to MonsterASP env vars; user-secrets locally; never committed. `docs/production-config.md` gets the keys; `ProductionConfigTests` checks they're required when `Photos:Enabled=true`.
- **Cost model (prices to re-check):** storage $0.015/GB-month after 10 GB free; Class A (PUT) ~$4.50 per million after 1 M free; Class B (GET) ~$0.36 per million after 10 M free; egress free. Worst case per shop at cap: Workshop 2 GB ≈ $0.03/month, Production 10 GB ≈ $0.15/month. 100 Workshop shops averaging 300 MB = 30 GB → 20 GB billable ≈ $0.30/month. Each photo = 2 PUTs + 2 HEADs; views mostly cached on phones.
- **Monitoring:** log upload start/complete/fail counts, cleanup backlog size, R2 errors; alert if `PhotoDeletions` backlog > 1,000 or oldest > 24 h; monthly check of bucket size vs sum of `OrderPhotos` (drift = orphans).
- **Backup:** Postgres backups cover metadata. R2 objects: v1 accepts no second copy (photos are helpful, not legal records); no weekly copy to a second bucket for now (D18). Restore drill: a deleted-by-mistake photo is gone (say so in docs).
- **Rate limits:** start-upload endpoint 30/min per user (existing rate-limit middleware), to stop runaway loops.

## 12. Tests, journeys and gates

| Project | Tests (by chunk) |
|---------|------------------|
| Domain.Tests | `OrderPhotoTests`: key building, size/dimension/type bounds, caption clean, MarkReady idempotent |
| Application.Tests | `PlanCatalogTests` (caps per plan, ExtraPhotoStorage removed, unknown → Starter no photos), `PhotoRulesTests` (role matrix, cap maths incl. Pending), copy/format tests ("120 MB of 2 GB", "1.4 GB") |
| Api.Tests | `OrderPhotosApiTests` with a fake `IPhotoStorage`: start 200/replay 200/conflict 409; complete OK/missing/mismatch (objects deleted); per-order cap 409 at 6th on Workshop, 11th on Production; storage cap 409; Starter/trial/unknown 403; keyless/complimentary allowed; read-only start/delete 403 but list 200; Tailor visible-order add OK, other order 403/404, delete own OK, others' 403; other shop's photo 404; R2 unconfigured 503; order delete removes rows + enqueues deletes; shop close enqueues prefix; Pending > 24 h cleaned; audit rows masked caption; sync pull phase 6 Ready only; tombstones on delete; downgrade still pulls; `SubscriptionStatusDto` fields |
| Infrastructure (in Api.Tests) | `R2PhotoStorage` presign signs Content-Length/Type (URL contains signed headers), TTLs; worker back-off |
| Mobile.Tests | v13→v14 migration; add offline → Waiting → upload with fake server → Uploaded; expired URL restart same id; plan off → HeldByPlan then released; cap refusal → Failed + message; Tailor purge; delete waiting (file gone, no call) vs uploaded (DELETE queued); order delete removes files; sign-out wipe removes photo folder; cache LRU cap; Free remap list; `PhotoProcessor` rules (resize maths, too-small, q65 retry); EXIF strip fixture (no GPS in output) |
| Web.Tests | Photos card render (owner/tailor/starter/read-only/unavailable), delete form antiforgery + confirm, CSP header contains the configured R2 origin only, `/License` usage line, legal pages updated wording (after §10 applied) |

**Journey J7 — Photo offline → sync → second phone → web** (add to [journeys](../needlebase-uiux/journeys.md)):
1. Ama (Owner, Workshop) offline on phone A → Efua's order → Add photo → Take photo (camera rationale shown once) → caption "Style" → thumbnail appears with "Waiting to upload".
2. Add a gallery photo "Fabric". Try a 6th photo → limit message names 5.
3. Go online → badges clear within one sync; More → Usage shows MB used.
4. Phone B (Kofi, Tailor assigned to the order) syncs → both thumbnails load; viewer swipes; Kofi can't delete Ama's photo (no Delete button); Kofi adds "Finished" and deletes his own.
5. Web `/Orders/Details` (Ama) → the two remaining photos are visible (Style, Fabric); delete "Fabric" → gone on both phones after sync.
6. Switch licence to Starter (test key) → photos still visible, Add shows the upsell, a waiting photo shows "Waiting for the Workshop plan".
7. Delete the order (no payments) on phone A → photos gone everywhere; R2 objects removed by the worker (check bucket/fake log).
**Pass:** no crash, no photo lost while offline, no EXIF GPS in uploaded files (download and inspect), Tailor rules hold, caps and messages exact, TalkBack reads thumbnails and Add.

**Device verification:** emulator API 34 + one real low-end phone (2 GB RAM, Android 10/11) on weak mobile data (throttled to ~1 Mbps / 300 ms). **Targets:** capture → thumbnail on screen ≤ 1.5 s; processing peak memory < 120 MB; upload of one photo (full+thumb ≈ 300 KB) ≤ 5 s at 1 Mbps; Order detail with 5 cached thumbnails ≤ 1 s, uncached ≤ 3 s; app size growth ≤ 1 MB (AWSSDK is server-only).

**Gates before calling it done:** clean `dotnet build NeedleBase.sln -c Release --no-incremental -warnaserror` (only the known XA0033), full `dotnet test` (all 5 projects), migration on fresh and existing DB, Ralph Balanced pass, J7 on emulator + real phone + browser, legal wording applied after sign-off, landing note updated. Then update statuses here, in [SKILL.md](SKILL.md) step 7, [phases.md](../needlebase-phases/phases.md), [standing-rules.md](../standing-rules.md) and the domain/api/mobile-sync/web skills.

## 13. Build order (one PR-sized chunk at a time; stop for the user between chunks if asked)

Chunk 1 starts only after the phone order screen and the web order card are written into needlebase-uiux (mobile-screens.md, web-screens.md, content-and-states.md) against the layout that is already shipped. The same request can write that design and then start chunk 1, in that order. Chunks 7, 8 and 11 follow that write-up. Do not redesign it in the code.

1. **Plan flags + Domain.** `PlanEntitlements.MaxPhotosPerOrder`/`MaxPhotoStorageBytes` (remove `ExtraPhotoStorage`), `SubscriptionStatusDto` photo fields, `OrderPhoto`, `PhotoRules`, `FieldLimits.PhotoCaption`, error codes + copy class. *Accept:* Domain/Application tests green; no behaviour change for users. *Files:* `Application/Licensing/PlanCatalog.cs`, `Contracts/Licensing/SubscriptionDtos.cs`, `Domain/Entities/OrderPhoto.cs`, `Domain/Common/FieldLimits.cs`, `Contracts/Errors/PhotoErrorMessages.cs`.
2. **Infrastructure: EF, migration, audit, R2 client, config.** `OrderPhotos` + `PhotoDeletions`, trigger, epoch restamp, audit masking, `IPhotoStorage`/`R2PhotoStorage`, `PhotosOptions`, production-config docs. *Accept:* migration up/down on fresh + dev DB; presign unit tests; app runs with photos unconfigured (503). *Files:* `ApplicationDbContext`, `Migrations/…_OrderPhotos`, `Audit/AuditCapture.cs`, `Infrastructure/Photos/*`, `docs/production-config.md`.
3. **API + service + jobs.** Endpoints, caps, roles, tenant 404s, order-delete cascade, shop purge, `PhotoCleanupWorker`, status DTO usage numbers. *Accept:* `OrderPhotosApiTests` green against fake storage; manual test against the dev R2 bucket (upload via curl with a presigned URL, HEAD, delete). *Files:* `Api/Controllers/OrderPhotosController.cs`, `Application/Photos/PhotoService.cs`, `Orders/OrderService.cs`, `Identity/AuthService.DeleteAccount.cs`.
4. **Sync server.** `SyncEntityType.OrderPhoto` in `All`, `SyncOrderPhotoDto`, pull phase 6 (cursor key `f`), tombstones, stray push → Failed. *Accept:* pull/tombstone tests; old phones (no photo support) unaffected (they ignore the new list). *Files:* `Application/Sync/SyncCursor.cs`, sync service/mapper/DTOs.
5. **Mobile.Data.** v14, local entity + states, `IOrderPhotoLocalService`, upload engine in `SyncEngine`, cache, purge, sign-out/Free wipe of photo folders, Free remap list, Sync details labels. *Accept:* Mobile tests incl. offline→upload, retries, plan hold, wipe. *Files:* `Mobile.Data/Data/LocalDbContext.cs`, `LocalSchemaMigrator.cs`, `Services/OrderPhotoLocalService.cs`, `Sync/SyncEngine.cs`, `Services/LocalDatabaseService.cs`.
6. **Capture pipeline.** Manifest (CAMERA + IMAGE_CAPTURE query, no media-read permission), `MediaPicker`, Android decode/orientation/resize/EXIF-free encode, rationale + denied flows. *Accept:* fixture test proves no GPS/EXIF; works on emulator camera + gallery; low-end phone memory target met. *Files:* `Platforms/Android/AndroidManifest.xml`, `Platforms/Android/Photos/*`, `Mobile.Data/Photos/PhotoProcessor.cs`.
7. **Phone screens.** Order detail Photos section, add sheet, captions, viewer, delete, badges, empty/limit/upsell states, TalkBack labels, More usage meter, order-delete confirm note. *Accept:* view-model tests; manual run of J7 steps 1–4 on emulator. *Files:* `Views/OrderDetailPage*`, `Views/OrderPhotoViewerPage.cs`, `ViewModels/*Photo*`, `Views/MorePage*`.
8. **Web.** Order details Photos card, photo page, delete form, CSP origin from config, `/License` usage, Starter upsell. *Accept:* Web tests; manual check in Chrome with strict CSP (no console CSP errors). *Files:* `Web/Pages/Orders/Details*`, `Pages/Orders/Photo*`, `Program.cs` (CSP), `Pages/License*`, `Services/NeedleBaseApi.cs`.
9. **Usage, export, ops hardening.** Export metadata, rate limit, orphan sweep, monitoring logs, dev/prod bucket set-up notes, cost check against Cloudflare's current price page. *Accept:* export test; worker tests; ops checklist in `docs/deployment.md`.
10. **Legal, docs, journey, gates.** The phone and web screens are already in the UI skills before chunk 1, including removing "optional photo" from Customers in `mobile-screens.md`. This chunk applies §10 wording **after the user signs off**, records the Play Store data-safety answers, adds J7 to `journeys.md`, updates the landing note, and runs J7 on an emulator, a real phone and a browser, then the full gates. *Accept:* §12 gates all green; user sign-off recorded.
11. **Optional — Share to WhatsApp (D16).** "Share" button in `OrderPhotoViewerPage` that opens the Android share sheet with the local (EXIF-free) file, so the tailor picks the WhatsApp chat (tap-to-send, nothing automatic); not shown when the photo isn't on the phone yet ("Photo not on this phone yet"). Needs a `FileProvider` path for the photos folder. Copy: button "Share", TalkBack "Share this photo". *Accept:* shares on emulator + real phone to WhatsApp; shared file has no location data; view-model test for hidden-when-not-cached. *Files:* `Views/OrderPhotoViewerPage.cs`, `Platforms/Android/AndroidManifest.xml` (FileProvider), `Platforms/Android/Resources/xml/file_paths.xml`.

## 14. Risks

| Risk | Mitigation |
|------|-----------|
| OOM / slow on low-end phones with big camera files | bounds-first decode with `inSampleSize`; one photo at a time; memory target in §12 |
| Location leaks in photos | re-encode without EXIF; fixture test; J7 inspects an uploaded file |
| Play policy rejection for media permissions | no `READ_MEDIA_*`; system picker; camera only on tap |
| Phone uploads a different/huge file | signed Content-Length/Type + HEAD verify on complete + per-shop byte reservation |
| R2 secrets leak | server-only, scoped token, GitHub environment secrets, never in logs; rotate procedure in deployment doc |
| Orphaned objects (crash between steps) | Pending timeout, deletion outbox, weekly orphan sweep |
| Photos of people without consent | add-sheet hint, Terms acceptable-use line, Privacy text, lawyer review |
| Cost creep (keyless/complimentary unlimited shops) | Production caps apply to Unlimited too (D11); monitoring alert |
| CSP weakened | only the exact R2 origin from config; test asserts it |
| Sync cursor change breaks old phones | additive key, version unchanged; old phones ignore `OrderPhotos` |
| MonsterASP outbound limits/timeouts to R2 | HEAD/delete are small; worker back-off; verify on staging first |

## 15. Still to verify before building

The ten open questions were answered on 1 Dec 2026 (user accepted every recommendation; now D5, D6, D11–D19 in §1). Before chunk 1 starts, check:

1. **R2 prices** on Cloudflare's current pricing page (storage per GB-month, free allowance, Class A/B operations, egress) and update §11's cost model.
2. **EU jurisdiction** is available on the user's Cloudflare account for a new R2 bucket (D13); if not, record the fallback location here.
3. **Play Store Data safety answers** in §10 (Photos collected, not shared, encrypted in transit, deletable; camera permission only) against the form as it stands then.
4. **Lawyer review** of the proposed Privacy and Terms wording in §10 (consent to photograph customers, overseas storage, retention) before it is applied — it is applied only after the user signs off.
