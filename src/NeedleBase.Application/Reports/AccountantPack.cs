using System.IO.Compression;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Documents;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Reports;

/// <summary>One payment row in the accountant pack. Payments do not store who recorded them, so that column is blank.</summary>
public sealed record PackPaymentRow(DateOnly Date, string OrderRef, string Customer, string Method, decimal Amount, bool Voided);

/// <summary>One expense row in the accountant pack, including voided rows (marked, not in the profit figure).</summary>
public sealed record PackExpenseRow(DateOnly Date, string Category, decimal Amount, string? OrderRef, string? Note, string? RecordedBy, bool Voided);

/// <summary>One order created in the range. Paid and balance are the current figures (voided payments excluded).</summary>
public sealed record PackOrderRow(string OrderRef, string Customer, DateOnly Created, string Status, decimal Total, decimal Paid);

/// <summary>
/// ZIP the owner downloads and sends herself (web-reports R5). NeedleBase never emails it.
/// Files: <c>summary.pdf</c>, <c>payments.csv</c>, <c>expenses.csv</c>, <c>orders.csv</c>, <c>months.csv</c>.
/// </summary>
public static class AccountantPack
{
    public const int MaxRows = 100_000;

    public static async Task<(byte[] Bytes, string FileName, bool Truncated)> BuildAsync(
        RangeReportDto report,
        string shopName,
        string? shopPhone,
        DateOnly printedOn,
        IReadOnlyList<PackPaymentRow> payments,
        IReadOnlyList<PackExpenseRow> expenses,
        IReadOnlyList<PackOrderRow> orders,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        var truncated = payments.Count > MaxRows || expenses.Count > MaxRows || orders.Count > MaxRows;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var pdf = RangeReportPdf.Build(report, shopName, shopPhone, printedOn);
            WriteBytes(zip, "summary.pdf", pdf.Bytes);
            await WriteCsvAsync(zip, "payments.csv", ["Date", "Order", "Customer", "Method", "Amount", "Voided", "Recorded by"],
                payments.Take(MaxRows).Select(p => (IReadOnlyList<CsvCell>)
                [
                    CsvCell.Date(p.Date),
                    CsvCell.Text(p.OrderRef),
                    CsvCell.Text(p.Customer),
                    CsvCell.Text(PaymentMethod.DisplayName(p.Method)),
                    CsvCell.Amount(p.Amount),
                    CsvCell.Text(p.Voided ? "Yes" : "No"),
                    CsvCell.Text(string.Empty)
                ]), cancellationToken).ConfigureAwait(false);
            await WriteCsvAsync(zip, "expenses.csv", ["Date", "Category", "Amount", "Order", "Note", "Recorded by", "Voided"],
                expenses.Take(MaxRows).Select(e => (IReadOnlyList<CsvCell>)
                [
                    CsvCell.Date(e.Date),
                    CsvCell.Text(ExpenseCategory.DisplayName(e.Category)),
                    CsvCell.Amount(e.Amount),
                    CsvCell.Text(e.OrderRef),
                    CsvCell.Text(e.Note),
                    CsvCell.Text(e.RecordedBy),
                    CsvCell.Text(e.Voided ? "Yes" : "No")
                ]), cancellationToken).ConfigureAwait(false);
            await WriteCsvAsync(zip, "orders.csv", ["Order", "Customer", "Created", "Status", "Total", "Paid", "Balance"],
                orders.Take(MaxRows).Select(o => (IReadOnlyList<CsvCell>)
                [
                    CsvCell.Text(o.OrderRef),
                    CsvCell.Text(o.Customer),
                    CsvCell.Date(o.Created),
                    CsvCell.Text(OrderStatus.DisplayName(o.Status)),
                    CsvCell.Amount(o.Total),
                    CsvCell.Amount(o.Paid),
                    CsvCell.Amount(o.Total - o.Paid)
                ]), cancellationToken).ConfigureAwait(false);
            await WriteCsvAsync(zip, "months.csv", ["Month", "Money in", "Spent", "Profit", "Orders", "Still owed"],
                report.Months.Select(m => (IReadOnlyList<CsvCell>)
                [
                    CsvCell.Text(m.Month),
                    CsvCell.Amount(m.MoneyIn),
                    CsvCell.Amount(m.Spent),
                    CsvCell.Amount(m.Profit),
                    CsvCell.Number(m.OrdersTaken),
                    CsvCell.Amount(m.StillOwed)
                ]), cancellationToken).ConfigureAwait(false);
        }

        return (stream.ToArray(), DocumentFiles.FileName("accountant-pack", report.To, "zip"), truncated);
    }

    private static void WriteBytes(ZipArchive zip, string name, byte[] bytes)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        using var output = entry.Open();
        output.Write(bytes);
    }

    private static async Task WriteCsvAsync(
        ZipArchive zip, string name, string[] headers, IEnumerable<IReadOnlyList<CsvCell>> rows, CancellationToken cancellationToken)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        await using var output = entry.Open();
        using var buffer = new MemoryStream();
        await using var writer = new CsvWriter(buffer, headers, MaxRows);
        foreach (var row in rows)
        {
            if (!await writer.WriteRowAsync(row, cancellationToken).ConfigureAwait(false))
            {
                break;
            }
        }

        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        buffer.Position = 0;
        await buffer.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }
}
