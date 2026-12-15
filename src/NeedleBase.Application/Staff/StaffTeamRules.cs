using System.Globalization;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Expenses;
using NeedleBase.Application.Orders;
using NeedleBase.Application.Payments;
using NeedleBase.Application.Reports;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Staff;

/// <summary>
/// Team overview copy, Finished periods, and the Who can do what table. Every Yes/No comes from the same
/// role rules the app uses, so the table cannot drift from invite, payments, orders or reports.
/// </summary>
public static class StaffTeamRules
{
    public const string ViewNow = "now";
    public const string ViewFinished = "finished";
    public const string ViewPermissions = "permissions";

    public const string ForbiddenMessage = "Only the owner or a manager can see the team overview.";
    public const string EmptyNow = "It's just you for now. Invite staff from the Staff page.";
    public const string EmptyFinished = "Nobody finished an order in this period.";
    public const string Subtitle = "Who is working on what, and what has been finished.";
    public const string UnassignedName = "Unassigned";
    public const string FormerLabel = "(no longer on the team)";
    public const string CreditNote = "Counts orders by the person they were assigned to when they became Ready.";
    public const string RangeInvalidCode = "STAFF_FINISHED_RANGE_INVALID";
    public const string RangeInvalidMessage = "Choose a start date before the end date, up to 12 months apart.";

    public const string BalanceHeading = "Workload";
    public const string BusyLabel = "Busy";
    public const string BusyHelp = "More than one and a half times the team's average.";
    public const string ReassignLabel = "Reassign…";

    /// <summary>Pieces above this multiple of the shop average count as Busy (S4).</summary>
    public const double BusyFactor = 1.5;

    public const string PresetThisMonth = "this-month";
    public const string PresetLastMonth = "last-month";
    public const string PresetLast3Months = "last-3-months";
    public const string PresetCustom = "custom";

    /// <summary>Longest Finished period (web-staff S3).</summary>
    public const int MaxFinishedMonths = 12;

    /// <summary>Accra days from today through today+7 count as "due this week" (same window as the dashboard).</summary>
    public const int DueThisWeekDays = 7;

    public static readonly string[] FinishedCsvHeaders =
        ["Person", "Ready", "Collected", "Pieces", "On time", "Average days"];

    public static readonly IReadOnlyList<(string Value, string Label)> FinishedPresets =
    [
        (PresetThisMonth, "This month"),
        (PresetLastMonth, "Last month"),
        (PresetLast3Months, "Last 3 months"),
        (PresetCustom, "Custom")
    ];

    public static bool TryView(string? view, out string normalized)
    {
        if (string.IsNullOrWhiteSpace(view))
        {
            normalized = ViewNow;
            return true;
        }

        normalized = view.Trim().ToLowerInvariant() switch
        {
            "now" => ViewNow,
            "finished" => ViewFinished,
            "permissions" => ViewPermissions,
            _ => string.Empty
        };
        return normalized.Length > 0;
    }

    /// <summary>
    /// Resolves a Finished period. Named presets win; custom needs from/to. Max 12 months, not after today,
    /// not before report earliest month.
    /// </summary>
    public static bool TryResolveFinishedPeriod(
        string? preset,
        DateOnly? fromValue,
        DateOnly? toValue,
        DateOnly today,
        out string normalizedPreset,
        out DateOnly from,
        out DateOnly to)
    {
        from = default;
        to = default;
        normalizedPreset = string.IsNullOrWhiteSpace(preset)
            ? PresetThisMonth
            : preset.Trim().ToLowerInvariant();

        if (normalizedPreset != PresetCustom && TryPresetRange(normalizedPreset, today, out from, out to))
        {
            return true;
        }

        if (normalizedPreset is not (PresetCustom or PresetThisMonth or PresetLastMonth or PresetLast3Months))
        {
            normalizedPreset = PresetCustom;
        }
        else if (normalizedPreset != PresetCustom)
        {
            // Named preset that somehow failed (should not) — fall through to custom dates.
            normalizedPreset = PresetCustom;
        }

        if (fromValue is not { } start || toValue is not { } end)
        {
            return false;
        }

        if (start < ReportRules.EarliestMonth || end < ReportRules.EarliestMonth
            || start > today || end > today || start > end
            || end > start.AddMonths(MaxFinishedMonths))
        {
            return false;
        }

        from = start;
        to = end;
        return true;
    }

    /// <summary>Card line under the name. Omits "Next due" when there is no due date.</summary>
    public static string CardLine(StaffNowPersonDto row)
    {
        var next = row.NextDue is { } d
            ? $" · Next due {d.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}"
            : string.Empty;
        return $"{row.ActiveOrders} active orders · {row.Pieces} pieces · {row.Overdue} overdue{next}";
    }

    /// <summary>Mean of active pieces across the Right now rows (0 when none).</summary>
    public static double AveragePieces(IReadOnlyList<StaffNowPersonDto> people)
    {
        if (people is null || people.Count == 0)
        {
            return 0;
        }

        double sum = 0;
        foreach (var p in people)
        {
            sum += p.Pieces;
        }

        return sum / people.Count;
    }

    /// <summary>True when pieces are strictly above <see cref="BusyFactor"/> × average.</summary>
    public static bool IsBusy(int pieces, double averagePieces) =>
        pieces > averagePieces * BusyFactor;

    /// <summary>
    /// Bar width 0–100 for SVG (CSP-safe). Relative to the busiest person on the list; 0 when everyone has none.
    /// </summary>
    public static int BarPercent(int pieces, IReadOnlyList<StaffNowPersonDto> people)
    {
        if (pieces <= 0 || people is null || people.Count == 0)
        {
            return 0;
        }

        var max = 0;
        foreach (var p in people)
        {
            if (p.Pieces > max)
            {
                max = p.Pieces;
            }
        }

        return max <= 0 ? 0 : (int)Math.Round(100.0 * pieces / max, MidpointRounding.AwayFromZero);
    }

    public static string AveragePiecesNote(double average) =>
        $"Team average: {average.ToString("0.#", CultureInfo.InvariantCulture)} pieces.";

    public static string PersonLabel(StaffFinishedPersonDto row) =>
        row.IsFormer ? $"{row.Name} {FormerLabel}" : row.Name;

    public static string OnTimeDisplay(StaffFinishedPersonDto row)
    {
        if (row.OnTimeEligible <= 0)
        {
            return "—";
        }

        var pct = (int)Math.Round(100.0 * row.OnTimeCount / row.OnTimeEligible, MidpointRounding.AwayFromZero);
        return pct.ToString(CultureInfo.InvariantCulture) + "%";
    }

    public static string AverageDaysDisplay(StaffFinishedPersonDto row) =>
        row.AverageDays is { } days
            ? days.ToString("0.#", CultureInfo.InvariantCulture)
            : "—";

    public static string FiguresStartNote(DateOnly start) =>
        $"Figures start from {start.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}.";

    /// <summary>Printable / page period line (same shape as reports).</summary>
    public static string PeriodLabel(DateOnly from, DateOnly to) => ReportRules.RangeLabel(from, to);

    /// <summary>Permissions table: Owner / Manager / Tailor columns from the live Can* rules.</summary>
    public static StaffPermissionsDto Permissions() => new(
    [
        Row("See the team overview", StaffRoles.CanView),
        Row("Invite people and change roles", StaffRoles.CanManage),
        Row("See and record payments", PaymentRules.CanManage),
        Row("Create and edit orders", OrderEditor.CanEdit),
        Row("See expenses", ExpenseRules.CanManage),
        Row("See reports", ReportRules.CanView),
        Row("See the activity log", r => r is BusinessRole.Owner or BusinessRole.Manager),
        Row("Attach a licence key", r => r == BusinessRole.Owner),
        Row("Update progress on assigned work", _ => true),
    ]);

    private static StaffPermissionRowDto Row(string action, Func<string, bool> rule) =>
        new(action, rule(BusinessRole.Owner), rule(BusinessRole.Manager), rule(BusinessRole.Tailor));

    private static bool TryPresetRange(string preset, DateOnly today, out DateOnly from, out DateOnly to)
    {
        from = default;
        to = default;
        var (start, end) = preset switch
        {
            PresetThisMonth => (ReportRules.FirstOfMonth(today), today),
            PresetLastMonth => LastMonthOf(today),
            PresetLast3Months => (ReportRules.FirstOfMonth(today).AddMonths(-2), today),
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

        if (s > today || e > today || s > e || e > s.AddMonths(MaxFinishedMonths))
        {
            return false;
        }

        from = s;
        to = e;
        return true;
    }

    private static (DateOnly From, DateOnly To) LastMonthOf(DateOnly today)
    {
        var first = ReportRules.FirstOfMonth(today).AddMonths(-1);
        return (first, new DateOnly(first.Year, first.Month, DateTime.DaysInMonth(first.Year, first.Month)));
    }
}

