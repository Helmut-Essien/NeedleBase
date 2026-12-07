using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Common;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Orders;

public interface IBulkOrderService
{
    Task<BulkOrderCall> SetStatusAsync(BulkOrderStatusRequest request, CancellationToken cancellationToken = default);

    Task<BulkOrderCall> SetAssigneeAsync(BulkOrderAssigneeRequest request, CancellationToken cancellationToken = default);
}

public enum BulkOrderError
{
    None = 0,
    Forbidden,
    OfficeToolsNotAllowed,
    Empty,
    TooMany,
    StatusInvalid,
    AssigneeInvalid
}

public sealed record BulkOrderCall(BulkOrdersResult? Result, BulkOrderError Error)
{
    public bool IsSuccess => Error == BulkOrderError.None && Result is not null;

    public static BulkOrderCall Ok(BulkOrdersResult result) => new(result, BulkOrderError.None);

    public static BulkOrderCall Fail(BulkOrderError error) => new(null, error);
}

/// <summary>
/// Applies a status or assignee to many orders (web-plan O3). Each order that actually changes goes through
/// <see cref="IOrderService"/>, so the usual audit row, customer email and assignment email still happen.
/// Orders already collected, cancelled, or already at the target are skipped and left untouched.
/// One <c>order.bulk_changed</c> summary is written when the call is allowed to run.
/// </summary>
public sealed class BulkOrderService : IBulkOrderService
{
    private readonly IApplicationDbContext _db;
    private readonly IOrderService _orders;
    private readonly ICurrentUser _currentUser;
    private readonly IPlanAccess _plans;
    private readonly IAuditLog _audit;

    public BulkOrderService(
        IApplicationDbContext db,
        IOrderService orders,
        ICurrentUser currentUser,
        IPlanAccess plans,
        IAuditLog audit)
    {
        _db = db;
        _orders = orders;
        _currentUser = currentUser;
        _plans = plans;
        _audit = audit;
    }

    public Task<BulkOrderCall> SetStatusAsync(BulkOrderStatusRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var status = request.Status?.Trim();
        return ApplyAsync(
            request.Ids,
            OrderStatus.IsValid(status) ? null : BulkOrderError.StatusInvalid,
            "status",
            status,
            assigneeId: null,
            cancellationToken);
    }

    public Task<BulkOrderCall> SetAssigneeAsync(BulkOrderAssigneeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var assignee = string.IsNullOrWhiteSpace(request.AssignedToUserId) ? null : request.AssignedToUserId.Trim();
        return ApplyAsync(request.Ids, extraGate: null, "assign", status: null, assignee, cancellationToken);
    }

    private async Task<BulkOrderCall> ApplyAsync(
        IEnumerable<string>? rawIds,
        BulkOrderError? extraGate,
        string kind,
        string? status,
        string? assigneeId,
        CancellationToken cancellationToken)
    {
        var businessId = _currentUser.BusinessId;
        if (string.IsNullOrEmpty(businessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        if (!OrderEditor.CanEdit(_currentUser.Role))
        {
            return BulkOrderCall.Fail(BulkOrderError.Forbidden);
        }

        if (!await _plans.HasOfficeToolsAsync(businessId, cancellationToken).ConfigureAwait(false))
        {
            return BulkOrderCall.Fail(BulkOrderError.OfficeToolsNotAllowed);
        }

        var ids = BulkOrderRules.Normalize(rawIds);
        if (ids.Error is { } idError)
        {
            return BulkOrderCall.Fail(idError);
        }

        if (extraGate is { } gate)
        {
            return BulkOrderCall.Fail(gate);
        }

        if (kind == "assign" && assigneeId is not null && !await IsActiveMemberAsync(assigneeId, cancellationToken).ConfigureAwait(false))
        {
            return BulkOrderCall.Fail(BulkOrderError.AssigneeInvalid);
        }

        var lookupIds = ids.Ids.Where(id => id.Length <= FieldLimits.Id).ToList();
        List<Row> rows = [];
        if (lookupIds.Count > 0)
        {
            rows = await _db.Orders.AsNoTracking()
                .Where(o => lookupIds.Contains(o.Id))
                .Select(o => new Row(o.Id, o.Status, o.AssignedToUserId))
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        }
        var byId = rows.ToDictionary(r => r.Id, StringComparer.Ordinal);

        var items = new List<BulkOrderItemResult>(ids.Ids.Count);
        foreach (var id in ids.Ids)
        {
            items.Add(kind == "status"
                ? await ApplyStatusAsync(id, status!, byId, cancellationToken).ConfigureAwait(false)
                : await ApplyAssigneeAsync(id, assigneeId, byId, cancellationToken).ConfigureAwait(false));
        }

        var result = BulkOrdersResult.From(items);
        await _audit.WriteAsync(
            new AuditEntry(
                AuditActions.OrderBulkChanged,
                Summary(kind, status, result),
                businessId,
                _currentUser.UserId,
                _currentUser.Role,
                "order"),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return BulkOrderCall.Ok(result);
    }

    private async Task<BulkOrderItemResult> ApplyStatusAsync(
        string id,
        string status,
        Dictionary<string, Row> byId,
        CancellationToken cancellationToken)
    {
        if (!byId.TryGetValue(id, out var row))
        {
            return new BulkOrderItemResult(id, BulkItemOutcome.Failed, BulkItemReason.NotFound);
        }

        if (string.Equals(row.Status, status, StringComparison.Ordinal))
        {
            return new BulkOrderItemResult(id, BulkItemOutcome.Skipped, BulkItemReason.AlreadyStatus);
        }

        if (SkipTerminal(row.Status) is { } terminal)
        {
            return new BulkOrderItemResult(id, BulkItemOutcome.Skipped, terminal);
        }

        var updated = await _orders.UpdateStatusAsync(id, new UpdateOrderStatusRequest { Status = status }, cancellationToken)
            .ConfigureAwait(false);
        return FromOrder(id, updated.Error);
    }

    private async Task<BulkOrderItemResult> ApplyAssigneeAsync(
        string id,
        string? assigneeId,
        Dictionary<string, Row> byId,
        CancellationToken cancellationToken)
    {
        if (!byId.TryGetValue(id, out var row))
        {
            return new BulkOrderItemResult(id, BulkItemOutcome.Failed, BulkItemReason.NotFound);
        }

        if (SkipTerminal(row.Status) is { } terminal)
        {
            return new BulkOrderItemResult(id, BulkItemOutcome.Skipped, terminal);
        }

        if (string.Equals(row.AssignedToUserId, assigneeId, StringComparison.Ordinal))
        {
            return new BulkOrderItemResult(id, BulkItemOutcome.Skipped, BulkItemReason.AlreadyAssigned);
        }

        var updated = await _orders.UpdateAssigneeAsync(
            id,
            new UpdateOrderAssigneeRequest { AssignedToUserId = assigneeId },
            cancellationToken).ConfigureAwait(false);
        return FromOrder(id, updated.Error);
    }

    private static BulkOrderItemResult FromOrder(string id, OrderError error) => error switch
    {
        OrderError.None => new BulkOrderItemResult(id, BulkItemOutcome.Updated, null),
        OrderError.NotFound => new BulkOrderItemResult(id, BulkItemOutcome.Failed, BulkItemReason.NotFound),
        OrderError.Locked => new BulkOrderItemResult(id, BulkItemOutcome.Skipped, BulkItemReason.Locked),
        _ => new BulkOrderItemResult(id, BulkItemOutcome.Failed, null)
    };

    private static string? SkipTerminal(string status) => status switch
    {
        OrderStatus.Collected => BulkItemReason.AlreadyCollected,
        OrderStatus.Cancelled => BulkItemReason.AlreadyCancelled,
        _ => null
    };

    private async Task<bool> IsActiveMemberAsync(string userId, CancellationToken cancellationToken) =>
        await _db.StaffMemberships.AsNoTracking()
            .AnyAsync(m => m.UserId == userId && m.IsActive, cancellationToken)
            .ConfigureAwait(false);

    private static string Summary(string kind, string? status, BulkOrdersResult result)
    {
        var what = kind == "status"
            ? $"Bulk status change to {OrderStatus.DisplayName(status ?? string.Empty)}"
            : "Bulk assign";
        return $"{what}: {result.Updated} updated, {result.Skipped} skipped, {result.Failed} failed.";
    }

    private sealed record Row(string Id, string Status, string? AssignedToUserId);
}
