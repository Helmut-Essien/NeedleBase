namespace NeedleBase.Application.Reports;

/// <summary>Named periods on the Any period page (web-reports R3). Each one is a range <see cref="ReportRules"/> accepts.</summary>
public static class ReportPresets
{
    public const string ThisMonth = "this-month";
    public const string LastMonth = "last-month";
    public const string ThisQuarter = "this-quarter";
    public const string LastQuarter = "last-quarter";
    public const string ThisYear = "this-year";
    public const string LastYear = "last-year";
    public const string Last12Months = "last-12-months";
    public const string Custom = "custom";

    public static readonly IReadOnlyList<(string Value, string Label)> All =
    [
        (ThisMonth, "This month"),
        (LastMonth, "Last month"),
        (ThisQuarter, "This quarter"),
        (LastQuarter, "Last quarter"),
        (ThisYear, "This year"),
        (LastYear, "Last year"),
        (Last12Months, "Last 12 months"),
        (Custom, "Choose dates")
    ];

    /// <summary>False for <see cref="Custom"/>, an unknown name, or a period the range rules reject.</summary>
    public static bool TryResolve(string? preset, DateOnly today, out DateOnly from, out DateOnly to)
    {
        from = default;
        to = default;
        if (string.IsNullOrWhiteSpace(preset) || preset == Custom)
        {
            return false;
        }

        var (start, end) = preset.Trim() switch
        {
            ThisMonth => (ReportRules.FirstOfMonth(today), today),
            LastMonth => LastMonthOf(today),
            ThisQuarter => (QuarterStart(today), today),
            LastQuarter => PreviousQuarter(today),
            ThisYear => (new DateOnly(today.Year, 1, 1), today),
            LastYear => (new DateOnly(today.Year - 1, 1, 1), new DateOnly(today.Year - 1, 12, 31)),
            Last12Months => (ReportRules.FirstOfMonth(today).AddMonths(-11), today),
            _ => ((DateOnly?)null, (DateOnly?)null)
        };
        if (start is not { } s || end is not { } e)
        {
            return false;
        }

        if (s < ReportRules.EarliestMonth)
        {
            s = ReportRules.EarliestMonth;
        }

        return ReportRules.TryResolveRange(s, e, today, out from, out to);
    }

    private static (DateOnly From, DateOnly To) LastMonthOf(DateOnly today)
    {
        var first = ReportRules.FirstOfMonth(today).AddMonths(-1);
        return (first, new DateOnly(first.Year, first.Month, DateTime.DaysInMonth(first.Year, first.Month)));
    }

    private static DateOnly QuarterStart(DateOnly day) => new(day.Year, ((day.Month - 1) / 3) * 3 + 1, 1);

    private static (DateOnly From, DateOnly To) PreviousQuarter(DateOnly today)
    {
        var start = QuarterStart(today).AddMonths(-3);
        var end = QuarterStart(today).AddDays(-1);
        return (start, end);
    }
}
