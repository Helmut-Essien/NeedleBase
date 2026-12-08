using System.Globalization;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Dashboard;
using NeedleBase.Application.Contracts.Expenses;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Payments;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Reports;

/// <summary>Who may see monthly reports, which months, and the stable error codes (server, web and phone).</summary>
public static class ReportRules
{
    /// <summary>Months in the comparison, ending with the chosen month.</summary>
    public const int TrendMonths = 6;

    public const string NotAllowedCode = "REPORTS_NOT_ALLOWED";
    public const string ForbiddenCode = "REPORTS_FORBIDDEN";
    public const string MonthInvalidCode = "REPORT_MONTH_INVALID";
    public const string RangeInvalidCode = "REPORT_RANGE_INVALID";

    /// <summary>Longest closed Accra date range for reports and office downloads (web-plan D2 / web-reports).</summary>
    public const int MaxRangeMonths = 24;

    public const string NotAllowedMessage = "Monthly reports come with the Workshop and Production plans.";

    /// <summary>Managers and Tailors can't change the plan: they ask the Owner instead of being told to upgrade.</summary>
    public const string AskOwnerToUpgrade = "Ask the shop owner about moving to Workshop or Production.";

    /// <summary>The plan line plus what a Manager can do about it.</summary>
    public const string NotAllowedStaffMessage = NotAllowedMessage + " " + AskOwnerToUpgrade;

    /// <summary>Plan refusal for a role: the Owner sees the plan line; staff are also told to ask the shop owner.</summary>
    public static string NotAllowedMessageFor(string? role) =>
        role == BusinessRole.Owner ? NotAllowedMessage : NotAllowedStaffMessage;
    public const string ForbiddenMessage = "Only the owner or a manager can see monthly reports.";
    public const string MonthInvalidMessage = "Pick a month from January 2020 up to this month.";
    public const string RangeInvalidMessage = "Choose a start date before the end date, up to 24 months apart.";

    /// <summary>Shown with the profit figure when the month has expenses.</summary>
    public const string ProfitNote =
        "Profit is money in minus the expenses you recorded for the month. Money still owed and costs you haven't recorded aren't counted.";

    /// <summary>Shown with the profit figure when the month has no expenses.</summary>
    public const string NoExpensesNote = "No expenses recorded this month, so profit equals money in.";

    /// <summary>Profit note for a date range that has expenses.</summary>
    public const string RangeProfitNote =
        "Profit is money in minus the expenses you recorded for this period. Money still owed and costs you haven't recorded aren't counted.";

    /// <summary>Profit note for a date range with no expenses.</summary>
    public const string RangeNoExpensesNote = "No expenses recorded in this period, so profit equals money in.";

    /// <summary>Shown under the range figures. Records are not a tax return (Terms 4.8).</summary>
    public const string RecordsNote = "These are your shop's records, not a tax return.";

    public static string ProfitNoteFor(bool hasExpenses) => hasExpenses ? ProfitNote : NoExpensesNote;

    public static readonly DateOnly EarliestMonth = new(2020, 1, 1);

    /// <summary>Same people who see money elsewhere: Owner and Manager.</summary>
    public static bool CanView(string? role) => PaymentRules.CanManage(role);

    public static DateOnly FirstOfMonth(DateOnly day) => new(day.Year, day.Month, 1);

    /// <summary>The Accra calendar month an instant falls in.</summary>
    public static DateOnly MonthOf(DateTimeOffset utc) => FirstOfMonth(BusinessTime.Today(utc));

    public static string Key(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static string Label(DateOnly month) => month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// <c>yyyy-MM</c> (blank = this month). False when malformed, before <see cref="EarliestMonth"/> or after this month.
    /// </summary>
    public static bool TryResolveMonth(string? value, DateOnly today, out DateOnly month)
    {
        var current = FirstOfMonth(today);
        month = current;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var v = value.Trim();
        if (v.Length != 7 || v[4] != '-' ||
            !int.TryParse(v.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year) ||
            !int.TryParse(v.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var m) ||
            year < 1 || m is < 1 or > 12)
        {
            return false;
        }

        var candidate = new DateOnly(year, m, 1);
        if (candidate < EarliestMonth || candidate > current)
        {
            return false;
        }

        month = candidate;
        return true;
    }

    /// <summary>UTC range [from, to) covering the comparison months that end with <paramref name="month"/>.</summary>
    public static (DateTimeOffset FromUtc, DateTimeOffset ToUtc) Window(DateOnly month)
    {
        month = FirstOfMonth(month);
        return (BusinessTime.StartOfDayUtc(month.AddMonths(-(TrendMonths - 1))), BusinessTime.StartOfDayUtc(month.AddMonths(1)));
    }

    /// <summary>
    /// Closed Accra date range for reports and downloads (web-plan D2). Both ends required (<c>yyyy-MM-dd</c>),
    /// from ≤ to, not before <see cref="EarliestMonth"/>, not after today, and at most <see cref="MaxRangeMonths"/> apart.
    /// </summary>
    public static bool TryResolveRange(string? fromText, string? toText, DateOnly today, out DateOnly from, out DateOnly to)
    {
        from = default;
        to = default;
        var parsedFrom = FilterDates.TryParse(fromText);
        var parsedTo = FilterDates.TryParse(toText);
        if (parsedFrom is null || parsedTo is null)
        {
            return false;
        }

        return TryResolveRange(parsedFrom, parsedTo, today, out from, out to);
    }

    /// <summary>Same rules as the string overload when the dates are already parsed (or bound from the query).</summary>
    public static bool TryResolveRange(DateOnly? fromValue, DateOnly? toValue, DateOnly today, out DateOnly from, out DateOnly to)
    {
        from = default;
        to = default;
        if (fromValue is not { } start || toValue is not { } end)
        {
            return false;
        }

        if (start < EarliestMonth || end < EarliestMonth || start > today || end > today || start > end)
        {
            return false;
        }

        // Inclusive: 1 Jan 2024 → 1 Jan 2026 is exactly 24 months; one day later is too long.
        if (end > start.AddMonths(MaxRangeMonths))
        {
            return false;
        }

        from = start;
        to = end;
        return true;
    }

    /// <summary>"01 Nov 2026 to 30 Nov 2026" for headers and page titles (en-GH).</summary>
    public static string RangeLabel(DateOnly from, DateOnly to) =>
        $"{from.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GH"))} to {to.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GH"))}";
}

/// <summary>An order created in the report window. <see cref="PaidToDate"/> = all its non-voided payments, any date. <see cref="Id"/> links payments for "still owed at month end". <see cref="CollectedAtUtc"/> is staff S1 (optional).</summary>
public sealed record ReportOrderRow(string Status, decimal TotalAmount, DateTimeOffset CreatedAtUtc, decimal PaidToDate, string? Id = null, DateTimeOffset? CollectedAtUtc = null);

/// <summary>A payment. Voided rows are ignored by the totals; the accountant pack still lists them.</summary>
public sealed record ReportPaymentRow(decimal Amount, string Method, DateTimeOffset RecordedAtUtc, bool IsVoided = false, string? OrderId = null);

/// <summary>An expense dated in the report window (Accra date paid). Voided rows are ignored by the calculator.</summary>
public sealed record ReportExpenseRow(decimal Amount, string Category, DateOnly SpentOn, bool IsVoided);

/// <summary>One garment line. Counted only when its order was created in the range and is not cancelled.</summary>
public sealed record ReportLineRow(string GarmentTemplate, int Quantity, decimal UnitPrice, DateTimeOffset OrderCreatedAtUtc, string OrderStatus);

/// <summary>
/// Pure month maths shared by the Api (Postgres rows) and the phone (SQLite rows), so both show the same numbers.
/// Rows outside the window are ignored; callers pass non-voided payments only.
/// </summary>
public static class MonthlyReportCalculator
{
    public static MonthlyReportDto Build(
        DateOnly month,
        DateOnly today,
        IEnumerable<ReportOrderRow> orders,
        IEnumerable<ReportPaymentRow> payments,
        IEnumerable<ReportExpenseRow>? expenses = null)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(payments);
        month = ReportRules.FirstOfMonth(month);
        var current = ReportRules.FirstOfMonth(today);
        var months = Enumerable.Range(0, ReportRules.TrendMonths)
            .Select(i => month.AddMonths(i - (ReportRules.TrendMonths - 1)))
            .ToList();

        var orderList = orders.ToList();
        var paymentList = payments.ToList();
        var expenseList = (expenses ?? []).ToList();

        // Each trend month is one call of the range core, so a full month cannot drift from the range report.
        var trend = months.Select(m =>
        {
            var slice = RangeReportCalculator.Of(m, LastDay(m), orderList, paymentList, expenseList);
            return new MonthTrendDto(
                ReportRules.Key(m),
                ReportRules.Label(m),
                slice.MoneyIn,
                slice.OrdersTaken,
                slice.OrdersTakenValue,
                slice.Spent);
        }).ToList();

        var chosen = RangeReportCalculator.Of(month, LastDay(month), orderList, paymentList, expenseList);
        var monthOrders = orderList.Where(o => ReportRules.MonthOf(o.CreatedAtUtc) == month).ToList();
        var taken = monthOrders.Where(o => o.Status != OrderStatus.Cancelled).ToList();
        var owing = taken.Select(o => o.TotalAmount - o.PaidToDate).Where(left => left > 0).ToList();
        var byStatus = OrderStatus.All
            .Select(s => new StatusCountDto(s, monthOrders.Count(o => o.Status == s)))
            .ToList();

        return new MonthlyReportDto(
            Month: ReportRules.Key(month),
            MonthLabel: ReportRules.Label(month),
            IsCurrentMonth: month == current,
            PreviousMonth: month > ReportRules.EarliestMonth ? ReportRules.Key(month.AddMonths(-1)) : null,
            NextMonth: month < current ? ReportRules.Key(month.AddMonths(1)) : null,
            MoneyReceived: chosen.MoneyIn,
            PaymentCount: chosen.PaymentCount,
            PreviousMoneyReceived: trend.Count >= 2 ? trend[^2].MoneyReceived : 0m,
            ByMethod: chosen.ByMethod,
            OrdersTaken: chosen.OrdersTaken,
            OrdersTakenValue: chosen.OrdersTakenValue,
            StillOwed: owing.Sum(),
            OrdersStillOwing: owing.Count,
            OrdersCancelled: chosen.Cancelled,
            OrdersByStatus: byStatus,
            Trend: trend,
            Spent: chosen.Spent,
            ExpenseCount: chosen.ExpenseCount,
            PreviousSpent: trend.Count >= 2 ? trend[^2].Spent : 0m,
            SpentByCategory: chosen.ByCategory);
    }

    private static DateOnly LastDay(DateOnly month) =>
        new(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
}
