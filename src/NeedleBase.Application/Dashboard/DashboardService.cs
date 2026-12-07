using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Dashboard;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Owed;
using NeedleBase.Application.Payments;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Dashboard;

public interface IDashboardService
{
    Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);
}

/// <summary>Web dashboard numbers and the morning lists (tenant-filtered; money only for Owner/Manager).</summary>
public sealed class DashboardService : IDashboardService
{
    /// <summary>Each morning list shows five rows; "See all" opens the filtered orders list.</summary>
    public const int ListCap = 5;

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IPlanAccess _plans;
    private readonly IOwedService _owed;

    public DashboardService(
        IApplicationDbContext db, ICurrentUser currentUser, IClock clock, IPlanAccess plans, IOwedService owed)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _plans = plans;
        _owed = owed;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var businessId = _currentUser.BusinessId;
        if (string.IsNullOrEmpty(businessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        var weekEnd = today.AddDays(7);
        var orders = _db.Orders.AsNoTracking();
        var canManage = PaymentRules.CanManage(_currentUser.Role);
        var entitlements = await _plans.GetEntitlementsAsync(businessId, cancellationToken).ConfigureAwait(false);
        var officeTools = OfficeToolsRules.HasOfficeTools(entitlements);

        var counts = await orders.GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var byStatus = OrderStatus.All
            .Select(s => new StatusCountDto(s, counts.Where(c => c.Status == s).Sum(c => c.Count)))
            .ToList();

        var open = orders.Where(o => o.Status != OrderStatus.Collected && o.Status != OrderStatus.Cancelled);
        var overdue = await open.CountAsync(o => o.DueDate != null && o.DueDate < today, cancellationToken).ConfigureAwait(false);
        var dueSoon = await open.CountAsync(o => o.DueDate != null && o.DueDate >= today && o.DueDate <= weekEnd, cancellationToken)
            .ConfigureAwait(false);
        var fittings = await open.CountAsync(o => o.FittingDate != null && o.FittingDate >= today && o.FittingDate <= weekEnd, cancellationToken)
            .ConfigureAwait(false);

        DashboardMoneyDto? money = null;
        if (canManage)
        {
            var balances = orders
                .Where(o => o.Status != OrderStatus.Cancelled)
                .Select(o => o.TotalAmount -
                             (_db.Payments.Where(p => p.OrderId == o.Id && !p.IsVoided).Sum(p => (decimal?)p.Amount) ?? 0m))
                .Where(left => left > 0);
            // One aggregate round trip (was two scans of the same correlated query).
            var agg = await balances.GroupBy(_ => 1)
                .Select(g => new { Sum = g.Sum(), Count = g.Count() })
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            var outstanding = agg?.Sum ?? 0m;
            var withBalance = agg?.Count ?? 0;

            var todayStart = BusinessTime.StartOfDayUtc(today);
            var weekStart = BusinessTime.StartOfDayUtc(today.AddDays(-6));
            var tomorrow = BusinessTime.StartOfDayUtc(today.AddDays(1));
            var received = _db.Payments.AsNoTracking().Where(p => !p.IsVoided && p.RecordedAtUtc < tomorrow);
            var receivedToday = await received.Where(p => p.RecordedAtUtc >= todayStart)
                .SumAsync(p => (decimal?)p.Amount, cancellationToken).ConfigureAwait(false) ?? 0m;
            var receivedWeek = await received.Where(p => p.RecordedAtUtc >= weekStart)
                .SumAsync(p => (decimal?)p.Amount, cancellationToken).ConfigureAwait(false) ?? 0m;
            money = new DashboardMoneyDto(outstanding, withBalance, receivedToday, receivedWeek);
        }

        // Tailors see their own due and overdue rows. Counts above stay shop-wide, as they already were.
        var own = OwnWork(open);
        var dueTodayRows = await TakeAsync(
            own.Where(o => o.DueDate == today), MorningSort.Customer, cancellationToken).ConfigureAwait(false);
        var overdueRows = await TakeAsync(
            own.Where(o => o.DueDate != null && o.DueDate < today), MorningSort.Due, cancellationToken).ConfigureAwait(false);

        // Fittings today and ready-to-collect are the Workshop morning view. Starter gets null, not an empty list,
        // so the page can show the plan note instead of "nothing today".
        List<MorningSource>? fittingRows = null;
        List<MorningSource>? readyRows = null;
        if (officeTools)
        {
            fittingRows = await TakeAsync(
                open.Where(o => o.FittingDate == today), MorningSort.Customer, cancellationToken).ConfigureAwait(false);
            if (canManage)
            {
                // ReadyAtUtc arrives with the staff plan. Until then, oldest modified Ready order is "oldest ready".
                readyRows = await TakeAsync(
                    orders.Where(o => o.Status == OrderStatus.Ready), MorningSort.Modified, cancellationToken).ConfigureAwait(false);
            }
        }

        IReadOnlyList<TopOwingCustomerDto>? topOwing = null;
        if (canManage)
        {
            var owed = await _owed.TopOwingAsync(ListCap, cancellationToken).ConfigureAwait(false);
            topOwing = owed.IsSuccess ? owed.Value! : [];
        }

        var names = await NamesAsync(
            dueTodayRows.Concat(overdueRows).Concat(fittingRows ?? []).Concat(readyRows ?? []),
            cancellationToken).ConfigureAwait(false);

        var active = byStatus.Where(s => !OrderStatus.IsTerminal(s.Status)).Sum(s => s.Count);
        return new DashboardSummaryDto(
            active, overdue, dueSoon, fittings, byStatus, money, today,
            Map(dueTodayRows, names, today),
            Map(overdueRows, names, today),
            fittingRows is null ? null : Map(fittingRows, names, today),
            readyRows is null ? null : Map(readyRows, names, today),
            topOwing,
            officeTools);
    }

    /// <summary>Tailors only see orders assigned to them. No user id matches nothing.</summary>
    private IQueryable<Order> OwnWork(IQueryable<Order> open)
    {
        if (_currentUser.Role != BusinessRole.Tailor)
        {
            return open;
        }

        var id = _currentUser.UserId;
        return string.IsNullOrEmpty(id)
            ? open.Where(_ => false)
            : open.Where(o => o.AssignedToUserId == id);
    }

    private async Task<List<MorningSource>> TakeAsync(
        IQueryable<Order> orders, MorningSort sort, CancellationToken cancellationToken)
    {
        // Order on the columns, then project. Ordering a constructed row does not translate.
        var joined =
            from o in orders
            join c in _db.Customers.AsNoTracking() on o.CustomerId equals c.Id
            select new { o.Id, o.DisplayRef, Name = c.Name, o.Status, o.DueDate, o.AssignedToUserId, o.DateModifiedUtc };
        var ordered = sort switch
        {
            MorningSort.Due => joined.OrderBy(x => x.DueDate).ThenBy(x => x.Id),
            MorningSort.Modified => joined.OrderBy(x => x.DateModifiedUtc).ThenBy(x => x.Id),
            _ => joined.OrderBy(x => x.Name).ThenBy(x => x.Id)
        };
        var rows = await ordered.Take(ListCap).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(x => new MorningSource(
            x.Id, x.DisplayRef, x.Name, x.Status, x.DueDate, x.AssignedToUserId, x.DateModifiedUtc)).ToList();
    }

    private async Task<IReadOnlyDictionary<string, string>> NamesAsync(
        IEnumerable<MorningSource> rows, CancellationToken cancellationToken)
    {
        var ids = rows
            .Select(r => r.AssignedToUserId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .Cast<string>()
            .ToList();
        return await _db.MemberNamesAsync(ids, cancellationToken).ConfigureAwait(false);
    }

    private static IReadOnlyList<MorningOrderDto> Map(
        IReadOnlyList<MorningSource> rows, IReadOnlyDictionary<string, string> names, DateOnly today) =>
        rows.Select(r =>
        {
            string? assignee = null;
            if (r.AssignedToUserId is { Length: > 0 } id
                && names.TryGetValue(id, out var name)
                && name.Length > 0)
            {
                assignee = name;
            }

            return new MorningOrderDto(
                r.Id, r.DisplayRef, r.CustomerName, r.Status, r.DueDate, assignee,
                OrderStatus.IsOverdue(r.Status, r.DueDate, today));
        }).ToList();

    private enum MorningSort { Customer, Due, Modified }

    private sealed record MorningSource(
        string Id,
        string DisplayRef,
        string CustomerName,
        string Status,
        DateOnly? DueDate,
        string? AssignedToUserId,
        DateTimeOffset DateModifiedUtc);
}
