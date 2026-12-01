using NeedleBase.Application.Common;

namespace NeedleBase.Application.Owed;

/// <summary>
/// Age of an unpaid balance (Accra calendar). Due date in the past wins; otherwise the order's created day.
/// Future or today due dates are "Not due yet".
/// </summary>
public static class OwedAge
{
    public const string NotDueYet = "not-due";
    public const string Days1To30 = "1-30";
    public const string Days31To60 = "31-60";
    public const string Days61To90 = "61-90";
    public const string Over90 = "over-90";

    public static readonly IReadOnlyList<string> All =
    [
        NotDueYet, Days1To30, Days31To60, Days61To90, Over90
    ];

    public static string Display(string bucket) => bucket switch
    {
        NotDueYet => "Not due yet",
        Days1To30 => "1–30 days",
        Days31To60 => "31–60 days",
        Days61To90 => "61–90 days",
        Over90 => "Over 90 days",
        _ => bucket
    };

    public static bool IsValid(string? bucket) =>
        bucket is NotDueYet or Days1To30 or Days31To60 or Days61To90 or Over90;

    /// <summary>
    /// Age days for sorting/filters (0 when not due yet). Bucket is the stable key in <see cref="All"/>.
    /// </summary>
    public static (string Bucket, int AgeDays, bool NotDueYet) Classify(
        DateOnly? dueDate, DateTimeOffset createdAtUtc, DateOnly today)
    {
        if (dueDate is { } due && due >= today)
        {
            return (NotDueYet, 0, true);
        }

        var anchor = dueDate is { } past && past < today
            ? past
            : BusinessTime.Today(createdAtUtc);
        var ageDays = Math.Max(0, today.DayNumber - anchor.DayNumber);
        return (BucketFor(ageDays), ageDays, false);
    }

    public static string BucketFor(int ageDays) => ageDays switch
    {
        <= 30 => Days1To30,
        <= 60 => Days31To60,
        <= 90 => Days61To90,
        _ => Over90
    };
}
