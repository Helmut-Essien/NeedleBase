using NeedleBase.Application.Contracts.Dashboard;
using NeedleBase.Application.Contracts.Expenses;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Contracts.Reports;

/// <summary>Money recorded with one payment method in the month (non-voided payments only).</summary>
public sealed record MethodTotalDto(string Method, decimal Amount, int Count)
{
    public string MethodDisplay => PaymentMethod.DisplayName(Method);
    public string AmountDisplay => Money.Format(Amount);
}

/// <summary>One month in the comparison (oldest first).</summary>
/// <remarks><see cref="Spent"/> = non-voided expenses dated in the month; <see cref="Profit"/> = money in − spent (may be negative).</remarks>
public sealed record MonthTrendDto(string Month, string Label, decimal MoneyReceived, int OrdersTaken, decimal OrdersTakenValue, decimal Spent)
{
    public decimal Profit => MoneyReceived - Spent;
    public bool IsLoss => Profit < 0;
    public string MoneyReceivedDisplay => Money.Format(MoneyReceived);
    public string OrdersTakenValueDisplay => Money.Format(OrdersTakenValue);
    public string SpentDisplay => Money.Format(Spent);

    /// <summary>"Profit" or "Loss": the amount is shown without a minus sign, the word carries the meaning.</summary>
    public string ProfitLabel => IsLoss ? "Loss" : "Profit";
    public string ProfitDisplay => Money.Format(Math.Abs(Profit));
}

/// <summary>
/// Monthly report (Workshop / Production / unlimited; Owner and Manager). Months are Accra calendar months.
/// Money received = non-voided payments by their recorded date. Orders taken = orders created in the month that
/// aren't cancelled; their value is the order totals. Still owed = what's left to pay on those orders today
/// (never negative per order). Spent = non-voided expenses whose Accra date paid (<c>SpentOn</c>) is in the month.
/// Profit = money received − spent (cash basis; money still owed and unrecorded costs aren't counted).
/// Expense fields were added in step 7b-2 and are additive: older clients ignore them.
/// </summary>
public sealed record MonthlyReportDto(
    string Month,
    string MonthLabel,
    bool IsCurrentMonth,
    string? PreviousMonth,
    string? NextMonth,
    decimal MoneyReceived,
    int PaymentCount,
    decimal PreviousMoneyReceived,
    IReadOnlyList<MethodTotalDto> ByMethod,
    int OrdersTaken,
    decimal OrdersTakenValue,
    decimal StillOwed,
    int OrdersStillOwing,
    int OrdersCancelled,
    IReadOnlyList<StatusCountDto> OrdersByStatus,
    IReadOnlyList<MonthTrendDto> Trend,
    decimal Spent,
    int ExpenseCount,
    decimal PreviousSpent,
    IReadOnlyList<CategoryTotalDto> SpentByCategory)
{
    public string MoneyReceivedDisplay => Money.Format(MoneyReceived);
    public string OrdersTakenValueDisplay => Money.Format(OrdersTakenValue);
    public string StillOwedDisplay => Money.Format(StillOwed);

    /// <summary>"GH₵ 120.00 more than October 2026", "… less than …", or "Same as …".</summary>
    public string ChangeDisplay
    {
        get
        {
            var previous = Trend.Count >= 2 ? Trend[^2].Label : "last month";
            var diff = MoneyReceived - PreviousMoneyReceived;
            return diff switch
            {
                > 0 => $"{Money.Format(diff)} more than {previous}",
                < 0 => $"{Money.Format(-diff)} less than {previous}",
                _ => $"Same as {previous}"
            };
        }
    }

    public decimal Profit => MoneyReceived - Spent;
    public decimal PreviousProfit => PreviousMoneyReceived - PreviousSpent;
    public bool IsLoss => Profit < 0;
    public bool HasExpenses => ExpenseCount > 0;
    public string SpentDisplay => Money.Format(Spent);

    /// <summary>"Profit" or "Loss": the amount is shown without a minus sign, the word carries the meaning.</summary>
    public string ProfitLabel => IsLoss ? "Loss" : "Profit";
    public string ProfitDisplay => Money.Format(Math.Abs(Profit));

    /// <summary>"GH₵ 50.00 better than October 2026", "… worse than …", or "Same as …" (profit vs the month before).</summary>
    public string ProfitChangeDisplay
    {
        get
        {
            var previous = Trend.Count >= 2 ? Trend[^2].Label : "last month";
            var diff = Profit - PreviousProfit;
            return diff switch
            {
                > 0 => $"{Money.Format(diff)} better than {previous}",
                < 0 => $"{Money.Format(-diff)} worse than {previous}",
                _ => $"Same as {previous}"
            };
        }
    }

    /// <summary>Plain-language note for the profit figure (depends on whether the month has expenses).</summary>
    public string ProfitNote => NeedleBase.Application.Reports.ReportRules.ProfitNoteFor(HasExpenses);

    /// <summary>True when nothing happened in the month (no payments, no orders created, no expenses).</summary>
    public bool IsEmpty => PaymentCount == 0 && OrdersTaken == 0 && OrdersCancelled == 0 && ExpenseCount == 0;
}

/// <summary>Totals for a date range (and for the same-length period before it).</summary>
public sealed record RangeTotalsDto(
    decimal MoneyIn,
    decimal Spent,
    int PaymentCount,
    int ExpenseCount,
    int OrdersTaken,
    decimal OrdersTakenValue,
    decimal StillOwed)
{
    public decimal Profit => MoneyIn - Spent;
    public bool IsLoss => Profit < 0;
    public string MoneyInDisplay => Money.Format(MoneyIn);
    public string SpentDisplay => Money.Format(Spent);
    public string ProfitLabel => IsLoss ? "Loss" : "Profit";
    public string ProfitDisplay => Money.Format(Math.Abs(Profit));
    public string StillOwedDisplay => Money.Format(StillOwed);
    public string OrdersTakenValueDisplay => Money.Format(OrdersTakenValue);
}

/// <summary>One calendar month inside a range. Money and orders cover only the days of that month that are in the range.</summary>
public sealed record RangeMonthRowDto(
    string Month,
    string Label,
    decimal MoneyIn,
    decimal Spent,
    int OrdersTaken,
    decimal StillOwed,
    IReadOnlyList<MethodTotalDto> ByMethod,
    IReadOnlyList<CategoryTotalDto> SpentByCategory)
{
    public decimal Profit => MoneyIn - Spent;
    public bool IsLoss => Profit < 0;
    public string MoneyInDisplay => Money.Format(MoneyIn);
    public string SpentDisplay => Money.Format(Spent);
    public string ProfitLabel => IsLoss ? "Loss" : "Profit";
    public string ProfitDisplay => Money.Format(Math.Abs(Profit));
    public string StillOwedDisplay => Money.Format(StillOwed);
}

/// <summary>Pieces and value of one garment type, from orders taken in the range (cancelled excluded).</summary>
public sealed record GarmentStatDto(string Template, int Pieces, decimal Value)
{
    public string Name => Domain.Enums.GarmentTemplate.DisplayName(Template);
    public decimal AveragePrice => Pieces == 0 ? 0m : decimal.Round(Value / Pieces, 2, MidpointRounding.AwayFromZero);
    public string ValueDisplay => Money.Format(Value);
    public string AveragePriceDisplay => Money.Format(AveragePrice);
}

/// <summary>
/// Orders in the range. <see cref="Collected"/> and <see cref="AverageDaysToCollected"/> use
/// <c>CollectedAtUtc</c> (staff S1); both stay null when no order in the range has that stamp.
/// </summary>
public sealed record OrderStatsDto(int Taken, decimal TakenValue, int Cancelled, int? Collected, decimal? AverageDaysToCollected)
{
    public decimal AverageOrderValue => Taken == 0 ? 0m : decimal.Round(TakenValue / Taken, 2, MidpointRounding.AwayFromZero);
    public string AverageOrderValueDisplay => Money.Format(AverageOrderValue);
}

/// <summary>
/// Any-period report (web-reports R2). Same money rules as the monthly report. Still owed is the balance at the
/// end of the period (and at each month end), not "still owed today on orders taken in the month".
/// </summary>
public sealed record RangeReportDto(
    DateOnly From,
    DateOnly To,
    string Label,
    RangeTotalsDto Totals,
    IReadOnlyList<RangeMonthRowDto> Months,
    IReadOnlyList<MethodTotalDto> ByMethod,
    IReadOnlyList<CategoryTotalDto> SpentByCategory,
    IReadOnlyList<GarmentStatDto> Garments,
    OrderStatsDto Orders,
    RangeTotalsDto? PreviousPeriod)
{
    public bool IsEmpty => Totals.PaymentCount == 0 && Totals.OrdersTaken == 0 && Orders.Cancelled == 0 && Totals.ExpenseCount == 0;
    public bool HasExpenses => Totals.ExpenseCount > 0;
    public string ProfitNote => HasExpenses
        ? NeedleBase.Application.Reports.ReportRules.RangeProfitNote
        : NeedleBase.Application.Reports.ReportRules.RangeNoExpensesNote;

    public string MoneyChangeDisplay => Change(Totals.MoneyIn, PreviousPeriod?.MoneyIn, money: true);
    public string SpentChangeDisplay => Change(Totals.Spent, PreviousPeriod?.Spent, money: true);
    public string ProfitChangeDisplay => Change(Totals.Profit, PreviousPeriod?.Profit, money: true);
    public string OwedChangeDisplay => Change(Totals.StillOwed, PreviousPeriod?.StillOwed, money: true);
    public string OrdersChangeDisplay => Change(Totals.OrdersTaken, PreviousPeriod?.OrdersTaken, money: false);

    /// <summary>"GH₵ 20.00 more than the previous 3 months", "… less than …", or "Same as the previous period".</summary>
    public string Change(decimal current, decimal? previous, bool money)
    {
        if (previous is not { } before)
        {
            return string.Empty;
        }

        var diff = current - before;
        if (diff == 0)
        {
            return "Same as the previous period";
        }

        var n = Math.Max(1, Months.Count);
        var unit = n == 1 ? "month" : "months";
        var amount = money
            ? Money.Format(Math.Abs(diff))
            : Math.Abs(diff).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        return diff > 0
            ? $"{amount} more than the previous {n} {unit}"
            : $"{amount} less than the previous {n} {unit}";
    }

    /// <summary>This method's share of money in, or "0%" when nothing came in.</summary>
    public string ShareDisplay(MethodTotalDto method)
    {
        if (Totals.MoneyIn <= 0)
        {
            return "0%";
        }

        return (method.Amount / Totals.MoneyIn).ToString("0%", System.Globalization.CultureInfo.GetCultureInfo("en-GH"));
    }
}
