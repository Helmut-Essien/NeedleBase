using System.Globalization;

namespace NeedleBase.Application.Common;

/// <summary>
/// Accra calendar dates from query strings (<c>yyyy-MM-dd</c>). Used by filters and by
/// <c>ReportRules.TryResolveRange</c> (web-plan D2). Store instants as UTC; these helpers only deal in dates.
/// </summary>
public static class FilterDates
{
    /// <summary>Latest year accepted for open-ended filters (activity log, etc.). Closed report ranges use today instead.</summary>
    public const int MaxYear = 2100;

    /// <summary>
    /// Parses <c>yyyy-MM-dd</c>. Blank → null (not an error). Rejects other shapes and dates before
    /// 1 Jan 2020 or after 31 Dec <see cref="MaxYear"/>.
    /// </summary>
    public static DateOnly? TryParse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!DateOnly.TryParseExact(
                value.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var day))
        {
            return null;
        }

        // Same floor as ReportRules.EarliestMonth (kept here so Common does not depend on Reports).
        var earliest = new DateOnly(2020, 1, 1);
        var latest = new DateOnly(MaxYear, 12, 31);
        return day < earliest || day > latest ? null : day;
    }

    /// <summary>Formats for a date input or query string.</summary>
    public static string Format(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// UTC half-open window for Accra calendar days: <c>[from, toInclusive+1day)</c>.
    /// Caller must ensure <paramref name="from"/> ≤ <paramref name="toInclusive"/>.
    /// </summary>
    public static (DateTimeOffset FromUtc, DateTimeOffset ToUtcExclusive) UtcWindow(DateOnly from, DateOnly toInclusive) =>
        (BusinessTime.StartOfDayUtc(from), BusinessTime.StartOfDayUtc(toInclusive.AddDays(1)));
}
