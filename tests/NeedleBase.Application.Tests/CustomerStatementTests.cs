using NeedleBase.Application.Owed;

namespace NeedleBase.Application.Tests;

/// <summary>
/// Web-owes OW4: statement maths — opening balance, voided payment shown but never counted, cancelled order
/// adds then removes its total, overpaid closing. Hand-worked example (matches the plan's acceptance case):
/// order #A GH₵ 300 taken 1 Nov, GH₵ 100 MoMo paid 3 Nov, GH₵ 50 cash paid 4 Nov then voided,
/// order #B GH₵ 200 taken 2 Nov and cancelled 6 Nov → GH₵ 200 owed.
/// </summary>
public class CustomerStatementTests
{
    private static readonly DateTimeOffset Nov1 = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);

    private static CustomerStatement.OrderInput[] Orders =>
    [
        new("o1", "A", "New", 300m, Nov1, Nov1),
        new("o2", "B", "Cancelled", 200m, Nov1.AddDays(1), Nov1.AddDays(5))
    ];

    private static CustomerStatement.PaymentInput[] Payments =>
    [
        new("p1", "o1", 100m, "MoMo", Nov1.AddDays(2), false),
        new("p2", "o1", 50m, "Cash", Nov1.AddDays(3), true)
    ];

    [Fact]
    public void AllTime_LinesInOrder_VoidedShownNotCounted_CancelledRemoved()
    {
        var result = CustomerStatement.Build(Orders, Payments, null, null);

        Assert.Equal(0m, result.OpeningBalance);
        Assert.Equal(200m, result.ClosingBalance);
        Assert.Equal(
            [CustomerStatement.KindOrderTaken, CustomerStatement.KindOrderTaken, CustomerStatement.KindPayment,
             CustomerStatement.KindPaymentVoided, CustomerStatement.KindOrderCancelled],
            result.Lines.Select(l => l.Kind).ToList());
        Assert.Equal([300m, 500m, 400m, 400m, 200m], result.Lines.Select(l => l.RunningBalance).ToList());

        var voided = result.Lines.Single(l => l.IsVoided);
        Assert.Equal("Payment voided — not counted", voided.Description);
        Assert.Equal(50m, voided.PaymentAmount);
        Assert.Equal("Payment (Mobile Money)", result.Lines.Single(l => l.Kind == CustomerStatement.KindPayment).Description);
        Assert.Equal("Order #B cancelled", result.Lines[^1].Description);
        Assert.Equal(-200m, result.Lines[^1].ChargeAmount);
    }

    [Fact]
    public void PerOrderSummary_VoidedNeverPaid_CancelledKeepsRecordedPayments()
    {
        var result = CustomerStatement.Build(Orders, Payments, null, null);

        var a = Assert.Single(result.Orders, o => o.DisplayRef == "A");
        Assert.Equal((300m, 100m, 200m), (a.TotalAmount, a.PaidAmount, a.Balance));
        var b = Assert.Single(result.Orders, o => o.DisplayRef == "B");
        Assert.Equal((200m, 0m, 200m), (b.TotalAmount, b.PaidAmount, b.Balance));
        Assert.Equal("Cancelled", b.Status);
    }

    [Fact]
    public void PeriodAfterEvents_OpeningCarriesBalance_NoLines()
    {
        var result = CustomerStatement.Build(Orders, Payments, new DateOnly(2026, 12, 1), null);

        Assert.Equal(200m, result.OpeningBalance);
        Assert.Empty(result.Lines);
        Assert.Equal(200m, result.ClosingBalance);
    }

    [Fact]
    public void PeriodMiddle_OpeningExcludesLaterEvents_ClosingStopsAtPeriodEnd()
    {
        // 2–3 Nov: order #B taken and GH₵ 100 paid; order #A's 1 Nov charge is the opening.
        var result = CustomerStatement.Build(Orders, Payments, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 3));

        Assert.Equal(300m, result.OpeningBalance);
        Assert.Equal(["Order #B taken", "Payment (Mobile Money)"], result.Lines.Select(l => l.Description).ToList());
        Assert.Equal(400m, result.ClosingBalance);
    }

    [Fact]
    public void Overpaid_ClosingIsNegative()
    {
        var result = CustomerStatement.Build(
            [new CustomerStatement.OrderInput("o1", "A", "Collected", 100m, Nov1, Nov1)],
            [new CustomerStatement.PaymentInput("p1", "o1", 150m, "Cash", Nov1.AddDays(1), false)],
            null, null);

        Assert.Equal(-50m, result.ClosingBalance);
        Assert.Equal(150m, result.Lines[^1].PaymentAmount);
    }

    [Fact]
    public void CancelledOrderWithPayment_ClosingIsMoneyHeld()
    {
        // Taken 300, paid 100, cancelled: closing −100 (the shop holds GH₵ 100 not yet refunded).
        var result = CustomerStatement.Build(
            [new CustomerStatement.OrderInput("o1", "A", "Cancelled", 300m, Nov1, Nov1.AddDays(4))],
            [new CustomerStatement.PaymentInput("p1", "o1", 100m, "Cash", Nov1.AddDays(1), false)],
            null, null);

        Assert.Equal(-100m, result.ClosingBalance);
        var order = Assert.Single(result.Orders);
        Assert.Equal(100m, order.PaidAmount);
    }

    [Fact]
    public void NoHistory_EmptyStatement()
    {
        var result = CustomerStatement.Build([], [], null, null);

        Assert.Equal(0m, result.OpeningBalance);
        Assert.Empty(result.Lines);
        Assert.Equal(0m, result.ClosingBalance);
        Assert.Empty(result.Orders);
    }

    [Theory]
    [InlineData(null, null, "All time")]
    [InlineData("2026-11-01", "2026-11-30", "01 Nov 2026 to 30 Nov 2026")]
    [InlineData("2026-11-01", null, "From 01 Nov 2026")]
    [InlineData(null, "2026-11-30", "Up to 30 Nov 2026")]
    public void PeriodLabel_ReadsPlainly(string? from, string? to, string expected)
    {
        Assert.Equal(expected, CustomerStatement.PeriodLabel(
            from is null ? null : DateOnly.Parse(from), to is null ? null : DateOnly.Parse(to)));
    }
}
