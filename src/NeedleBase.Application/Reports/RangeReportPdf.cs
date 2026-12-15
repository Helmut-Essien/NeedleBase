using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Documents;

namespace NeedleBase.Application.Reports;

/// <summary>A4 report for a date range (web-reports R5). The DTO is the only source of the numbers.</summary>
public static class RangeReportPdf
{
    private static readonly DocumentColumn[] MonthColumns =
    [
        new("Month", 1.6),
        new("Money in", 1.1, DocumentAlign.Right),
        new("Spent", 1.1, DocumentAlign.Right),
        new("Profit", 1.1, DocumentAlign.Right),
        new("Orders", 0.7, DocumentAlign.Right),
        new("Still owed", 1.1, DocumentAlign.Right)
    ];

    private static readonly DocumentColumn[] CategoryColumns =
    [
        new("Category", 2.2),
        new("Count", 0.8, DocumentAlign.Right),
        new("Amount", 1.2, DocumentAlign.Right)
    ];

    private static readonly DocumentColumn[] MethodColumns =
    [
        new("Method", 2.2),
        new("Payments", 0.8, DocumentAlign.Right),
        new("Amount", 1.2, DocumentAlign.Right)
    ];

    private static readonly DocumentColumn[] GarmentColumns =
    [
        new("Garment", 2.2),
        new("Pieces", 0.8, DocumentAlign.Right),
        new("Value", 1.2, DocumentAlign.Right),
        new("Average price", 1.2, DocumentAlign.Right)
    ];

    public static (byte[] Bytes, string FileName) Build(RangeReportDto report, string shopName, string? shopPhone, DateOnly printedOn)
    {
        ArgumentNullException.ThrowIfNull(report);
        var doc = new A4Document(new DocumentHeader(
            string.IsNullOrWhiteSpace(shopName) ? "NeedleBase" : shopName.Trim(),
            shopPhone,
            "Shop report",
            report.Label,
            printedOn));

        doc.Summary(
        [
            ("Money in", report.Totals.MoneyInDisplay),
            ("Spent", report.Totals.SpentDisplay),
            (report.Totals.ProfitLabel, report.Totals.ProfitDisplay),
            ("Still owed at the end", report.Totals.StillOwedDisplay),
            ("Orders taken", report.Orders.Taken.ToString(System.Globalization.CultureInfo.InvariantCulture))
        ]);
        doc.Paragraph(report.ProfitNote, muted: true);

        doc.Heading("Month by month");
        doc.Table(MonthColumns, report.Months.Select(m => (IReadOnlyList<string>)
        [
            m.Label,
            m.MoneyInDisplay,
            m.SpentDisplay,
            (m.IsLoss ? "Loss " : "") + m.ProfitDisplay,
            m.OrdersTaken.ToString(System.Globalization.CultureInfo.InvariantCulture),
            m.StillOwedDisplay
        ]).ToList());

        doc.Heading("Spending by category");
        doc.Table(
            CategoryColumns,
            report.SpentByCategory.Select(c => (IReadOnlyList<string>)[c.Label, c.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), c.TotalDisplay]).ToList(),
            emptyText: "No expenses in this period.");

        doc.Heading("How customers paid");
        doc.Table(
            MethodColumns,
            report.ByMethod.Select(m => (IReadOnlyList<string>)[m.MethodDisplay, m.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), m.AmountDisplay]).ToList(),
            emptyText: "No payments in this period.");

        doc.Heading("What sells");
        doc.Table(
            GarmentColumns,
            report.Garments.Select(g => (IReadOnlyList<string>)
            [
                g.Name,
                g.Pieces.ToString(System.Globalization.CultureInfo.InvariantCulture),
                g.ValueDisplay,
                g.AveragePriceDisplay
            ]).ToList(),
            emptyText: "No garments in this period.");

        doc.Paragraph(ReportRules.RecordsNote, muted: true);
        return (doc.Build(), DocumentFiles.FileName("report", report.To, "pdf"));
    }
}
