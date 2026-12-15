using System.Globalization;
using NeedleBase.Application.Common;
using NeedleBase.Application.Receipts;

namespace NeedleBase.Application.Documents;

public enum DocumentAlign
{
    Left,
    Right,
}

/// <summary>One table column: heading, share of the page width (relative weight) and alignment (money right).</summary>
public sealed record DocumentColumn(string Heading, double Weight, DocumentAlign Align = DocumentAlign.Left);

/// <summary>
/// The top of every office document. <paramref name="ShopPhone"/> is printed only when the caller passes it
/// (pass it when the shop's plan has <c>ShopPhoneOnReceipts</c>). <paramref name="Period"/> e.g. "01 Nov 2026 to 30 Nov 2026".
/// </summary>
public sealed record DocumentHeader(string ShopName, string? ShopPhone, string Title, string? Period, DateOnly PrintedOn);

/// <summary>
/// A4 portrait document (statements, reports, lists) on the hand-written <see cref="PdfDocumentWriter"/> with the
/// embedded Noto Sans subset, so "GH₵" and Ghanaian letters (Ɛ ɛ Ɔ ɔ) print. Receipts stay A5 (<c>ReceiptPdf</c>).
/// Page 1 has the full header (shop name, phone, title, period, printed date); later pages a short header.
/// Tables repeat their header row on each new page; every page ends with "Page i of N", "HelmutCode Solutions" and https://helmutcode.com.
/// Black text on white with a thin green accent, so it prints clearly in black and white.
/// </summary>
public sealed class A4Document
{
    /// <summary>Default most rows in one table; beyond it the table stops with a note (use the CSV for everything).</summary>
    public const int DefaultMaxTableRows = 5_000;

    internal const double PageW = 595.28; // A4 in points
    internal const double PageH = 841.89;
    private const double Left = 42;
    private const double Right = PageW - 42;
    private const double ContentW = Right - Left;
    private const double FooterTop = PageH - 40;
    private const double Bottom = FooterTop - 10;
    private const double RowH = 17;

    private static readonly PdfColour Accent = PdfColour.Hex("#247A2B");
    private static readonly PdfColour AccentBar = PdfColour.Hex("#2E9E36");
    private static readonly PdfColour Ink = PdfColour.Hex("#202A32");
    private static readonly PdfColour Muted = PdfColour.Hex("#5B656B");
    private static readonly PdfColour Faint = PdfColour.Hex("#8A949A");
    private static readonly PdfColour Rule = PdfColour.Hex("#DDE3DF");
    private static readonly PdfColour RuleLight = PdfColour.Hex("#E8ECEA");
    private static readonly PdfColour Neutral = PdfColour.Hex("#F4F6F5");

    private static readonly Lazy<TrueTypeFont> RegularFont = new(() => TrueTypeFont.Load("NotoSans-Regular-Receipt.ttf", "NotoSans-Regular"));
    private static readonly Lazy<TrueTypeFont> BoldFont = new(() => TrueTypeFont.Load("NotoSans-Bold-Receipt.ttf", "NotoSans-Bold"));

    private static readonly CultureInfo Ghana = CultureInfo.GetCultureInfo("en-GH");

    private readonly PdfDocumentWriter _doc = new(PageW, PageH);
    private readonly PdfFontUse _regular;
    private readonly PdfFontUse _bold;
    private PdfPage _page;
    private double _y;
    private bool _built;

    public A4Document(DocumentHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (string.IsNullOrWhiteSpace(header.Title))
        {
            throw new ArgumentException("A document needs a title.", nameof(header));
        }

        Header = header;
        _regular = _doc.AddFont(RegularFont.Value);
        _bold = _doc.AddFont(BoldFont.Value);
        _page = _doc.AddPage();
        _y = FirstPageHeader();
    }

    public DocumentHeader Header { get; }

    public int PageCount => _doc.Pages.Count;

    /// <summary>A section heading ("Orders", "Payments"). Moves to a new page rather than leaving it alone at the bottom.</summary>
    public void Heading(string text)
    {
        EnsureSpace(18 + RowH * 3);
        _y += 22;
        _page.Text(_bold, 11.5, Left, _y, Fit(_bold, 11.5, text, ContentW), Ink);
        _y += 6;
    }

    /// <summary>Wrapped text across the page width.</summary>
    public void Paragraph(string text, bool muted = false)
    {
        const double size = 9.5;
        foreach (var line in Wrap(_regular, size, text ?? string.Empty, ContentW))
        {
            EnsureSpace(14);
            _y += 14;
            _page.Text(_regular, size, Left, _y, line, muted ? Muted : Ink);
        }

        _y += 2;
    }

    /// <summary>Label/value lines, value right-aligned (totals such as "Balance owed  GH₵ 1,200.00"). Last item in bold.</summary>
    public void Summary(IReadOnlyList<(string Label, string Value)> items, bool boldLast = true)
    {
        ArgumentNullException.ThrowIfNull(items);
        EnsureSpace(items.Count * 16 + 12);
        _y += 6;
        for (var i = 0; i < items.Count; i++)
        {
            var last = boldLast && i == items.Count - 1;
            var font = last ? _bold : _regular;
            var size = last ? 10.5 : 9.5;
            if (last && items.Count > 1)
            {
                _y += 4;
                _page.Line(Left + ContentW * 0.5, _y, Right, _y, Rule);
                _y += 2;
            }

            _y += 16;
            _page.Text(font, size, Left + ContentW * 0.5, _y, Fit(font, size, items[i].Label, ContentW * 0.28), last ? Ink : Muted);
            _page.TextRight(font, size, Right, _y, Fit(font, size, items[i].Value, ContentW * 0.22), Ink);
        }

        _y += 4;
    }

    /// <summary>Vertical space in points.</summary>
    public void Space(double points)
    {
        if (points > 0)
        {
            _y = Math.Min(_y + points, Bottom);
        }
    }

    /// <summary>
    /// A table. Each row must have one cell per column. Stops after <paramref name="maxRows"/> rows with a note and
    /// returns false; true when every row fitted. An empty table shows <paramref name="emptyText"/>.
    /// </summary>
    public bool Table(
        IReadOnlyList<DocumentColumn> columns,
        IEnumerable<IReadOnlyList<string>> rows,
        IReadOnlyList<string>? totals = null,
        int maxRows = DefaultMaxTableRows,
        string emptyText = "Nothing to show.")
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        if (columns.Count == 0)
        {
            throw new ArgumentException("A table needs at least one column.", nameof(columns));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxRows, 1);
        var edges = ColumnEdges(columns);

        EnsureSpace(RowH * 3);
        TableHeader(columns, edges);
        var count = 0;
        var complete = true;
        foreach (var row in rows)
        {
            if (row is null || row.Count != columns.Count)
            {
                throw new ArgumentException($"Each row needs {columns.Count} cells.", nameof(rows));
            }

            if (count >= maxRows)
            {
                complete = false;
                break;
            }

            var lines = WrapCells(columns, edges, row, _regular, 9);
            var height = CellBlockHeight(lines);
            if (_y + height > Bottom && _y > 80)
            {
                NewPage();
                TableHeader(columns, edges);
            }

            PaintCells(columns, edges, lines, _regular, Ink, 9);
            _page.Line(Left, _y, Right, _y, RuleLight, 0.5);
            count++;
        }

        if (count == 0)
        {
            EnsureSpace(RowH);
            _y += 13;
            _page.Text(_regular, 9, Left, _y, Fit(_regular, 9, emptyText, ContentW), Muted);
            _y += 4;
        }

        if (totals is not null)
        {
            if (totals.Count != columns.Count)
            {
                throw new ArgumentException($"The totals row needs {columns.Count} cells.", nameof(totals));
            }

            var totalLines = WrapCells(columns, edges, totals, _bold, 9);
            if (_y + CellBlockHeight(totalLines) + 4 > Bottom && _y > 80)
            {
                NewPage();
                TableHeader(columns, edges);
            }

            _page.Line(Left, _y, Right, _y, Ink, 0.75);
            PaintCells(columns, edges, totalLines, _bold, Ink, 9);
        }

        if (!complete)
        {
            Paragraph(DocumentFiles.Truncated(maxRows), muted: true);
        }

        _y += 6;
        return complete;
    }

    /// <summary>Finishes the footers ("Page i of N") and returns the PDF bytes. Call once.</summary>
    public byte[] Build()
    {
        if (_built)
        {
            throw new InvalidOperationException("The document was already built.");
        }

        _built = true;
        var pages = _doc.Pages;
        for (var i = 0; i < pages.Count; i++)
        {
            var p = pages[i];
            p.Line(Left, FooterTop, Right, FooterTop, Rule);
            p.Text(_regular, 7.5, Left, FooterTop + 14, "HelmutCode Solutions · https://helmutcode.com", Faint);
            p.TextRight(_regular, 8, Right, FooterTop + 14,
                $"Page {(i + 1).ToString(Ghana)} of {pages.Count.ToString(Ghana)}", Muted);
        }

        return _doc.Build();
    }

    /// <summary>"Printed 01 Dec 2026".</summary>
    public static string PrintedLine(DateOnly date) => "Printed " + date.ToString("dd MMM yyyy", Ghana);

    /// <summary>"01 Nov 2026 to 30 Nov 2026" for the header period line.</summary>
    public static string PeriodLine(DateOnly from, DateOnly to) =>
        $"{from.ToString("dd MMM yyyy", Ghana)} to {to.ToString("dd MMM yyyy", Ghana)}";

    private double FirstPageHeader()
    {
        _page.Box(0, 0, PageW, 6, AccentBar);
        var y = 44.0;
        _page.Text(_bold, 18, Left, y, Fit(_bold, 18, Header.ShopName?.Trim() ?? string.Empty, ContentW), Ink);
        if (!string.IsNullOrWhiteSpace(Header.ShopPhone))
        {
            y += 16;
            _page.Text(_regular, 9.5, Left, y, CustomerSearchKeys.FormatPhone(Header.ShopPhone), Muted);
        }

        y += 12;
        _page.Line(Left, y, Right, y, Rule);
        y += 24;
        var printed = PrintedLine(Header.PrintedOn);
        var printedW = _regular.Measure(printed, 9);
        _page.Text(_bold, 14, Left, y, Fit(_bold, 14, Header.Title, ContentW - printedW - 16), Accent);
        _page.TextRight(_regular, 9, Right, y, printed, Muted);
        if (!string.IsNullOrWhiteSpace(Header.Period))
        {
            y += 16;
            _page.Text(_regular, 9.5, Left, y, Fit(_regular, 9.5, "Period: " + Header.Period.Trim(), ContentW), Muted);
        }

        return y + 10;
    }

    private double ContinuationHeader()
    {
        _page.Box(0, 0, PageW, 6, AccentBar);
        _page.Text(_bold, 11, Left, 30, Fit(_bold, 11, Header.ShopName?.Trim() ?? string.Empty, ContentW), Ink);
        _page.Text(_regular, 9, Left, 44, Fit(_regular, 9, $"{Header.Title} (continued)", ContentW), Muted);
        _page.Line(Left, 54, Right, 54, Rule);
        return 60;
    }

    private void NewPage()
    {
        _page = _doc.AddPage();
        _y = ContinuationHeader();
    }

    private void EnsureSpace(double needed)
    {
        if (_y + needed > Bottom)
        {
            NewPage();
        }
    }

    private static double[] ColumnEdges(IReadOnlyList<DocumentColumn> columns)
    {
        var total = columns.Sum(c => c.Weight > 0 ? c.Weight : 1);
        var edges = new double[columns.Count + 1];
        edges[0] = Left;
        for (var i = 0; i < columns.Count; i++)
        {
            var w = columns[i].Weight > 0 ? columns[i].Weight : 1;
            edges[i + 1] = edges[i] + ContentW * w / total;
        }

        edges[^1] = Right;
        return edges;
    }

    private void TableHeader(IReadOnlyList<DocumentColumn> columns, double[] edges)
    {
        var lines = WrapCells(columns, edges, columns.Select(c => c.Heading).ToList(), _bold, 8);
        var height = CellBlockHeight(lines);
        _y += 4;
        _page.Box(Left, _y, ContentW, height, Neutral);
        PaintCells(columns, edges, lines, _bold, Muted, 8);
        _page.Line(Left, _y, Right, _y, Rule);
    }

    /// <summary>Words stay whole and wrap onto the next line. A single word wider than the cell is shortened.</summary>
    private static List<string>[] WrapCells(
        IReadOnlyList<DocumentColumn> columns, double[] edges, IReadOnlyList<string> cells, PdfFontUse font, double size)
    {
        var result = new List<string>[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            var (left, right) = CellEdges(columns.Count, edges, i);
            var lines = Wrap(font, size, cells[i] ?? string.Empty, Math.Max(right - left, 4))
                .Where(line => line.Length > 0)
                .ToList();
            result[i] = lines.Count == 0 ? [string.Empty] : lines;
        }

        return result;
    }

    private static (double Left, double Right) CellEdges(int count, double[] edges, int i)
    {
        var left = edges[i] + (i == 0 ? 0 : 4);
        var right = edges[i + 1] - (i == count - 1 ? 0 : 4);
        return (left, right);
    }

    private static double CellBlockHeight(IReadOnlyList<List<string>> lines) =>
        5 + lines.Max(line => line.Count) * 12;

    private void PaintCells(
        IReadOnlyList<DocumentColumn> columns, double[] edges, IReadOnlyList<List<string>> lines, PdfFontUse font, PdfColour colour, double size)
    {
        var baseline = _y + 12;
        for (var i = 0; i < columns.Count; i++)
        {
            var (left, right) = CellEdges(columns.Count, edges, i);
            for (var n = 0; n < lines[i].Count; n++)
            {
                var y = baseline + n * 12;
                if (columns[i].Align == DocumentAlign.Right)
                {
                    _page.TextRight(font, size, right, y, lines[i][n], colour);
                }
                else
                {
                    _page.Text(font, size, left, y, lines[i][n], colour);
                }
            }
        }

        _y += CellBlockHeight(lines);
    }

    private static string Fit(PdfFontUse font, double size, string text, double maxWidth) => ReceiptPdf.Fit(font, size, text, maxWidth);

    internal static IEnumerable<string> Wrap(PdfFontUse font, double size, string text, double maxWidth)
    {
        foreach (var paragraph in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = string.Empty;
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = line.Length == 0 ? word : line + " " + word;
                if (font.Measure(candidate, size) <= maxWidth)
                {
                    line = candidate;
                    continue;
                }

                if (line.Length > 0)
                {
                    yield return line;
                }

                line = font.Measure(word, size) <= maxWidth ? word : Fit(font, size, word, maxWidth);
            }

            yield return line;
        }
    }
}
