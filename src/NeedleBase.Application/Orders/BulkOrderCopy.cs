using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Orders;

/// <summary>Plain sentences for the bulk bar's confirm step and the result line (web-plan O3).</summary>
public static class BulkOrderCopy
{
    public static string StatusConfirm(int count, string status)
    {
        var name = OrderStatus.DisplayName(status);
        return $"Change {Orders(count)} to {name}? Customers who opted in will get the usual message.";
    }

    public static string AssignConfirm(int count, string? staffName) =>
        string.IsNullOrWhiteSpace(staffName)
            ? $"Clear the assignee on {Orders(count)}?"
            : $"Assign {Orders(count)} to {staffName.Trim()}?";

    /// <summary>"12 orders updated. 2 skipped: already collected." Parts with a zero count are left out.</summary>
    public static string Result(BulkOrdersResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var parts = new List<string>();
        if (result.Updated == 1)
        {
            parts.Add("1 order updated.");
        }
        else if (result.Updated > 1)
        {
            parts.Add($"{result.Updated} orders updated.");
        }

        AppendGroups(parts, result.Items, BulkItemOutcome.Skipped, "skipped");
        AppendGroups(parts, result.Items, BulkItemOutcome.Failed, "failed");
        return parts.Count == 0 ? "No orders were changed." : string.Join(" ", parts);
    }

    public static string ReasonText(string? reason) => reason switch
    {
        BulkItemReason.AlreadyCollected => "already collected",
        BulkItemReason.AlreadyCancelled => "already cancelled",
        BulkItemReason.AlreadyStatus => "already at that status",
        BulkItemReason.AlreadyAssigned => "already assigned",
        BulkItemReason.NotFound => "not found",
        BulkItemReason.Locked => "already collected or cancelled",
        _ => "couldn't be changed"
    };

    private static void AppendGroups(List<string> parts, IReadOnlyList<BulkOrderItemResult> items, string outcome, string verb)
    {
        var groups = items.Where(i => i.Outcome == outcome)
            .GroupBy(i => i.Reason ?? string.Empty)
            .OrderBy(g => ReasonRank(g.Key));
        foreach (var group in groups)
        {
            parts.Add($"{group.Count()} {verb}: {ReasonText(group.Key)}.");
        }
    }

    private static int ReasonRank(string reason) => reason switch
    {
        BulkItemReason.AlreadyCollected => 0,
        BulkItemReason.AlreadyCancelled => 1,
        BulkItemReason.AlreadyStatus => 2,
        BulkItemReason.AlreadyAssigned => 3,
        BulkItemReason.Locked => 4,
        BulkItemReason.NotFound => 5,
        _ => 6
    };

    private static string Orders(int count) => count == 1 ? "1 order" : $"{count} orders";
}
