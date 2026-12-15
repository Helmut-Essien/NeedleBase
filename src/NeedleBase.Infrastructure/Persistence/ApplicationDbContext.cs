using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Sync;
using NeedleBase.Domain.Enums;
using NeedleBase.Domain.Entities;
using NeedleBase.Infrastructure.Identity;
using NeedleBase.Application.Audit;
using NeedleBase.Infrastructure.Audit;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Staff;

namespace NeedleBase.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL store. Tenant isolation: set <see cref="CurrentBusinessId"/> from JWT claims
/// so global query filters apply to <see cref="IBusinessScoped"/> entities.
/// Documented approach for Slice 1+: <b>global query filters</b> (not per-query only).
/// </summary>
public class ApplicationDbContext : IdentityDbContext<ApplicationUser>, IApplicationDbContext
{
    private readonly DbContextOptions<ApplicationDbContext> _options;

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
        _options = options;
    }

    // One background epoch re-stamp per process. It rewrites every synced row in one transaction, which can take
    // long on a big database: running it inside a pull request would time the request out (and the next pull
    // would start it again). Meanwhile sync answers 503 SYNC_MAINTENANCE.
    private static readonly object EpochBumpGate = new();
    private static Task? _epochBump;

    /// <summary>True while a background epoch re-stamp is running (tests and push use it).</summary>
    public static bool EpochBumpRunning
    {
        get
        {
            lock (EpochBumpGate)
            {
                return _epochBump is { IsCompleted: false };
            }
        }
    }

    /// <summary>Completes when no background epoch re-stamp is running (tests, shutdown).</summary>
    public static Task WaitForEpochBumpAsync()
    {
        lock (EpochBumpGate)
        {
            return _epochBump ?? Task.CompletedTask;
        }
    }

    private void StartEpochBump(long minimumCap)
    {
        lock (EpochBumpGate)
        {
            if (_epochBump is { IsCompleted: false })
            {
                return;
            }

            var options = _options;
            _epochBump = Task.Run(async () =>
            {
                try
                {
                    await using var db = new ApplicationDbContext(options);
                    await db.BumpSyncEpochAsync(minimumCap, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    // The next pull sees the cap still behind and starts it again.
                    System.Diagnostics.Trace.TraceWarning($"Sync epoch bump failed: {ex.Message}");
                }
            });
        }
    }

    /// <summary>
    /// All <see cref="IBusinessScoped"/> queries are filtered to this business.
    /// Fail-closed: when null, filtered queries return no rows. Auth/bootstrap paths that
    /// legitimately read across businesses must use <c>IgnoreQueryFilters()</c> scoped by user id.
    /// </summary>
    public string? CurrentBusinessId { get; set; }

    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<StaffMembership> StaffMemberships => Set<StaffMembership>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetCode> PasswordResetCodes => Set<PasswordResetCode>();
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CustomerImport> CustomerImports => Set<CustomerImport>();
    public DbSet<DisplayToken> DisplayTokens => Set<DisplayToken>();
    public DbSet<MeasurementProfile> MeasurementProfiles => Set<MeasurementProfile>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<DeletedItem> DeletedItems => Set<DeletedItem>();
    public DbSet<SyncState> SyncStates => Set<SyncState>();
    public DbSet<WhatsAppSettings> WhatsAppSettings => Set<WhatsAppSettings>();
    public DbSet<WhatsAppConsent> WhatsAppConsents => Set<WhatsAppConsent>();

    /// <summary>Automatic WhatsApp outbox + delivery log (written by <see cref="WhatsApp.WhatsAppOutbox"/> on status changes).</summary>
    public DbSet<WhatsAppMessage> WhatsAppMessages => Set<WhatsAppMessage>();

    /// <summary>Customer transactional email opt-in (separate from WhatsApp).</summary>
    public DbSet<CustomerEmailConsent> CustomerEmailConsents => Set<CustomerEmailConsent>();

    /// <summary>Dedupe log for customer status/receipt emails.</summary>
    public DbSet<CustomerEmailSent> CustomerEmailSents => Set<CustomerEmailSent>();

    /// <summary>Filled by <see cref="Email.CustomerEmailOutbox"/> during SavingChanges; flushed after commit.</summary>
    public List<Application.Abstractions.EmailMessage>? PendingCustomerEmails { get; set; }

    /// <summary>Append-only audit trail (tenant-filtered; never synced; written by <see cref="CaptureAudit"/>).</summary>
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    /// <summary>Who/where for audit rows written by this context (set per request by the Api middleware).</summary>
    public AuditContext? AuditContext { get; set; }

    /// <summary>False only for maintenance writers that must not audit (none today; kept for tests/tools).</summary>
    public bool AuditEnabled { get; set; } = true;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RejectWritesToClosedShopAsync(CancellationToken.None).GetAwaiter().GetResult();
        var restored = StampSyncChangesAsync(CancellationToken.None).GetAwaiter().GetResult();
        WhatsApp.WhatsAppOutbox.AddAsync(this, CancellationToken.None).GetAwaiter().GetResult();
        CaptureAudit(restored);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        await RejectWritesToClosedShopAsync(cancellationToken).ConfigureAwait(false);
        var restored = await StampSyncChangesAsync(cancellationToken).ConfigureAwait(false);
        await WhatsApp.WhatsAppOutbox.AddAsync(this, cancellationToken).ConfigureAwait(false);
        CaptureAudit(restored);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Blocks a request that authenticated while the shop was still open but is now writing after the owner
    /// closed it (for example a sync push racing account deletion). Account deletion itself sets
    /// <see cref="CurrentBusinessId"/> to null, so it is not rejected by this check.
    /// </summary>
    private async Task RejectWritesToClosedShopAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(CurrentBusinessId))
        {
            return;
        }

        var closed = await Businesses.AsNoTracking()
            .Where(b => b.Id == CurrentBusinessId)
            .Select(b => b.ClosedAtUtc != null)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (closed)
        {
            throw new ShopClosedException();
        }
    }

    /// <summary>
    /// Adds audit rows for this save's changes to the same SaveChanges, so they commit or roll back with the change
    /// (no audit row without a committed change, no committed change without its audit row). Rows already added
    /// (a retried SaveChanges) are not duplicated: capture only looks at audited entity types.
    /// </summary>
    private void CaptureAudit(ISet<string> restored)
    {
        if (!AuditEnabled)
        {
            return;
        }

        // Rows still "Added" here were captured for an earlier SaveChanges that failed (a caller caught the
        // DbUpdateException and retried, e.g. an order-ref race). Drop them: this capture describes the current
        // state again, so keeping them would log the change twice (or log one that never happened).
        foreach (var stale in ChangeTracker.Entries<AuditEvent>().Where(e => e.State == EntityState.Added).ToList())
        {
            stale.State = EntityState.Detached;
        }

        var events = AuditCapture.Capture(ChangeTracker.Entries(), AuditContext, restored, SyncTime.Normalize(DateTimeOffset.UtcNow));
        if (events.Count > 0)
        {
            AuditEvents.AddRange(events);
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> MemberNamesAsync(
        IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        // StaffMemberships is tenant-filtered, so another shop's people never appear. Inactive rows stay:
        // an order assigned to someone who left should still name them.
        var rows = await (
                from m in StaffMemberships.AsNoTracking()
                join u in Users.AsNoTracking() on m.UserId equals u.Id
                where userIds.Contains(m.UserId)
                select new { m.UserId, u.FirstName, u.Surname })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows
            .GroupBy(x => x.UserId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => StaffNameDto.Compose(g.First().FirstName, g.First().Surname), StringComparer.Ordinal);
    }

    private const string CapSql = "SELECT pg_snapshot_xmin(pg_current_snapshot())::text::bigint AS \"Value\"";

    public async Task<SyncWatermark> GetSyncWatermarkAsync(long minimumCap = 0, CancellationToken cancellationToken = default)
    {
        var cap = await Database.SqlQueryRaw<long>(CapSql).SingleAsync(cancellationToken).ConfigureAwait(false);
        if (EpochBumpRunning)
        {
            throw new NeedleBase.Application.Contracts.Sync.SyncMaintenanceException();
        }

        var state = await SyncStates.AsNoTracking().SingleOrDefaultAsync(s => s.Id == 1, cancellationToken).ConfigureAwait(false);
        if (state is null)
        {
            return new SyncWatermark(cap, 0);
        }

        if (cap < Math.Max(state.HighWaterTx, minimumCap))
        {
            // Transaction ids went backwards: this is a different cluster (restore/move). Start a new epoch in the
            // background; this and every pull until it is done get 503 SYNC_MAINTENANCE (devices retry).
            StartEpochBump(minimumCap);
            throw new NeedleBase.Application.Contracts.Sync.SyncMaintenanceException();
        }
        else if (cap >= state.HighWaterTx + HighWaterStep)
        {
            // Throttled: the UPDATE itself takes a transaction id, so updating on every pull would mean a write
            // per pull forever. A mark that lags by less than a step still detects a restore to a new cluster;
            // a restore that keeps the counter is caught by minimumCap (client cursors ahead of the cap).
            await Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"SyncState\" SET \"HighWaterTx\" = {cap} WHERE \"Id\" = 1 AND \"HighWaterTx\" < {cap}",
                cancellationToken).ConfigureAwait(false);
        }

        return new SyncWatermark(cap, state.Epoch);
    }

    public async Task<long> GetSyncEpochAsync(CancellationToken cancellationToken = default) =>
        await SyncStates.AsNoTracking().Where(s => s.Id == 1).Select(s => (long?)s.Epoch)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? 0;

    /// <summary>
    /// Under a row lock (so concurrent pulls bump once): re-stamp every synced row and tombstone with this
    /// transaction's id, so they sort after any new-epoch cursor's start, and record the new epoch. The new
    /// high-water mark is this transaction's snapshot xmin, which no later watermark can be below (no loop).
    /// </summary>
    /// <summary>How far the cap must move past the stored high-water mark before it is updated.</summary>
    public const long HighWaterStep = 1000;

    private Task BumpSyncEpochAsync(long minimumCap, CancellationToken cancellationToken)
    {
        var strategy = Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
            await using var tx = await Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            var high = await Database.SqlQueryRaw<long>(
                    "SELECT \"HighWaterTx\" AS \"Value\" FROM \"SyncState\" WHERE \"Id\" = 1 FOR UPDATE")
                .SingleAsync(ct).ConfigureAwait(false);
            var cap = await Database.SqlQueryRaw<long>(CapSql).SingleAsync(ct).ConfigureAwait(false);
            if (cap < Math.Max(high, minimumCap))
            {
                const string stamp = "pg_current_xact_id()::text::bigint";
                await Database.ExecuteSqlRawAsync($"UPDATE \"Customers\" SET \"SyncTxId\" = {stamp}", ct).ConfigureAwait(false);
                await Database.ExecuteSqlRawAsync($"UPDATE \"MeasurementProfiles\" SET \"SyncTxId\" = {stamp}", ct).ConfigureAwait(false);
                await Database.ExecuteSqlRawAsync($"UPDATE \"Orders\" SET \"SyncTxId\" = {stamp}", ct).ConfigureAwait(false);
                await Database.ExecuteSqlRawAsync($"UPDATE \"Payments\" SET \"SyncTxId\" = {stamp}", ct).ConfigureAwait(false);
                await Database.ExecuteSqlRawAsync($"UPDATE \"Expenses\" SET \"SyncTxId\" = {stamp}", ct).ConfigureAwait(false);
                await Database.ExecuteSqlRawAsync($"UPDATE \"DeletedItems\" SET \"SyncTxId\" = {stamp}", ct).ConfigureAwait(false);
                await Database.ExecuteSqlRawAsync(
                    "UPDATE \"SyncState\" SET \"Epoch\" = \"Epoch\" + 1, \"HighWaterTx\" = pg_snapshot_xmin(pg_current_snapshot())::text::bigint WHERE \"Id\" = 1",
                    ct).ConfigureAwait(false);
            }

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }, cancellationToken);
    }

    public bool HasActiveTransaction => Database.CurrentTransaction is not null;

    public async Task LockForPaymentAsync(string orderId, string paymentId, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Payment locks need a transaction.");
        }

        // Advisory key is per payment id (any business), the row lock is the order's. Always in this order (no deadlock).
        await Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"payment:" + paymentId}, 0))", cancellationToken).ConfigureAwait(false);
        await LockOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
    }

    public async Task LockForExpenseAsync(string expenseId, string? orderId, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Expense locks need a transaction.");
        }

        // Same order as payments (id first, then the order row), so the two never deadlock.
        await Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"expense:" + expenseId}, 0))", cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(orderId))
        {
            await LockOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task LockOrderAsync(string orderId, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Order locks need a transaction.");
        }

        await Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"Orders\" WHERE \"Id\" = {orderId} FOR UPDATE", cancellationToken).ConfigureAwait(false);
    }

    public async Task LockCustomerImportAsync(string importId, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Import locks need a transaction.");
        }

        await Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"customer-import:" + importId}, 0))",
            cancellationToken).ConfigureAwait(false);
    }

    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<(T Result, bool Commit)>> work, CancellationToken cancellationToken = default)
    {
        var strategy = Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
            ChangeTracker.Clear();
            await using var transaction = await Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            var (result, commit) = await work(ct).ConfigureAwait(false);
            if (commit)
            {
                await transaction.CommitAsync(ct).ConfigureAwait(false);
            }
            else
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                ChangeTracker.Clear();
            }

            return result;
        }, cancellationToken);
    }

    /// <summary>
    /// Sync bookkeeping for every writer (REST, sync push, seeding): stamp <see cref="SyncTime.ModifiedColumn"/>
    /// on added/changed synced rows, and write a <see cref="DeletedItem"/> tombstone for each deleted
    /// synced row, including rows the database cascades (a customer's measurements, an order's lines).
    /// </summary>
    private async Task<ISet<string>> StampSyncChangesAsync(CancellationToken cancellationToken)
    {
        foreach (var entry in ChangeTracker.Entries<Customer>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property(CustomerSearchKeys.SearchNameColumn).CurrentValue = CustomerSearchKeys.NameKey(entry.Entity.Name);
                entry.Property(CustomerSearchKeys.PhoneDigitsColumn).CurrentValue = CustomerSearchKeys.PhoneDigits(entry.Entity.Phone);
            }
        }

        var now = SyncTime.Normalize(DateTimeOffset.UtcNow);
        var tombstones = new List<(string BusinessId, string Type, string Id)>();
        var recreated = new List<(string BusinessId, string Type, string Id)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var restoredKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in ChangeTracker.Entries().ToList())
        {
            var type = entry.Entity switch
            {
                Customer => SyncEntityType.Customer,
                MeasurementProfile => SyncEntityType.Measurement,
                Order => SyncEntityType.Order,
                OrderLine => SyncEntityType.OrderLine,
                Payment => SyncEntityType.Payment,
                Expense => SyncEntityType.Expense,
                _ => null
            };
            if (type is null)
            {
                continue;
            }

            if (entry.State is EntityState.Added or EntityState.Modified && type != SyncEntityType.OrderLine)
            {
                entry.Property(SyncTime.ModifiedColumn).CurrentValue = now;
                if (entry.State == EntityState.Added)
                {
                    recreated.Add((((IBusinessScoped)entry.Entity).BusinessId, type, ((Entity)entry.Entity).Id));
                }
            }
            else if (entry.State == EntityState.Deleted)
            {
                var scoped = (IBusinessScoped)entry.Entity;
                var id = ((Entity)entry.Entity).Id;
                if (seen.Add(type + ":" + id))
                {
                    tombstones.Add((scoped.BusinessId, type, id));
                }

                if (entry.Entity is Customer customer)
                {
                    var measurementIds = await MeasurementProfiles.IgnoreQueryFilters().AsNoTracking()
                        .Where(m => m.BusinessId == customer.BusinessId && m.CustomerId == customer.Id)
                        .Select(m => m.Id)
                        .ToListAsync(cancellationToken).ConfigureAwait(false);
                    foreach (var mid in measurementIds.Where(mid => seen.Add(SyncEntityType.Measurement + ":" + mid)))
                    {
                        tombstones.Add((customer.BusinessId, SyncEntityType.Measurement, mid));
                    }
                }
                else if (entry.Entity is Order order)
                {
                    var lineIds = await OrderLines.IgnoreQueryFilters().AsNoTracking()
                        .Where(l => l.BusinessId == order.BusinessId && l.OrderId == order.Id)
                        .Select(l => l.Id)
                        .ToListAsync(cancellationToken).ConfigureAwait(false);
                    foreach (var lid in lineIds.Where(lid => seen.Add(SyncEntityType.OrderLine + ":" + lid)))
                    {
                        tombstones.Add((order.BusinessId, SyncEntityType.OrderLine, lid));
                    }
                }
            }
        }

        // A record re-created with the id of a deleted one (sync "Keep mine" after a delete elsewhere):
        // its old tombstone must go, in the same transaction, or devices would delete it again on pull.
        if (recreated.Count > 0)
        {
            var ids = recreated.Select(r => r.Id).Distinct().ToList();
            var stale = await DeletedItems.IgnoreQueryFilters()
                .Where(d => ids.Contains(d.EntityId))
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var d in stale.Where(d => recreated.Contains((d.BusinessId, d.EntityType, d.EntityId))))
            {
                DeletedItems.Remove(d);
                restoredKeys.Add(d.EntityType + ":" + d.EntityId);
            }
        }

        foreach (var (businessId, type, id) in tombstones)
        {
            DeletedItems.Add(DeletedItem.Create(IdGenerator.NewId(), businessId, type, id, now));
        }

        return restoredKeys;
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Business>(e =>
        {
            e.ToTable("Businesses");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(26);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            e.Property(x => x.MeasurementUnit).HasMaxLength(20).IsRequired();
            e.HasIndex(x => x.Name);
            e.HasIndex(x => x.ClosedAtUtc);
            e.HasIndex(x => x.MonthlySummarySentFor);
            e.HasIndex(x => x.WeeklySummarySentFor);
            // Platform license (key encrypted with Data Protection; never plain text).
            e.Property(x => x.LicenseKeyProtected).HasMaxLength(2000);
            e.Property(x => x.LicenseKeyHint).HasMaxLength(8);
            e.Property(x => x.LicenseReason).HasMaxLength(40);
            e.Property(x => x.LicenseId).HasMaxLength(100);
            e.Property(x => x.LicensePlan).HasMaxLength(200);
            e.Property(x => x.LicenseToken).HasMaxLength(8192);
            e.HasIndex(x => x.LicenseNextCheckUtc).HasFilter("\"LicenseKeyProtected\" IS NOT NULL");
        });

        builder.Entity<StaffMembership>(e =>
        {
            e.ToTable("StaffMemberships");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(26);
            e.Property(x => x.BusinessId).HasMaxLength(26).IsRequired();
            e.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            e.Property(x => x.Role).HasMaxLength(32).IsRequired();
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => new { x.BusinessId, x.UserId }).IsUnique();
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<Invitation>(e =>
        {
            e.ToTable("Invitations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(26);
            e.Property(x => x.BusinessId).HasMaxLength(26).IsRequired();
            e.Property(x => x.Email).HasMaxLength(Invitation.EmailMax).IsRequired();
            e.Property(x => x.Name).HasMaxLength(Invitation.NameMax);
            e.Property(x => x.Role).HasMaxLength(32).IsRequired();
            e.Property(x => x.CodeHash).HasMaxLength(Invitation.CodeHashMax).IsRequired();
            e.Property(x => x.CreatedByUserId).HasMaxLength(450).IsRequired();
            e.Property(x => x.AcceptedUserId).HasMaxLength(450);
            e.HasIndex(x => x.CodeHash).IsUnique();
            e.HasIndex(x => new { x.BusinessId, x.CreatedAtUtc });
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<Customer>(e =>
        {
            e.ToTable("Customers");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.Name).HasMaxLength(Domain.Common.FieldLimits.CustomerName).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(Domain.Common.FieldLimits.Phone).IsRequired();
            e.Property(x => x.Email).HasMaxLength(Domain.Common.FieldLimits.Email);
            e.Property(x => x.Notes).HasMaxLength(Domain.Common.FieldLimits.Notes);
            e.Property(x => x.PhotoRef).HasMaxLength(Domain.Common.FieldLimits.PhotoRef);
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => new { x.BusinessId, x.Name });
            e.HasIndex(x => new { x.BusinessId, x.Phone });
            // Search keys (see CustomerSearchKeys): stamped on every save; null until the startup backfill reaches old rows.
            e.Property<string?>(CustomerSearchKeys.SearchNameColumn).HasMaxLength(Domain.Common.FieldLimits.CustomerName + 1);
            e.Property<string?>(CustomerSearchKeys.PhoneDigitsColumn).HasMaxLength(Domain.Common.FieldLimits.Phone);
            e.HasIndex(nameof(Customer.BusinessId), CustomerSearchKeys.SearchNameColumn);
            // Pattern ops so the phone prefix LIKE ('024%') can use the index under any database collation.
            e.HasIndex(nameof(Customer.BusinessId), CustomerSearchKeys.PhoneDigitsColumn).HasOperators(null!, "varchar_pattern_ops");
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<CustomerImport>(e =>
        {
            e.ToTable("CustomerImports");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.CreatedByUserId).HasMaxLength(Domain.Common.FieldLimits.AssignedToUserId).IsRequired();
            e.Property(x => x.FileName).HasMaxLength(CustomerImport.FileNameMax).IsRequired();
            e.Property(x => x.Status).HasMaxLength(CustomerImport.StatusMax).IsRequired();
            e.Property(x => x.FileBytes).HasColumnType("bytea");
            e.HasIndex(x => new { x.BusinessId, x.CreatedAtUtc });
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<DisplayToken>(e =>
        {
            e.ToTable("DisplayTokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.Name).HasMaxLength(DisplayToken.NameMax).IsRequired();
            e.Property(x => x.TokenHash).HasMaxLength(DisplayToken.TokenHashMax).IsRequired();
            e.Property(x => x.CreatedByUserId).HasMaxLength(Domain.Common.FieldLimits.AssignedToUserId).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.BusinessId, x.RevokedAtUtc, x.CreatedAtUtc });
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<MeasurementProfile>(e =>
        {
            e.ToTable("MeasurementProfiles");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.CustomerId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.GarmentTemplate).HasMaxLength(Domain.Common.FieldLimits.GarmentTemplate).IsRequired();
            e.Property(x => x.Unit).HasMaxLength(Domain.Common.FieldLimits.MeasurementUnit).IsRequired();
            e.Property(x => x.FieldsJson).HasMaxLength(Domain.Common.FieldLimits.FieldsJson).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(Domain.Common.FieldLimits.Notes);
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => new { x.BusinessId, x.CustomerId, x.MeasuredAtUtc });
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Customer>()
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.CustomerId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.DisplayRef).HasMaxLength(Domain.Common.FieldLimits.OrderDisplayRef).IsRequired();
            e.Property(x => x.Status).HasMaxLength(Domain.Common.FieldLimits.OrderStatus).IsRequired();
            e.Property(x => x.AssignedToUserId).HasMaxLength(Domain.Common.FieldLimits.AssignedToUserId);
            e.Property(x => x.ReadyByUserId).HasMaxLength(Domain.Common.FieldLimits.AssignedToUserId);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.Property(x => x.Notes).HasMaxLength(Domain.Common.FieldLimits.Notes);
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => new { x.BusinessId, x.Status });
            e.HasIndex(x => new { x.BusinessId, x.DueDate });
            e.HasIndex(x => new { x.BusinessId, x.FittingDate });
            e.HasIndex(x => new { x.BusinessId, x.DisplayRef }).IsUnique();
            e.HasIndex(x => new { x.BusinessId, x.CustomerId });
            e.HasIndex(x => new { x.BusinessId, x.CustomerId, x.CreatedAtUtc });
            e.HasIndex(x => new { x.BusinessId, x.Status, x.CustomerId }); // who-owes-me grouping (OW1)
            e.HasIndex(x => new { x.BusinessId, x.CreatedAtUtc });
            e.HasIndex(x => new { x.BusinessId, x.AssignedToUserId }); // staff open-work counts + reassignment
            e.HasIndex(x => new { x.BusinessId, x.ReadyAtUtc }); // staff finished + morning ready list (S1)
            e.HasIndex(x => new { x.DueDate, x.DueEmailSentForDate }); // paid due-email worker
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Customer>()
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<OrderLine>(e =>
        {
            e.ToTable("OrderLines");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.OrderId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.GarmentTemplate).HasMaxLength(Domain.Common.FieldLimits.GarmentTemplate).IsRequired();
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.MeasurementProfileId).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.Unit).HasMaxLength(Domain.Common.FieldLimits.MeasurementUnit).IsRequired();
            e.Property(x => x.MeasurementFieldsJson).HasMaxLength(Domain.Common.FieldLimits.FieldsJson).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(Domain.Common.FieldLimits.Notes);
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => new { x.BusinessId, x.OrderId });
            // Restrict: Business→Order→OrderLine already cascades; avoid multiple cascade paths.
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<Payment>(e =>
        {
            e.ToTable("Payments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.OrderId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.CustomerId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Method).HasMaxLength(Domain.Common.FieldLimits.PaymentMethod).IsRequired();
            e.Property(x => x.Note).HasMaxLength(Domain.Common.FieldLimits.Notes);
            e.Property(x => x.VoidReason).HasMaxLength(Domain.Common.FieldLimits.Notes);
            // Unfiltered (BusinessId, OrderId) stays for voided-inclusive order payment lists.
            // Filtered covering index for who-owes-me is created in migration OwedIndexes (EF can't keep both
            // indexes on the same columns in the model).
            e.HasIndex(x => new { x.BusinessId, x.OrderId });
            e.HasIndex(x => new { x.BusinessId, x.RecordedAtUtc });
            e.HasIndex(x => new { x.BusinessId, x.CustomerId, x.RecordedAtUtc });
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            // Money records are never removed with their order/customer: the services refuse those deletes,
            // and the database backs that up (NO ACTION, checked at statement end so a business delete still cascades).
            e.HasOne<Order>()
                .WithMany()
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Customer>()
                .WithMany()
                .HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.NoAction);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<Expense>(e =>
        {
            e.ToTable("Expenses");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Category).HasMaxLength(Domain.Common.FieldLimits.ExpenseCategory).IsRequired();
            e.Property(x => x.SpentOn).HasColumnType("date");
            e.Property(x => x.Note).HasMaxLength(Domain.Common.FieldLimits.Notes);
            e.Property(x => x.OrderId).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.RecordedByUserId).HasMaxLength(Domain.Common.FieldLimits.AssignedToUserId);
            e.Property(x => x.VoidedByUserId).HasMaxLength(Domain.Common.FieldLimits.AssignedToUserId);
            e.Property(x => x.VoidReason).HasMaxLength(Domain.Common.FieldLimits.Notes);
            e.HasIndex(x => new { x.BusinessId, x.SpentOn });
            e.HasIndex(x => new { x.BusinessId, x.OrderId }).HasFilter("\"OrderId\" IS NOT NULL");
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            // Like payments: money records never vanish with their order. The order delete is refused while expenses
            // are linked (NO ACTION, checked at statement end so a business delete still cascades).
            e.HasOne<Order>()
                .WithMany()
                .HasForeignKey(x => x.OrderId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.NoAction);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        // Sync change stamp (shadow; server clock, µs precision). Existing rows get now() on migration.
        foreach (var synced in new[] { typeof(Customer), typeof(MeasurementProfile), typeof(Order), typeof(Payment), typeof(Expense) })
        {
            builder.Entity(synced).Property<DateTimeOffset>(SyncTime.ModifiedColumn).HasDefaultValueSql("now()");
            builder.Entity(synced).HasIndex("BusinessId", SyncTime.ModifiedColumn, "Id");
            // Commit-ordered pull key, written only by the database trigger (see migration SyncTxOrder).
            builder.Entity(synced).Property<long>(SyncTime.TxColumn).ValueGeneratedOnAddOrUpdate();
            builder.Entity(synced).HasIndex("BusinessId", SyncTime.TxColumn, "Id");
        }

        builder.Entity<AuditEvent>(e =>
        {
            e.ToTable("AuditEvents");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.ActorUserId).HasMaxLength(64);
            e.Property(x => x.ActorRole).HasMaxLength(32);
            e.Property(x => x.Action).HasMaxLength(AuditEvent.ActionMax).IsRequired();
            e.Property(x => x.EntityType).HasMaxLength(32);
            e.Property(x => x.EntityId).HasMaxLength(64);
            e.Property(x => x.OrderId).HasMaxLength(64);
            e.Property(x => x.CustomerId).HasMaxLength(64);
            e.Property(x => x.Summary).HasMaxLength(AuditEvent.SummaryMax).IsRequired();
            e.Property(x => x.ChangesJson).HasColumnType("jsonb");
            e.Property(x => x.Source).HasMaxLength(16).IsRequired();
            e.Property(x => x.DeviceId).HasMaxLength(64);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(AuditEvent.UserAgentMax);
            e.Property(x => x.CorrelationId).HasMaxLength(64);
            // No foreign keys: history outlives the rows it describes (and a cascade would hit the append-only guard).
            e.HasIndex(x => new { x.BusinessId, x.OccurredAtUtc, x.Id });
            e.HasIndex(x => new { x.BusinessId, x.EntityType, x.EntityId, x.OccurredAtUtc });
            e.HasIndex(x => new { x.BusinessId, x.OrderId, x.OccurredAtUtc }).HasFilter("\"OrderId\" IS NOT NULL");
            e.HasIndex(x => new { x.BusinessId, x.CustomerId, x.OccurredAtUtc }).HasFilter("\"CustomerId\" IS NOT NULL");
            e.HasIndex(x => new { x.BusinessId, x.ActorUserId, x.OccurredAtUtc });
            e.HasIndex(x => x.OccurredAtUtc); // retention purge
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<DeletedItem>(e =>
        {
            e.ToTable("DeletedItems");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.EntityType).HasMaxLength(Domain.Common.FieldLimits.SyncEntityType).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.HasIndex(x => x.BusinessId);
            e.HasIndex(x => new { x.BusinessId, x.DeletedAtUtc, x.Id });
            e.HasIndex(x => new { x.BusinessId, x.EntityType, x.EntityId });
            e.HasIndex(x => x.DeletedAtUtc);
            e.Property<long>(SyncTime.TxColumn).ValueGeneratedOnAddOrUpdate(); // set by the insert trigger
            e.HasIndex("BusinessId", SyncTime.TxColumn, "Id");
            e.HasOne<Business>()
                .WithMany()
                .HasForeignKey(x => x.BusinessId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<SyncState>(e =>
        {
            e.ToTable("SyncState");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasData(new SyncState { Id = 1, Epoch = 0, HighWaterTx = 0 });
        });

        builder.Entity<WhatsAppSettings>(e =>
        {
            e.ToTable("WhatsAppSettings");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.Statuses).HasMaxLength(Domain.Entities.WhatsAppSettings.StatusesMax).IsRequired();
            e.Property(x => x.UpdatedByUserId).HasMaxLength(450);
            e.Ignore(x => x.StatusList);
            e.HasIndex(x => x.BusinessId).IsUnique();
            e.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<WhatsAppConsent>(e =>
        {
            e.ToTable("WhatsAppConsents");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.CustomerId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.Source).HasMaxLength(WhatsAppConsent.SourceMax).IsRequired();
            e.Property(x => x.ChangedByUserId).HasMaxLength(450);
            e.HasIndex(x => x.CustomerId).IsUnique();
            e.HasIndex(x => x.BusinessId);
            e.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<CustomerEmailConsent>(e =>
        {
            e.ToTable("CustomerEmailConsents");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.CustomerId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.Source).HasMaxLength(CustomerEmailConsent.SourceMax).IsRequired();
            e.Property(x => x.ChangedByUserId).HasMaxLength(450);
            e.HasIndex(x => x.CustomerId).IsUnique();
            e.HasIndex(x => x.BusinessId);
            e.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<CustomerEmailSent>(e =>
        {
            e.ToTable("CustomerEmailSents");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(16).IsRequired();
            e.Property(x => x.RefId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.StatusKey).HasMaxLength(Domain.Common.FieldLimits.OrderStatus).IsRequired();
            e.HasIndex(x => new { x.Kind, x.RefId, x.StatusKey }).IsUnique();
            e.HasIndex(x => x.BusinessId);
            e.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<WhatsAppMessage>(e =>
        {
            e.ToTable("WhatsAppMessages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(Domain.Common.FieldLimits.Id);
            e.Property(x => x.BusinessId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.OrderId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.CustomerId).HasMaxLength(Domain.Common.FieldLimits.Id).IsRequired();
            e.Property(x => x.OrderStatus).HasMaxLength(32).IsRequired();
            e.Property(x => x.State).HasMaxLength(16).IsRequired();
            e.Property(x => x.ProviderMessageId).HasMaxLength(WhatsAppMessage.ProviderIdMax);
            e.Property(x => x.Error).HasMaxLength(WhatsAppMessage.ErrorMax);
            // No FK to orders/customers: the log outlives deleted orders (the sender skips them).
            e.HasIndex(x => new { x.BusinessId, x.CreatedAtUtc, x.Id });
            e.HasIndex(x => new { x.OrderId, x.OrderStatus });
            e.HasIndex(x => new { x.State, x.NotBeforeUtc }).HasFilter("\"State\" IN ('Pending', 'Sending')");
            e.HasIndex(x => x.ProviderMessageId).HasFilter("\"ProviderMessageId\" IS NOT NULL");
            e.HasIndex(x => new { x.BusinessId, x.SentAtUtc }).HasFilter("\"SentAtUtc\" IS NOT NULL");
            e.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => CurrentBusinessId != null && x.BusinessId == CurrentBusinessId);
        });

        builder.Entity<RefreshToken>(e =>
        {
            e.ToTable("RefreshTokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(26);
            e.Property(x => x.Token).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.Token).IsUnique();
            e.HasOne(x => x.ApplicationUser)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(x => x.ApplicationUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PasswordResetCode>(e =>
        {
            e.ToTable("PasswordResetCodes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(26);
            e.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => new { x.ApplicationUserId, x.CreatedAtUtc });
            e.HasOne(x => x.ApplicationUser)
                .WithMany()
                .HasForeignKey(x => x.ApplicationUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Surname).HasMaxLength(100).IsRequired();
        });
    }
}
