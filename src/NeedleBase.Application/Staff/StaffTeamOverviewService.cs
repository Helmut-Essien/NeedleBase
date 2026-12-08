using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Staff;

public interface IStaffTeamOverviewService
{
    /// <summary>Active staff plus Unassigned workload. Caller must be Owner/Manager (Api policy).</summary>
    Task<StaffNowOverviewDto> GetNowAsync(CancellationToken cancellationToken = default);

    /// <summary>Static Who can do what table (no database).</summary>
    StaffPermissionsDto GetPermissions();
}

/// <summary>Team overview → Right now (S2). Tenant-filtered; deactivated members are omitted.</summary>
public sealed class StaffTeamOverviewService : IStaffTeamOverviewService
{
    private readonly IApplicationDbContext _db;
    private readonly IClock _clock;

    public StaffTeamOverviewService(IApplicationDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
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
        return new StaffNowOverviewDto(justYou ? [] : people, justYou);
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
