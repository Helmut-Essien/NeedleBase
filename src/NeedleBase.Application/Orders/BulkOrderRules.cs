using NeedleBase.Domain.Common;

namespace NeedleBase.Application.Orders;

/// <summary>
/// Bulk status and assign on the web Orders list (web-plan O3). Owner/Manager and Workshop office tools only.
/// At most <see cref="MaxIds"/> orders; each one then goes through the single-order rules.
/// </summary>
public static class BulkOrderRules
{
    public const int MaxIds = 100;

    public const string ForbiddenCode = "ORDER_BULK_FORBIDDEN";

    public const string ForbiddenMessage = "Only the owner or a manager can change several orders at once.";

    public const string EmptyMessage = "Select at least one order.";

    public const string TooManyMessage = "You can change up to 100 orders at a time.";

    public const string ChooseStatusMessage = "Choose a status.";

    /// <summary>
    /// Drops blanks, keeps the first of each id, and refuses an empty selection or more than <see cref="MaxIds"/>
    /// non-blank ids (duplicates count toward the cap, so a huge repeat list is refused before any change).
    /// </summary>
    public static BulkIdList Normalize(IEnumerable<string>? raw)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ids = new List<string>();
        var nonBlank = 0;
        foreach (var item in raw ?? [])
        {
            var id = item?.Trim();
            if (string.IsNullOrEmpty(id))
            {
                continue;
            }

            nonBlank++;
            if (nonBlank > MaxIds)
            {
                return new BulkIdList(BulkOrderError.TooMany, []);
            }

            if (seen.Add(id))
            {
                ids.Add(id);
            }
        }

        return ids.Count == 0
            ? new BulkIdList(BulkOrderError.Empty, [])
            : new BulkIdList(null, ids);
    }
}

/// <summary>Ids ready to apply, or a whole-request error (nothing is changed).</summary>
public readonly record struct BulkIdList(BulkOrderError? Error, IReadOnlyList<string> Ids);
