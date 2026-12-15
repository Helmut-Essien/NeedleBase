using System.Text;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Documents;
using NeedleBase.TestSupport;

namespace NeedleBase.Application.Tests;

/// <summary>Web-plan D1: shared CSV writer, A4 document layout, file names and download audit entries.</summary>
public class DocumentServiceTests
{
    private static async Task<string> CsvAsync(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<CsvCell>> rows, int maxRows = CsvWriter.DefaultMaxRows, Action<CsvWriter>? inspect = null)
    {
        using var ms = new MemoryStream();
        await using (var csv = new CsvWriter(ms, headers, maxRows))
        {
            foreach (var row in rows)
            {
                await csv.WriteRowAsync(row);
            }

            inspect?.Invoke(csv);
        }

        var bytes = ms.ToArray();
        Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "CSV must start with a UTF-8 BOM");
        return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
    }

    [Fact]
    public async Task Csv_has_bom_header_crlf_plain_amounts_and_sortable_dates()
    {
        var text = await CsvAsync(
            ["Customer", "Due", "Total", "Balance"],
            [[CsvCell.Text("Efua Mensah"), CsvCell.Date(new DateOnly(2026, 12, 18)), CsvCell.Amount(1250m), CsvCell.Amount(-50.5m)]]);

        Assert.Equal("Customer,Due,Total,Balance\r\nEfua Mensah,2026-12-18,1250.00,-50.50\r\n", text);
    }

    [Fact]
    public async Task Csv_with_no_rows_still_has_bom_and_header()
    {
        var text = await CsvAsync(["Order", "Total"], []);
        Assert.Equal("Order,Total\r\n", text);
    }

    [Theory]
    [InlineData("=SUM(A1:A9)", "'=SUM(A1:A9)")]
    [InlineData("+233 24 555 0123", "'+233 24 555 0123")]
    [InlineData("-10", "'-10")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("\tTab", "'\tTab")]
    [InlineData("Kaba, slit", "\"Kaba, slit\"")]
    [InlineData("Say \"hello\"", "\"Say \"\"hello\"\"\"")]
    [InlineData("two\nlines", "\"two\nlines\"")]
    [InlineData(" padded ", "\" padded \"")]
    [InlineData("Ɛfua Ɔwusu GH₵", "Ɛfua Ɔwusu GH₵")]
    [InlineData("", "")]
    public void Csv_text_cells_are_guarded_and_quoted(string input, string expected) =>
        Assert.Equal(expected, CsvWriter.Format(CsvCell.Text(input)));

    [Fact]
    public void Csv_number_and_date_cells_are_never_guarded()
    {
        Assert.Equal("-1250.00", CsvWriter.Format(CsvCell.Amount(-1250m)));
        Assert.Equal("1234567.89", CsvWriter.Format(CsvCell.Amount(1_234_567.891m)));
        Assert.Equal("", CsvWriter.Format(CsvCell.Amount((decimal?)null)));
        Assert.Equal("7", CsvWriter.Format(CsvCell.Number(7)));
        Assert.Equal("", CsvWriter.Format(CsvCell.Date((DateOnly?)null)));
        // 23:30 UTC on 30 Nov is still 30 Nov in Accra (UTC+0).
        Assert.Equal("2026-11-30", CsvWriter.Format(CsvCell.Date(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero))));
        // A string converts to a guarded text cell.
        CsvCell implicitCell = "=1+1";
        Assert.Equal("'=1+1", CsvWriter.Format(implicitCell));
    }

    [Fact]
    public async Task Csv_stops_at_the_row_cap_and_says_so()
    {
        var rows = Enumerable.Range(1, 5).Select(i => (IReadOnlyList<CsvCell>)[CsvCell.Number(i)]);
        var truncated = false;
        var written = 0;
        var text = await CsvAsync(["N"], rows, maxRows: 3, inspect: c => { truncated = c.Truncated; written = c.RowsWritten; });
        Assert.Equal("N\r\n1\r\n2\r\n3\r\n", text);
        Assert.True(truncated);
        Assert.Equal(3, written);
        Assert.Equal("This file shows the first 10,000 rows only. Narrow the filters to get the rest.", DocumentFiles.Truncated(10_000));
    }

    [Fact]
    public async Task Csv_rejects_wrong_cell_count_and_empty_headers()
    {
        using var ms = new MemoryStream();
        Assert.Throws<ArgumentException>(() => new CsvWriter(ms, []));
        await using var csv = new CsvWriter(ms, ["A", "B"]);
        await Assert.ThrowsAsync<ArgumentException>(() => csv.WriteRowAsync([CsvCell.Text("only one")]));
    }

    [Fact]
    public async Task Csv_streams_rows_without_holding_the_whole_file()
    {
        // 10,000 rows go straight to the stream; the writer keeps no row list.
        var rows = Enumerable.Range(1, 10_000).Select(i => (IReadOnlyList<CsvCell>)[CsvCell.Text($"Customer {i}"), CsvCell.Amount(i)]);
        var text = await CsvAsync(["Customer", "Owes"], rows);
        Assert.Equal(10_001, text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.EndsWith("Customer 10000,10000.00\r\n", text);
    }

    [Theory]
    [InlineData("money owed", "csv", "needlebase-money-owed-2026-12-01.csv")]
    [InlineData("Statement – Ɛfua's Kaba!", "PDF", "needlebase-statement-efuas-kaba-2026-12-01.pdf")]
    [InlineData("../../etc/passwd", "csv", "needlebase-etc-passwd-2026-12-01.csv")]
    [InlineData("   ", "csv", "needlebase-2026-12-01.csv")]
    public void File_names_are_safe_and_dated(string what, string ext, string expected) =>
        Assert.Equal(expected, DocumentFiles.FileName(what, new DateOnly(2026, 12, 1), ext));

    [Fact]
    public void File_name_needs_an_extension_and_is_capped()
    {
        Assert.Throws<ArgumentException>(() => DocumentFiles.FileName("x", new DateOnly(2026, 12, 1), "."));
        var name = DocumentFiles.FileName(new string('a', 200), new DateOnly(2026, 12, 1), "csv");
        Assert.Equal("needlebase-" + new string('a', 60) + "-2026-12-01.csv", name);
    }

    private static DocumentHeader Header(string? phone = "+233200000000", string? period = "01 Nov 2026 to 30 Nov 2026") =>
        new("Ama Stitches", phone, "Statement for Efua Mensah", period, new DateOnly(2026, 12, 1));

    [Fact]
    public void A4_document_is_a4_with_header_footer_and_cedi_sign()
    {
        var doc = new A4Document(Header());
        doc.Heading("Orders");
        doc.Table(
            [new DocumentColumn("Date", 1.2), new DocumentColumn("Details", 3), new DocumentColumn("Amount", 1.4, DocumentAlign.Right)],
            [["03 Nov 2026", "Order #ABCD1234 taken — Kaba and slit", "GH₵ 450.00"], ["10 Nov 2026", "Payment (Mobile Money)", "GH₵ 200.00"]],
            totals: ["", "Balance owed", "GH₵ 250.00"]);
        doc.Summary([("Orders", "GH₵ 450.00"), ("Paid", "GH₵ 200.00"), ("Balance owed", "GH₵ 250.00")]);
        doc.Paragraph("Thank you. Ɛfua, please pay the balance when you collect.", muted: true);
        var pdf = doc.Build();

        var raw = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", raw);
        Assert.Contains("/MediaBox [0 0 595.28 841.89]", raw);
        var text = PdfText.Extract(pdf);
        Assert.Contains("Ama Stitches\n", text);
        Assert.Contains("+233 20 000 0000\n", text);
        Assert.Contains("Statement for Efua Mensah\n", text);
        Assert.Contains("Printed 01 Dec 2026\n", text);
        Assert.Contains("Period: 01 Nov 2026 to 30 Nov 2026\n", text);
        Assert.Contains("Amount\n", text);
        Assert.Contains("GH₵ 450.00\n", text);
        Assert.Contains("Balance owed\n", text);
        Assert.Contains("Ɛfua", text);
        Assert.Contains("HelmutCode Solutions · https://helmutcode.com\n", text);
        Assert.DoesNotContain("Made with NeedleBase", text);
        Assert.Contains("Page 1 of 1\n", text);
        Assert.DoesNotContain("\uFFFD", text);
        Assert.DoesNotContain("?", text);
        Assert.Equal(1, PdfText.PageCount(pdf));
    }

    [Fact]
    public void A4_document_without_phone_or_period_leaves_them_out()
    {
        var doc = new A4Document(Header(phone: null, period: null));
        doc.Paragraph("Nothing owed.");
        var text = PdfText.Extract(doc.Build());
        Assert.DoesNotContain("+233", text);
        Assert.DoesNotContain("Period:", text);
        Assert.Contains("Nothing owed.\n", text);
    }

    [Fact]
    public void A4_long_table_repeats_header_and_numbers_every_page()
    {
        var doc = new A4Document(Header());
        var rows = Enumerable.Range(1, 120).Select(i => (IReadOnlyList<string>)[$"Customer {i}", $"GH₵ {i}.00"]);
        Assert.True(doc.Table([new DocumentColumn("Customer", 3), new DocumentColumn("Owes", 1, DocumentAlign.Right)], rows));
        var pdf = doc.Build();
        var pages = PdfText.PageCount(pdf);
        Assert.True(pages >= 3, $"expected several pages, got {pages}");
        var text = PdfText.Extract(pdf);
        Assert.Equal(pages, CountLines(text, "Customer"));                       // header row on every page
        Assert.Equal(pages - 1, CountLines(text, "Statement for Efua Mensah (continued)"));
        Assert.Contains($"Page {pages} of {pages}\n", text);
        Assert.Contains("Customer 120\n", text);
    }

    [Fact]
    public void A4_table_stops_at_the_cap_with_a_note_and_empty_table_says_so()
    {
        var doc = new A4Document(Header());
        var rows = Enumerable.Range(1, 10).Select(i => (IReadOnlyList<string>)[$"Row {i}"]);
        Assert.False(doc.Table([new DocumentColumn("Name", 1)], rows, maxRows: 4));
        doc.Table([new DocumentColumn("Name", 1)], [], emptyText: "No one owes you money right now.");
        var text = PdfText.Extract(doc.Build());
        Assert.Contains("Row 4\n", text);
        Assert.DoesNotContain("Row 5\n", text);
        Assert.Contains("This file shows the first 4 rows only.", text);
        Assert.Contains("No one owes you money right now.\n", text);
    }

    [Fact]
    public void A4_long_cells_are_shortened_and_paragraphs_wrap()
    {
        var doc = new A4Document(Header());
        doc.Table([new DocumentColumn("Note", 1), new DocumentColumn("Amount", 1, DocumentAlign.Right)],
            [[new string('W', 200), "GH₵ 1.00"]]);
        doc.Paragraph(string.Join(' ', Enumerable.Repeat("measurements", 60)));
        var text = PdfText.Extract(doc.Build());
        Assert.Contains("…\n", text);
        var wrapped = new A4Document(Header());
        const string name = "Akosua Boateng of the House of Fine Kente and Bridal Wear";
        wrapped.Table(
            [new DocumentColumn("Customer", 1), new DocumentColumn("Status", 1)],
            [[name, "Ready to collect"]]);
        var wrappedText = PdfText.Extract(wrapped.Build());
        foreach (var word in name.Split(' '))
        {
            Assert.Contains(word, wrappedText);
        }

        Assert.Contains("Ready to collect", wrappedText);
        Assert.DoesNotContain("…", wrappedText);
        var paragraphLines = text.Split('\n').Count(l => l.StartsWith("measurements", StringComparison.Ordinal));
        Assert.True(paragraphLines >= 4, $"paragraph should wrap, got {paragraphLines} lines");
    }

    [Fact]
    public void A4_rejects_bad_input_and_double_build()
    {
        Assert.Throws<ArgumentException>(() => new A4Document(new DocumentHeader("Shop", null, " ", null, new DateOnly(2026, 12, 1))));
        var doc = new A4Document(Header());
        Assert.Throws<ArgumentException>(() => doc.Table([new DocumentColumn("A", 1), new DocumentColumn("B", 1)], [["only one"]]));
        Assert.Throws<ArgumentException>(() => doc.Table([], []));
        doc.Build();
        Assert.Throws<InvalidOperationException>(() => doc.Build());
    }

    [Fact]
    public void A4_period_and_printed_lines_use_dd_mmm_yyyy()
    {
        Assert.Equal("01 Nov 2026 to 30 Nov 2026", A4Document.PeriodLine(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        Assert.Equal("Printed 05 Jan 2027", A4Document.PrintedLine(new DateOnly(2027, 1, 5)));
    }

    [Fact]
    public async Task Download_audit_entries_are_plain_and_throttled_per_person_and_kind()
    {
        var csv = DocumentAudit.Entry(AuditActions.CsvDownloaded, "money owed", "over 90 days");
        Assert.Equal("export.csv_downloaded", csv.Action);
        Assert.Equal("Downloaded money owed (CSV) · Filters: over 90 days", csv.Summary);
        var pdf = DocumentAudit.Entry(AuditActions.PdfDownloaded, "a customer statement");
        Assert.Equal("document.pdf_downloaded", pdf.Action);
        Assert.Equal("Downloaded a customer statement (PDF)", pdf.Summary);
        Assert.Throws<ArgumentException>(() => DocumentAudit.Entry(AuditActions.PaymentsViewed, "x"));
        Assert.True(DocumentAudit.Entry(AuditActions.CsvDownloaded, "x", new string('f', 1000)).Summary.Length <= Domain.Entities.AuditEvent.SummaryMax);
        Assert.Equal("Downloaded a CSV file", AuditActions.Display(AuditActions.CsvDownloaded));
        Assert.Equal("Downloaded a PDF", AuditActions.Display(AuditActions.PdfDownloaded));

        var log = new RecordingAuditLog();
        await DocumentAudit.LogAsync(log, AuditActions.CsvDownloaded, "Money owed", null, "b1", "u1");
        var (entry, key, window) = Assert.Single(log.Entries);
        Assert.Equal("Downloaded Money owed (CSV)", entry.Summary);
        Assert.Equal("export.csv_downloaded:money owed:b1:u1", key);
        Assert.Equal(TimeSpan.FromHours(1), window);
    }

    private static int CountLines(string text, string line) => text.Split('\n').Count(l => l == line);

    private sealed class RecordingAuditLog : IAuditLog
    {
        public List<(AuditEntry Entry, string? Key, TimeSpan? Window)> Entries { get; } = [];

        public Task WriteAsync(AuditEntry entry, string? throttleKey = null, TimeSpan? window = null, CancellationToken cancellationToken = default)
        {
            Entries.Add((entry, throttleKey, window));
            return Task.CompletedTask;
        }
    }
}
