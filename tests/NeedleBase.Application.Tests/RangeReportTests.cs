using NeedleBase.Application.Common;
using NeedleBase.Application.Reports;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Tests;

/// <summary>Web-reports R1: the range calculator matches the monthly calculator, and adds garments, month-end balances and the previous period.</summary>
public class RangeReportTests
{
    private static DateTimeOffset At(int year, int month, int day, int hour = 10) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    [Fact]
    public void One_full_month_matches_the_monthly_calculator()
    {
        ReportOrderRow[] orders =
        [
            new(OrderStatus.New, 300m, At(2026, 10, 3), 300m, "o1"),
            new(OrderStatus.Ready, 200m, At(2026, 10, 10), 200m, "o2"),
            new(OrderStatus.Cancelled, 999m, At(2026, 10, 11), 0m, "o3")
        ];
        ReportPaymentRow[] payments =
        [
            new(100m, PaymentMethod.MoMo, At(2026, 10, 3), false, "o1"),
            new(200m, PaymentMethod.Cash, At(2026, 10, 12), false, "o2"),
            new(50m, PaymentMethod.Cash, At(2026, 10, 13), true, "o1"),
            new(200m, PaymentMethod.Cash, At(2026, 11, 2), false, "o1")
        ];
        ReportExpenseRow[] expenses =
        [
            new(40m, ExpenseCategory.Materials, new DateOnly(2026, 10, 8), false),
            new(999m, ExpenseCategory.RentAndBills, new DateOnly(2026, 10, 9), true)
        ];

        var month = MonthlyReportCalculator.Build(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 26), orders, payments, expenses);
        var range = RangeReportCalculator.Build(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), orders, payments, expenses);

        Assert.Equal(month.MoneyReceived, range.Totals.MoneyIn);
        Assert.Equal(month.Spent, range.Totals.Spent);
        Assert.Equal(month.Profit, range.Totals.Profit);
        Assert.Equal(month.OrdersTaken, range.Totals.OrdersTaken);
        Assert.Equal(month.OrdersTakenValue, range.Totals.OrdersTakenValue);
        Assert.Equal(month.OrdersCancelled, range.Orders.Cancelled);
        Assert.Equal(month.PaymentCount, range.Totals.PaymentCount);
        Assert.Equal(month.ByMethod.Select(m => (m.Method, m.Amount, m.Count)), range.ByMethod.Select(m => (m.Method, m.Amount, m.Count)));
        Assert.Equal(month.SpentByCategory.Select(c => (c.Category, c.Total)), range.SpentByCategory.Select(c => (c.Category, c.Total)));
        Assert.Equal(0m, month.StillOwed); // PaidToDate includes the November payment
        Assert.Equal(200m, range.Totals.StillOwed); // at 31 Oct only GH₵ 100 of the GH₵ 300 had been paid
    }

    [Fact]
    public void Quarter_is_the_sum_of_its_months()
    {
        var payments = new[]
        {
            new ReportPaymentRow(10m, PaymentMethod.Cash, At(2026, 1, 5), false, "a"),
            new ReportPaymentRow(20m, PaymentMethod.Cash, At(2026, 2, 5), false, "b"),
            new ReportPaymentRow(30m, PaymentMethod.Cash, At(2026, 3, 5), false, "c")
        };
        var orders = new[]
        {
            new ReportOrderRow(OrderStatus.New, 10m, At(2026, 1, 2), 10m, "a"),
            new ReportOrderRow(OrderStatus.New, 20m, At(2026, 2, 2), 20m, "b"),
            new ReportOrderRow(OrderStatus.New, 30m, At(2026, 3, 2), 30m, "c")
        };
        var range = RangeReportCalculator.Build(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), orders, payments);
        Assert.Equal(60m, range.Totals.MoneyIn);
        Assert.Equal(3, range.Totals.OrdersTaken);
        Assert.Equal(["2026-01", "2026-02", "2026-03"], range.Months.Select(m => m.Month));
        foreach (var row in range.Months)
        {
            var month = MonthlyReportCalculator.Build(
                DateOnly.ParseExact(row.Month + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                new DateOnly(2026, 3, 31),
                orders,
                payments);
            Assert.Equal(month.MoneyReceived, row.MoneyIn);
            Assert.Equal(month.OrdersTaken, row.OrdersTaken);
        }
    }

    [Fact]
    public void A_payment_before_the_Accra_day_starts_is_left_out()
    {
        var start = BusinessTime.StartOfDayUtc(new DateOnly(2026, 11, 1));
        var payments = new[]
        {
            new ReportPaymentRow(5m, PaymentMethod.Cash, start.AddTicks(-1), false, "o"),
            new ReportPaymentRow(7m, PaymentMethod.Cash, start, false, "o")
        };
        var range = RangeReportCalculator.Build(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), [], payments);
        Assert.Equal(7m, range.Totals.MoneyIn);
    }

    [Fact]
    public void Garments_skip_cancelled_orders_and_use_quantity()
    {
        var live = At(2026, 11, 2);
        var lines = new[]
        {
            new ReportLineRow(GarmentTemplate.SlitAndKaba, 2, 150m, live, OrderStatus.New),
            new ReportLineRow(GarmentTemplate.Shirt, 3, 10m, live, OrderStatus.Sewing),
            new ReportLineRow(GarmentTemplate.Shirt, 9, 80m, live, OrderStatus.Cancelled)
        };
        var range = RangeReportCalculator.Build(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), [], [], lines: lines);
        Assert.Equal(("Shirt", 3, 30m), (range.Garments[0].Name, range.Garments[0].Pieces, range.Garments[0].Value));
        Assert.Equal(("Slit & kaba", 2, 300m, 150m), (range.Garments[1].Name, range.Garments[1].Pieces, range.Garments[1].Value, range.Garments[1].AveragePrice));
    }

    [Fact]
    public void Still_owed_at_month_end_ignores_later_payments()
    {
        var orders = new[] { new ReportOrderRow(OrderStatus.New, 100m, At(2026, 10, 1), 100m, "o1") };
        var payments = new[]
        {
            new ReportPaymentRow(40m, PaymentMethod.Cash, At(2026, 10, 15), false, "o1"),
            new ReportPaymentRow(60m, PaymentMethod.Cash, At(2026, 11, 2), false, "o1")
        };
        var range = RangeReportCalculator.Build(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 30), orders, payments);
        Assert.Equal(60m, range.Months[0].StillOwed);
        Assert.Equal(0m, range.Months[1].StillOwed);
        Assert.Equal(0m, range.Totals.StillOwed);
    }

    [Fact]
    public void Previous_period_is_the_same_number_of_days()
    {
        var payments = new[]
        {
            new ReportPaymentRow(80m, PaymentMethod.Cash, At(2026, 10, 15), false, "a"),
            new ReportPaymentRow(100m, PaymentMethod.Cash, At(2026, 11, 15), false, "b")
        };
        var range = RangeReportCalculator.Build(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), [], payments);
        Assert.Equal(80m, range.PreviousPeriod!.MoneyIn);
        Assert.Equal("GH₵ 20.00 more than the previous 1 month", range.MoneyChangeDisplay);
    }

    [Fact]
    public void Presets_and_invalid_ranges()
    {
        var today = new DateOnly(2026, 12, 7);
        Assert.True(ReportPresets.TryResolve(ReportPresets.ThisMonth, today, out var from, out var to));
        Assert.Equal((new DateOnly(2026, 12, 1), today), (from, to));
        Assert.True(ReportPresets.TryResolve(ReportPresets.LastQuarter, today, out from, out to));
        Assert.Equal((new DateOnly(2026, 7, 1), new DateOnly(2026, 9, 30)), (from, to));
        Assert.False(ReportPresets.TryResolve(ReportPresets.Custom, today, out _, out _));
        Assert.False(ReportPresets.TryResolve(ReportPresets.LastYear, new DateOnly(2020, 6, 1), out _, out _));
        Assert.False(ReportRules.TryResolveRange("2026-12-10", "2026-12-01", today, out _, out _));
        Assert.False(ReportRules.TryResolveRange("2024-01-01", "2026-01-02", today, out _, out _));
        Assert.Equal("Choose a start date before the end date, up to 24 months apart.", ReportRules.RangeInvalidMessage);
    }

    [Fact]
    public void Collected_stays_hidden_until_orders_record_when_they_were_collected()
    {
        var range = RangeReportCalculator.Build(
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            [new(OrderStatus.Collected, 50m, At(2026, 11, 2), 50m, "o")],
            []);
        Assert.Null(range.Orders.Collected);
        Assert.Null(range.Orders.AverageDaysToCollected);
        Assert.Equal(1, range.Orders.Taken);
    }

    [Fact]
    public void Collected_counts_orders_with_CollectedAtUtc_in_the_range()
    {
        var created = At(2026, 11, 2);
        var collected = At(2026, 11, 10);
        var range = RangeReportCalculator.Build(
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            [new(OrderStatus.Collected, 50m, created, 50m, "o", collected)],
            []);
        Assert.Equal(1, range.Orders.Collected);
        Assert.Equal(8m, range.Orders.AverageDaysToCollected);
    }
}
