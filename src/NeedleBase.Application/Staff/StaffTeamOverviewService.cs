using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Staff;

public interface IStaffTeamOverviewService
{
    /// <summary>Active staff plus Unassigned workload. Caller must be Owner/Manager (Api policy).</summary>
    Task<StaffNowOverviewDto> GetNowAsync(CancellationToken cancellationToken = default);

    /// <summary>Static Who can do what table (no database).</summary>
    StaffPermissionsDto GetPermissions();

    /// <summary>
    /// Finished figures for Accra <paramref name="from"/>–<paramref name="to"/> inclusive (Workshop+).
    /// Error codes: <see cref="OfficeToolsRules.NotAllowedCode"/>, <see cref="StaffTeamRules.RangeInvalidCode"/>.
    /// </summary>
    Task<StaffFinishedCall> GetFinishedAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default);
}

/// <summary>Finished overview result, or a stable error code.</summary>
public sealed record StaffFinishedCall(string? ErrorCode, StaffFinishedOverviewDto? Overview)
{
    public static StaffFinishedCall Ok(StaffFinishedOverviewDto overview) => new(null, overview);
    public static StaffFinishedCall Fail(string code) => new(code, null);
}

/// <summary>Team overview → Right now and Finished (S2–S3). Tenant-filtered.</summary>
public sealed class StaffTeamOverviewService : IStaffTeamOverviewService
{
    private readonly IApplicationDbContext _db;
    private readonly IClock _clock;
    private readonly IPlanAccess _plans;
    private readonly ICurrentUser _currentUser;

    public StaffTeamOverviewService(
        IApplicationDbContext db, IClock clock, IPlanAccess plans, ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _plans = plans;
        _currentUser = currentUser;
    }

    public StaffPermissionsDto GetPermissions() => StaffTeamRules.Permissions();

    public async Task<StaffNowOverviewDto> GetNowAsync(CancellationToken cancellationToken = default)
    {
        var today = BusinessTime.Today(_clock.UtcNow);
        var weekEnd = today.AddDays(StaffTeamRules.DueThisWeekDays);

        var members = await _db.StaffMemberships.AsNoTracking()
            .Where(m => m.IsActive)
            .OrderBy(m => m.UserId)
            .Select(m => new { m.UserId, m.Role })
            .Take(500)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var open = await _db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Collected && o.Status != OrderStatus.Cancelled)
            .Select(o => new OpenOrder(o.Id, o.AssignedToUserId, o.DueDate))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var piecesByOrder = await PiecesAsync(open.Select(o => o.Id).ToList(), cancellationToken).ConfigureAwait(false);

        var nameIds = members.Select(m => m.UserId).ToList();
        var names = await _db.MemberNamesAsync(nameIds, cancellationToken).ConfigureAwait(false);

        var byAssignee = open.GroupBy(o => o.AssignedToUserId ?? string.Empty, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<OpenOrder>)g.ToList(), StringComparer.Ordinal);

        var people = new List<StaffNowPersonDto>(members.Count + 1);

        if (byAssignee.TryGetValue(string.Empty, out var unassigned) && unassigned.Count > 0)
        {
            people.Add(ToPerson(null, StaffTeamRules.UnassignedName, string.Empty, unassigned, piecesByOrder, today, weekEnd));
        }

        foreach (var m in members
                     .OrderByDescending(m => m.Role == BusinessRole.Owner)
                     .ThenBy(m => names.TryGetValue(m.UserId, out var n) ? n : m.UserId, StringComparer.OrdinalIgnoreCase))
        {
            byAssignee.TryGetValue(m.UserId, out var rows);
            rows ??= [];
            var name = names.TryGetValue(m.UserId, out var display) && display.Length > 0
                ? display
                : "Team member";
            people.Add(ToPerson(m.UserId, name, m.Role, rows, piecesByOrder, today, weekEnd));
        }

        var justYou = members.Count <= 1 && people.All(p => p.UserId is not null);
        if (justYou)
        {
            return new StaffNowOverviewDto([], JustYou: true, AveragePieces: 0);
        }

        var average = StaffTeamRules.AveragePieces(people);
        for (var i = 0; i < people.Count; i++)
        {
            var p = people[i];
            people[i] = p with { IsBusy = StaffTeamRules.IsBusy(p.Pieces, average) };
        }

        return new StaffNowOverviewDto(people, JustYou: false, AveragePieces: average);
    }

    public async Task<StaffFinishedCall> GetFinishedAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            return StaffFinishedCall.Fail(StaffTeamRules.RangeInvalidCode);
        }

        if (!await _plans.HasOfficeToolsAsync(_currentUser.BusinessId, cancellationToken).ConfigureAwait(false))
        {
            return StaffFinishedCall.Fail(OfficeToolsRules.NotAllowedCode);
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        // No dates → this Accra month; otherwise both ends required (custom ≤ 12 months).
        var preset = from is null && to is null ? StaffTeamRules.PresetThisMonth : StaffTeamRules.PresetCustom;
        if (!StaffTeamRules.TryResolveFinishedPeriod(preset, from, to, today, out _, out var rangeFrom, out var rangeTo))
        {
            return StaffFinishedCall.Fail(StaffTeamRules.RangeInvalidCode);
        }

        var (fromUtc, toUtc) = FilterDates.UtcWindow(rangeFrom, rangeTo);

        var readyRows = await _db.Orders.AsNoTracking()
            .Where(o => o.ReadyAtUtc != null && o.ReadyAtUtc >= fromUtc && o.ReadyAtUtc < toUtc)
            .Select(o => new ReadyRow(o.Id, o.ReadyByUserId, o.ReadyAtUtc!.Value, o.CreatedAtUtc, o.DueDate))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var collectedByUser = await _db.Orders.AsNoTracking()
            .Where(o => o.CollectedAtUtc != null && o.CollectedAtUtc >= fromUtc && o.CollectedAtUtc < toUtc)
            .GroupBy(o => o.ReadyByUserId ?? string.Empty)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var figuresStartUtc = await _db.Orders.AsNoTracking()
            .Where(o => o.ReadyAtUtc != null)
            .OrderBy(o => o.ReadyAtUtc)
            .Select(o => o.ReadyAtUtc)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        DateOnly? figuresStart = figuresStartUtc is { } first
            ? DateOnly.FromDateTime(BusinessTime.ToLocal(first).DateTime)
            : null;

        var piecesByOrder = await PiecesAsync(readyRows.Select(r => r.Id).ToList(), cancellationToken)
            .ConfigureAwait(false);

        var collectedMap = collectedByUser.ToDictionary(x => x.UserId, x => x.Count, StringComparer.Ordinal);

        var userIds = readyRows.Select(r => r.ReadyByUserId)
            .Concat(collectedByUser.Select(c => string.IsNullOrEmpty(c.UserId) ? null : c.UserId))
            .Where(id => !string.IsNullOrEmpty(id))
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var memberships = await _db.StaffMemberships.AsNoTracking()
            .Where(m => userIds.Contains(m.UserId))
            .Select(m => new { m.UserId, m.Role, m.IsActive })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var membershipById = memberships.ToDictionary(m => m.UserId, StringComparer.Ordinal);
        var names = await _db.MemberNamesAsync(userIds, cancellationToken).ConfigureAwait(false);

        var readyByUser = readyRows
            .GroupBy(r => r.ReadyByUserId ?? string.Empty, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var keys = readyByUser.Keys
            .Concat(collectedMap.Keys)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var people = new List<StaffFinishedPersonDto>(keys.Count);
        foreach (var key in keys)
        {
            readyByUser.TryGetValue(key, out var ready);
            ready ??= [];
            collectedMap.TryGetValue(key, out var collected);

            var pieces = 0;
            var onTime = 0;
            var eligible = 0;
            double daySum = 0;
            foreach (var row in ready)
            {
                pieces += piecesByOrder.GetValueOrDefault(row.Id);
                daySum += (row.ReadyAtUtc - row.CreatedAtUtc).TotalDays;
                if (row.DueDate is { } due)
                {
                    eligible++;
                    var readyDay = DateOnly.FromDateTime(BusinessTime.ToLocal(row.ReadyAtUtc).DateTime);
                    if (readyDay <= due)
                    {
                        onTime++;
                    }
                }
            }

            double? averageDays = ready.Count > 0
                ? Math.Round(daySum / ready.Count, 1, MidpointRounding.AwayFromZero)
                : null;

            if (string.IsNullOrEmpty(key))
            {
                people.Add(new StaffFinishedPersonDto(
                    null, StaffTeamRules.UnassignedName, string.Empty, false,
                    ready.Count, collected, pieces, onTime, eligible, averageDays));
                continue;
            }

            membershipById.TryGetValue(key, out var membership);
            var isFormer = membership is null || !membership.IsActive;
            var role = membership?.Role ?? string.Empty;
            var name = names.TryGetValue(key, out var display) && display.Length > 0
                ? display
                : "Team member";
            people.Add(new StaffFinishedPersonDto(
                key, name, role, isFormer,
                ready.Count, collected, pieces, onTime, eligible, averageDays));
        }

        people = people
            .OrderBy(p => p.UserId is null ? 0 : 1)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return StaffFinishedCall.Ok(new StaffFinishedOverviewDto(people, rangeFrom, rangeTo, figuresStart));
    }

    private static StaffNowPersonDto ToPerson(
        string? userId,
        string name,
        string role,
        IReadOnlyList<OpenOrder> orders,
        IReadOnlyDictionary<string, int> piecesByOrder,
        DateOnly today,
        DateOnly weekEnd)
    {
        var pieces = 0;
        var overdue = 0;
        var dueWeek = 0;
        DateOnly? next = null;
        foreach (var o in orders)
        {
            pieces += piecesByOrder.GetValueOrDefault(o.Id);
            if (o.DueDate is not { } due)
            {
                continue;
            }

            if (due < today)
            {
                overdue++;
            }
            else if (due <= weekEnd)
            {
                dueWeek++;
            }

            if (next is null || due < next)
            {
                next = due;
            }
        }

        return new StaffNowPersonDto(userId, name, role, orders.Count, pieces, overdue, dueWeek, next);
    }

    private sealed record OpenOrder(string Id, string? AssignedToUserId, DateOnly? DueDate);

    private sealed record ReadyRow(
        string Id, string? ReadyByUserId, DateTimeOffset ReadyAtUtc, DateTimeOffset CreatedAtUtc, DateOnly? DueDate);

    private async Task<Dictionary<string, int>> PiecesAsync(IReadOnlyList<string> orderIds, CancellationToken cancellationToken)
    {
        if (orderIds.Count == 0)
        {
            return new Dictionary<string, int>(StringComparer.Ordinal);
        }

        var sums = await _db.OrderLines.AsNoTracking()
            .Where(l => orderIds.Contains(l.OrderId))
            .GroupBy(l => l.OrderId)
            .Select(g => new { g.Key, Qty = g.Sum(l => l.Quantity) })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return sums.ToDictionary(x => x.Key, x => x.Qty, StringComparer.Ordinal);
    }
}
