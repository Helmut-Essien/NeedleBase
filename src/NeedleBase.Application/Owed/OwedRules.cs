using NeedleBase.Application.Payments;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Owed;

/// <summary>Who-owes-me filters, sort keys and access (Owner/Manager only — same as payments).</summary>
public static class OwedRules
{
    public const string ForbiddenMessage = "Only the shop owner or a manager can see money owed.";

    public const string SortOldest = "oldest";
    public const string SortBiggest = "biggest";
    public const string SortName = "name";

    public static readonly IReadOnlyList<string> Sorts = [SortOldest, SortBiggest, SortName];

    /// <summary>Order-status filter: any (default), active open work, Ready, or Collected.</summary>
    public const string StatusAny = "any";
    public const string StatusActive = "active";
    public const string StatusReady = "ready";
    public const string StatusCollected = "collected";

    public static readonly IReadOnlyList<string> StatusFilters =
        [StatusAny, StatusActive, StatusReady, StatusCollected];

    /// <summary>How many owing orders are embedded on each customer row (rest via the customer page).</summary>
    public const int OrdersPerCustomer = 10;

    public static bool CanView(string? role) => PaymentRules.CanManage(role);

    public static bool IsValidSort(string? sort) =>
        string.IsNullOrWhiteSpace(sort) || Sorts.Contains(sort.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string NormalizeSort(string? sort)
    {
        var s = sort?.Trim();
        if (string.IsNullOrEmpty(s))
        {
            return SortOldest;
        }

        return Sorts.FirstOrDefault(x => x.Equals(s, StringComparison.OrdinalIgnoreCase)) ?? SortOldest;
    }

    public static bool IsValidStatusFilter(string? status) =>
        string.IsNullOrWhiteSpace(status) || StatusFilters.Contains(status.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string NormalizeStatusFilter(string? status)
    {
        var s = status?.Trim();
        if (string.IsNullOrEmpty(s))
        {
            return StatusAny;
        }

        return StatusFilters.FirstOrDefault(x => x.Equals(s, StringComparison.OrdinalIgnoreCase)) ?? StatusAny;
    }

    public static bool OrderMatchesStatus(string orderStatus, string statusFilter) => statusFilter switch
    {
        StatusActive => OrderStatus.Active.Contains(orderStatus),
        StatusReady => orderStatus == OrderStatus.Ready,
        StatusCollected => orderStatus == OrderStatus.Collected,
        _ => true
    };

    /// <summary>Positive balance only; cancelled orders never owe; overpayments are listed separately.</summary>
    public static decimal Balance(decimal totalAmount, decimal paidNonVoided) => totalAmount - paidNonVoided;
}
