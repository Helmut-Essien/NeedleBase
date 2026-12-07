using System.Globalization;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Documents;

namespace NeedleBase.Application.Owed;

/// <summary>
/// Renders a customer statement as an A4 PDF (web-owes OW5) on the D1 <see cref="A4Document"/>: same words and
/// numbers as the screen statement (the DTO is the single source), shop phone only when the plan shows it
/// (already decided on the DTO). Voided lines carry the words "Payment voided — not counted" — in print, text
/// does the marking, not colour. File name: <c>statement-{first-name}-{yyyy-MM-dd}.pdf</c>.
/// </summary>
public static class StatementPdf
{
    private static readonly DocumentColumn[] LineColumns =
    [
        new("Date", 0.9),
        new("Details", 2.8),
        new("Charges", 1.05, DocumentAlign.Right),
        new("Payments", 1.05, DocumentAlign.Right),
        new("Balance", 1.05, DocumentAlign.Right)
    ];

    private static readonly DocumentColumn[] OrderColumns =
    [
        new("Order", 1.2),
        new("Status", 1.1),
        new("Total", 1, DocumentAlign.Right),
        new("Paid", 1, DocumentAlign.Right),
        new("Balance", 1, DocumentAlign.Right)
    ];

    public static (byte[] Bytes, string FileName) Build(CustomerStatementDto statement, DateOnly printedOn)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var doc = new A4Document(new DocumentHeader(
            statement.ShopName, statement.ShopPhoneDisplay, $"Statement for {statement.CustomerName}",
            statement.PeriodLabel, printedOn));

        var contact = string.IsNullOrWhiteSpace(statement.CustomerEmail)
            ? statement.CustomerPhoneDisplay
            : $"{statement.CustomerPhoneDisplay} · {statement.CustomerEmail}";
        doc.Paragraph(contact, muted: true);

        var rows = new List<IReadOnlyList<string>>
        {
            new[] { string.Empty, "Opening balance", string.Empty, string.Empty, statement.OpeningDisplay }
        };
        rows.AddRange(statement.Lines.Select(l => (IReadOnlyList<string>)new[]
        {
            l.DateDisplay, l.Description, l.ChargeDisplay ?? string.Empty,
            l.PaymentDisplay ?? string.Empty, l.RunningBalanceDisplay
        }));
        doc.Table(LineColumns, rows);
        doc.Summary([(statement.ClosingLabel, statement.ClosingDisplay)]);

        doc.Heading("Orders");
        doc.Table(OrderColumns,
            statement.Orders.Select(o => (IReadOnlyList<string>)new[]
            {
                "#" + o.DisplayRef, o.StatusDisplay, o.TotalDisplay, o.PaidDisplay, o.BalanceDisplay
            }).ToList(),
            emptyText: "No orders yet for this customer.");

        doc.Space(10);
        doc.Paragraph($"Thank you — {statement.ShopName}", muted: true);

        var firstName = DocumentFiles.Slug(PersonName.FirstName(statement.CustomerName), 40);
        var day = printedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var fileName = firstName.Length == 0 ? $"statement-{day}.pdf" : $"statement-{firstName}-{day}.pdf";
        return (doc.Build(), fileName);
    }
}
