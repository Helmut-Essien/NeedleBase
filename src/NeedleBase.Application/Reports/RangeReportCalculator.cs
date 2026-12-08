using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Expenses;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Payments;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Reports;

/// <summary>
/// Date-range maths shared with the monthly report (web-reports R1). Money in, spent, orders taken, methods and
/// categories use the same rules as <see cref="MonthlyReportCalculator"/>. Still owed is the balance at a date:
/// orders created on or before that Accra day, minus non-voided payments recorded on or before that day.
/// </summary>
public static class RangeReportCalculator
{
    /// <summary>Activity inside one closed Accra window. Rows outside the window are ignored.</summary>
    public readonly record struct Slice(
        decimal MoneyIn,
        decimal Spent,
        int PaymentCount,
        int ExpenseCount,
        int OrdersTaken,
        decimal OrdersTakenValue,
        int Cancelled,
        IReadOnlyList<MethodTotalDto> ByMethod,
        IReadOnlyList<CategoryTotalDto> ByCategory);

    public static RangeReportDto Build(
        DateOnly from,
        DateOnly to,
        IEnumerable<ReportOrderRow> orders,
        IEnumerable<ReportPaymentRow> payments,
        IEnumerable<ReportExpenseRow>? expenses = null,
        IEnumerable<ReportLineRow>? lines = null)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(payments);
        if (from > to)
        {
            throw new ArgumentException("The range starts after it ends.", nameof(from));
        }

        var orderList = orders.ToList();
        var paymentList = payments.ToList();
        var expenseList = (expenses ?? []).ToList();
        var lineList = (lines ?? []).ToList();
        var paid = new PaidIndex(paymentList);

        var months = Months(from, to);
        var rows = new List<RangeMonthRowDto>(months.Count);
        foreach (var month in months)
        {
            var last = LastDay(month);
            var sliceFrom = from > month ? from : month;
            var sliceTo = to < last ? to : last;
            var slice = Of(sliceFrom, sliceTo, orderList, paymentList, expenseList);
            rows.Add(new RangeMonthRowDto(
                ReportRules.Key(month),
                ReportRules.Label(month),
                slice.MoneyIn,
                slice.Spent,
                slice.OrdersTaken,
                StillOwed(sliceTo, orderList, paid),
                slice.ByMethod,
                slice.ByCategory));
        }

        var whole = Of(from, to, orderList, paymentList, expenseList);
        RangeTotalsDto? previous = null;
        var length = to.DayNumber - from.DayNumber + 1;
        if (TryPrevious(from, length, out var prevFrom, out var prevTo))
        {
            var prev = Of(prevFrom, prevTo, orderList, paymentList, expenseList);
            previous = Totals(prev, StillOwed(prevTo, orderList, paid));
        }

        var collectedInRange = orderList
            .Where(o => o.CollectedAtUtc is { } at && In(Day(at), from, to))
            .ToList();
        int? collectedCount = null;
        decimal? averageDays = null;
        if (collectedInRange.Count > 0)
        {
            collectedCount = collectedInRange.Count;
            averageDays = Math.Round(
                (decimal)collectedInRange.Average(o =>
                    Math.Max(0, Day(o.CollectedAtUtc!.Value).DayNumber - Day(o.CreatedAtUtc).DayNumber)),
                1,
                MidpointRounding.AwayFromZero);
        }

        return new RangeReportDto(
            from,
            to,
            ReportRules.RangeLabel(from, to),
            Totals(whole, StillOwed(to, orderList, paid)),
            rows,
            whole.ByMethod,
            whole.ByCategory,
            Garments(from, to, lineList),
            new OrderStatsDto(whole.OrdersTaken, whole.OrdersTakenValue, whole.Cancelled, collectedCount, averageDays),
            previous);
    }

    /// <summary>The same window the monthly calculator uses for one calendar month.</summary>
    public static Slice Of(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<ReportOrderRow> orders,
        IReadOnlyList<ReportPaymentRow> payments,
        IReadOnlyList<ReportExpenseRow> expenses)
    {
        var monthPayments = payments.Where(p => !p.IsVoided && In(Day(p.RecordedAtUtc), from, to)).ToList();
        var monthExpenses = expenses.Where(e => !e.IsVoided && In(e.SpentOn, from, to)).ToList();
        var taken = orders.Where(o => o.Status != OrderStatus.Cancelled && In(Day(o.CreatedAtUtc), from, to)).ToList();
        var cancelled = orders.Count(o => o.Status == OrderStatus.Cancelled && In(Day(o.CreatedAtUtc), from, to));

        var byMethod = monthPayments
            .GroupBy(p => PaymentMethod.IsValid(p.Method) ? p.Method : PaymentMethod.Other)
            .Select(g => new MethodTotalDto(g.Key, g.Sum(p => p.Amount), g.Count()))
            .OrderBy(t => MethodOrder(t.Method))
            .ToList();

        var byCategory = monthExpenses
            .GroupBy(e => ExpenseCategory.IsValid(e.Category) ? e.Category : ExpenseCategory.Other)
            .Select(g => new CategoryTotalDto(g.Key, g.Sum(e => e.Amount), g.Count()))
            .OrderByDescending(t => t.Total)
            .ThenBy(t => CategoryOrder(t.Category))
            .ToList();

        return new Slice(
            monthPayments.Sum(p => p.Amount),
            monthExpenses.Sum(e => e.Amount),
            monthPayments.Count,
            monthExpenses.Count,
            taken.Count,
            taken.Sum(o => o.TotalAmount),
            cancelled,
            byMethod,
            byCategory);
    }

    /// <summary>Positive balances of non-cancelled orders created on or before <paramref name="asOf"/>.</summary>
    public static decimal StillOwed(DateOnly asOf, IReadOnlyList<ReportOrderRow> orders, IEnumerable<ReportPaymentRow> payments) =>
        StillOwed(asOf, orders, new PaidIndex(payments));

    private static decimal StillOwed(DateOnly asOf, IReadOnlyList<ReportOrderRow> orders, PaidIndex paid)
    {
        decimal sum = 0;
        foreach (var order in orders)
        {
            if (order.Status == OrderStatus.Cancelled || Day(order.CreatedAtUtc) > asOf)
            {
                continue;
            }

            var left = order.TotalAmount - paid.UpTo(order.Id, asOf);
            if (left > 0)
            {
                sum += left;
            }
        }

        return sum;
    }

    private static List<GarmentStatDto> Garments(DateOnly from, DateOnly to, IReadOnlyList<ReportLineRow> lines) =>
        lines
            .Where(l => l.OrderStatus != OrderStatus.Cancelled && In(Day(l.OrderCreatedAtUtc), from, to))
            .GroupBy(l => l.GarmentTemplate ?? string.Empty)
            .Select(g => new GarmentStatDto(
                g.Key,
                g.Sum(l => l.Quantity),
                g.Sum(l => decimal.Round(l.UnitPrice * l.Quantity, 2, MidpointRounding.AwayFromZero))))
            .OrderByDescending(g => g.Pieces)
            .ThenByDescending(g => g.Value)
            .ThenBy(g => g.Name, StringComparer.Ordinal)
            .ToList();

    private static RangeTotalsDto Totals(Slice slice, decimal stillOwed) =>
        new(slice.MoneyIn, slice.Spent, slice.PaymentCount, slice.ExpenseCount, slice.OrdersTaken, slice.OrdersTakenValue, stillOwed);

    private static List<DateOnly> Months(DateOnly from, DateOnly to)
    {
        var months = new List<DateOnly>();
        for (var month = ReportRules.FirstOfMonth(from); month <= ReportRules.FirstOfMonth(to); month = month.AddMonths(1))
        {
            months.Add(month);
        }

        return months;
    }

    private static bool TryPrevious(DateOnly from, int length, out DateOnly prevFrom, out DateOnly prevTo)
    {
        prevFrom = default;
        prevTo = default;
        try
        {
            prevTo = from.AddDays(-1);
            prevFrom = prevTo.AddDays(-(length - 1));
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static DateOnly LastDay(DateOnly month) =>
        new(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));

    private static DateOnly Day(DateTimeOffset utc) => BusinessTime.Today(utc);

    private static bool In(DateOnly day, DateOnly from, DateOnly to) => day >= from && day <= to;

    private static int CategoryOrder(string category)
    {
        for (var i = 0; i < ExpenseCategory.All.Count; i++)
        {
            if (ExpenseCategory.All[i] == category)
            {
                return i;
            }
        }

        return ExpenseCategory.All.Count;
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

    /// <summary>Non-voided payments up to a day, per order, so each month end is a prefix of the same list.</summary>
    private sealed class PaidIndex
    {
        private readonly Dictionary<string, List<(DateOnly Day, decimal Amount)>> _byOrder;

        public PaidIndex(IEnumerable<ReportPaymentRow> payments)
        {
            _byOrder = payments
                .Where(p => !p.IsVoided && !string.IsNullOrEmpty(p.OrderId))
                .GroupBy(p => p.OrderId!, StringComparer.Ordinal)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(p => (Day: BusinessTime.Today(p.RecordedAtUtc), p.Amount)).OrderBy(p => p.Day).ToList(),
                    StringComparer.Ordinal);
        }

        public decimal UpTo(string? orderId, DateOnly asOf)
        {
            if (orderId is null || !_byOrder.TryGetValue(orderId, out var list))
            {
                return 0;
            }

            decimal sum = 0;
            foreach (var payment in list)
            {
                if (payment.Day > asOf)
                {
                    break;
                }

                sum += payment.Amount;
            }

            return sum;
        }
    }
}
