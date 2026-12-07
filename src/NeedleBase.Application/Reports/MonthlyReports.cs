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

/// <summary>An order created in the report window. <see cref="PaidToDate"/> = all its non-voided payments, any date.</summary>
public sealed record ReportOrderRow(string Status, decimal TotalAmount, DateTimeOffset CreatedAtUtc, decimal PaidToDate);

/// <summary>A non-voided payment recorded in the report window.</summary>
public sealed record ReportPaymentRow(decimal Amount, string Method, DateTimeOffset RecordedAtUtc);

/// <summary>An expense dated in the report window (Accra date paid). Voided rows are ignored by the calculator.</summary>
public sealed record ReportExpenseRow(decimal Amount, string Category, DateOnly SpentOn, bool IsVoided);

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

        var orderList = orders.Select(o => (Month: ReportRules.MonthOf(o.CreatedAtUtc), Row: o)).ToList();
        var paymentList = payments.Select(p => (Month: ReportRules.MonthOf(p.RecordedAtUtc), Row: p)).ToList();
        var expenseList = (expenses ?? [])
            .Where(e => !e.IsVoided)
            .Select(e => (Month: ReportRules.FirstOfMonth(e.SpentOn), Row: e))
            .ToList();

        var trend = months.Select(m =>
        {
            var takenInMonth = orderList.Where(o => o.Month == m && o.Row.Status != OrderStatus.Cancelled).Select(o => o.Row).ToList();
            return new MonthTrendDto(
                ReportRules.Key(m),
                ReportRules.Label(m),
                paymentList.Where(p => p.Month == m).Sum(p => p.Row.Amount),
                takenInMonth.Count,
                takenInMonth.Sum(o => o.TotalAmount),
                expenseList.Where(e => e.Month == m).Sum(e => e.Row.Amount));
        }).ToList();

        var monthExpenses = expenseList.Where(e => e.Month == month).Select(e => e.Row).ToList();
        var byCategory = monthExpenses
            .GroupBy(e => ExpenseCategory.IsValid(e.Category) ? e.Category : ExpenseCategory.Other)
            .Select(g => new CategoryTotalDto(g.Key, g.Sum(e => e.Amount), g.Count()))
            .OrderByDescending(t => t.Total)
            .ThenBy(t => CategoryOrder(t.Category))
            .ToList();

        var monthPayments = paymentList.Where(p => p.Month == month).Select(p => p.Row).ToList();
        var monthOrders = orderList.Where(o => o.Month == month).Select(o => o.Row).ToList();
        var taken = monthOrders.Where(o => o.Status != OrderStatus.Cancelled).ToList();
        var owing = taken.Select(o => o.TotalAmount - o.PaidToDate).Where(left => left > 0).ToList();

        var byMethod = monthPayments
            .GroupBy(p => PaymentMethod.IsValid(p.Method) ? p.Method : PaymentMethod.Other)
            .Select(g => new MethodTotalDto(g.Key, g.Sum(p => p.Amount), g.Count()))
            .OrderBy(t => MethodOrder(t.Method))
            .ToList();

        var byStatus = OrderStatus.All
            .Select(s => new StatusCountDto(s, monthOrders.Count(o => o.Status == s)))
            .ToList();

        return new MonthlyReportDto(
            Month: ReportRules.Key(month),
            MonthLabel: ReportRules.Label(month),
            IsCurrentMonth: month == current,
            PreviousMonth: month > ReportRules.EarliestMonth ? ReportRules.Key(month.AddMonths(-1)) : null,
            NextMonth: month < current ? ReportRules.Key(month.AddMonths(1)) : null,
            MoneyReceived: trend[^1].MoneyReceived,
            PaymentCount: monthPayments.Count,
            PreviousMoneyReceived: trend.Count >= 2 ? trend[^2].MoneyReceived : 0m,
            ByMethod: byMethod,
            OrdersTaken: taken.Count,
            OrdersTakenValue: taken.Sum(o => o.TotalAmount),
            StillOwed: owing.Sum(),
            OrdersStillOwing: owing.Count,
            OrdersCancelled: monthOrders.Count(o => o.Status == OrderStatus.Cancelled),
            OrdersByStatus: byStatus,
            Trend: trend,
            Spent: trend[^1].Spent,
            ExpenseCount: monthExpenses.Count,
            PreviousSpent: trend.Count >= 2 ? trend[^2].Spent : 0m,
            SpentByCategory: byCategory);
    }

    private static int CategoryOrder(string category)
    {
        var i = ExpenseCategory.All.ToList().IndexOf(category);
        return i < 0 ? ExpenseCategory.All.Count : i;
    }

    private static int MethodOrder(string method)
    {
        for (var i = 0; i < PaymentMethod.All.Count; i++)
        {
            if (PaymentMethod.All[i] == method)
            {
                return i;
            }
        }

        return PaymentMethod.All.Count;
    }
}
