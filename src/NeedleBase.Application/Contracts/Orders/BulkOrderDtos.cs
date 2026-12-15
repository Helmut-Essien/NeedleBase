namespace NeedleBase.Application.Contracts.Orders;

/// <summary>One order in a bulk status or assign result (web-plan O3).</summary>
public static class BulkItemOutcome
{
    public const string Updated = "Updated";
    public const string Skipped = "Skipped";
    public const string Failed = "Failed";
}

/// <summary>Stable reason on a skipped or failed item. The website turns these into plain sentences.</summary>
public static class BulkItemReason
{
    public const string AlreadyCollected = "already_collected";
    public const string AlreadyCancelled = "already_cancelled";
    public const string AlreadyStatus = "already_status";
    public const string AlreadyAssigned = "already_assigned";
    public const string NotFound = "not_found";

    /// <summary>The order became collected or cancelled between the check and the save.</summary>
    public const string Locked = "locked";
}

public sealed record BulkOrderItemResult(string Id, string Outcome, string? Reason);

public sealed record BulkOrdersResult(int Updated, int Skipped, int Failed, IReadOnlyList<BulkOrderItemResult> Items)
{
    public static BulkOrdersResult From(IReadOnlyList<BulkOrderItemResult> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return new BulkOrdersResult(
            items.Count(i => i.Outcome == BulkItemOutcome.Updated),
            items.Count(i => i.Outcome == BulkItemOutcome.Skipped),
            items.Count(i => i.Outcome == BulkItemOutcome.Failed),
            items);
    }
}

public sealed class BulkOrderStatusRequest
{
    public List<string>? Ids { get; set; }

    public string? Status { get; set; }
}

public sealed class BulkOrderAssigneeRequest
{
    public List<string>? Ids { get; set; }

    /// <summary>An active team member, or blank to clear the assignee.</summary>
    public string? AssignedToUserId { get; set; }
}
