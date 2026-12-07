using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Owed;

namespace NeedleBase.Application.Tests;

/// <summary>
/// Web-owes OW5: the statement PDF carries the same words and numbers as the screen statement (DTO in,
/// A4 PDF out), with the plan's file name. Text is extracted with the shared <c>PdfText</c> helper.
/// </summary>
public class StatementPdfTests
{
    private static readonly DateOnly Printed = new(2026, 12, 2);

    private static CustomerStatementDto Statement(string customerName = "Efua Mensah")
    {
        var at = new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);
        var built = CustomerStatement.Build(
            [
                new CustomerStatement.OrderInput("o1", "ORD1", "New", 300m, at, at),
                new CustomerStatement.OrderInput("o2", "ORD2", "Cancelled", 200m, at.AddDays(1), at.AddDays(5))
            ],
            [
                new CustomerStatement.PaymentInput("p1", "o1", 100m, "MoMo", at.AddDays(2), false),
                new CustomerStatement.PaymentInput("p2", "o1", 50m, "Cash", at.AddDays(3), true)
            ],
            null, null);
        return new CustomerStatementDto("c1", customerName, "+233 24 555 0123", "efua@example.test",
            "Ama Stitches", "+233 24 555 9999", null, null, "All time",
            built.OpeningBalance, built.Lines, built.ClosingBalance, built.Orders);
    }

    [Fact]
    public void Pdf_carries_statement_words_numbers_and_voided_line()
    {
        var (bytes, fileName) = StatementPdf.Build(Statement(), Printed);

        Assert.Equal("statement-efua-2026-12-02.pdf", fileName);
        Assert.StartsWith("%PDF-1.4", System.Text.Encoding.ASCII.GetString(bytes));
        var text = NeedleBase.TestSupport.PdfText.Extract(bytes);
        Assert.Contains("Ama Stitches", text);
        Assert.Contains("Statement for Efua Mensah", text);
        Assert.Contains("Period: All time", text);
        Assert.Contains("Printed 02 Dec 2026", text);
        Assert.Contains("Order #ORD1 taken", text);
        Assert.Contains("Payment (Mobile Money)", text);
        Assert.Contains("Payment voided — not counted", text);
        Assert.Contains("Order #ORD2 cancelled", text);
        Assert.Contains("GH₵ 200.00", text);
        Assert.Contains("Balance owed GH₵ 200.00", text);
        Assert.Contains("Thank you — Ama Stitches", text);
        Assert.Contains("HelmutCode Solutions · https://helmutcode.com", text);
        Assert.Contains("Page 1 of 1", text);
        Assert.Equal(1, NeedleBase.TestSupport.PdfText.PageCount(bytes));
    }

    [Fact]
    public void Ghanaian_letters_print_and_slug_the_file_name()
    {
        var (bytes, fileName) = StatementPdf.Build(Statement("Ɛfua Ɔsei"), Printed);

        Assert.Equal("statement-efua-2026-12-02.pdf", fileName); // first name only, per the plan
        Assert.Contains("Ɛfua Ɔsei", NeedleBase.TestSupport.PdfText.Extract(bytes));
    }

    [Fact]
    public void No_orders_yet_still_makes_a_statement()
    {
        var empty = Statement() with
        {
            Lines = [], Orders = [], OpeningBalance = 0m, ClosingBalance = 0m
        };
        var (bytes, _) = StatementPdf.Build(empty, Printed);
        var text = NeedleBase.TestSupport.PdfText.Extract(bytes);
        Assert.Contains("Nothing owed", text);
        Assert.Contains("No orders yet for this customer.", text);
    }
}
