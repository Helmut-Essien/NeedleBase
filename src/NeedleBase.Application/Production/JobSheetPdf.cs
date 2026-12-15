using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Receipts;
using NeedleBase.Domain.Common;

namespace NeedleBase.Application.Production;

/// <summary>
/// Job sheet on A5 portrait (web-production P5). A5 is this document only — statements and reports stay on
/// <see cref="NeedleBase.Application.Documents.A4Document"/>. Built from <see cref="JobSheetDto"/>, which has no phone and no money.
/// </summary>
public static class JobSheetPdf
{
    private const double PageW = 419.53;
    private const double PageH = 595.28;
    private const double Left = 36;
    private const double Right = PageW - 36;
    private const double ContentW = Right - Left;
    private const double FooterTop = PageH - 36;

    private static readonly PdfColour Ink = PdfColour.Hex("#202A32");
    private static readonly PdfColour Muted = PdfColour.Hex("#5B656B");
    private static readonly PdfColour Rule = PdfColour.Hex("#DDE3DF");
    private static readonly PdfColour Paper = PdfColour.Hex("#F4F6F5");

    private static readonly Lazy<TrueTypeFont> RegularFont = new(() => TrueTypeFont.Load("NotoSans-Regular-Receipt.ttf", "NotoSans-Regular"));
    private static readonly Lazy<TrueTypeFont> BoldFont = new(() => TrueTypeFont.Load("NotoSans-Bold-Receipt.ttf", "NotoSans-Bold"));

    public static byte[] Build(string shopName, IReadOnlyList<JobSheetDto> sheets, bool truncated)
    {
        var doc = new PdfDocumentWriter(PageW, PageH);
        var regular = doc.AddFont(RegularFont.Value);
        var bold = doc.AddFont(BoldFont.Value);
        if (sheets.Count == 0)
        {
            var empty = doc.AddPage();
            Write(empty, regular, 12, 48, ProductionRules.NoSheetsMessage, Ink);
            return doc.Build();
        }

        var shop = TextCut.Max(string.IsNullOrWhiteSpace(shopName) ? "Shop" : shopName.Trim(), 80);
        for (var i = 0; i < sheets.Count; i++)
        {
            Draw(doc, regular, bold, shop, sheets[i], truncated && i == 0);
        }

        return doc.Build();
    }

    private sealed class Cursor
    {
        public required PdfPage Page { get; set; }
        public double Y { get; set; }
    }

    private static void Draw(PdfDocumentWriter doc, PdfFontUse regular, PdfFontUse bold, string shop, JobSheetDto sheet, bool showCap)
    {
        var cursor = new Cursor { Page = doc.AddPage(), Y = 32 };
        cursor.Y = Header(cursor.Page, bold, regular, cursor.Y, shop, sheet, full: true, showCap);

        void Ensure(double need)
        {
            if (cursor.Y + need <= FooterTop)
            {
                return;
            }

            cursor.Page = doc.AddPage();
            cursor.Y = Header(cursor.Page, bold, regular, 32, shop, sheet, full: false, showCap: false);
        }

        Ensure(20);
        cursor.Y = Write(cursor.Page, regular, 12, cursor.Y, "Customer: " + sheet.CustomerFirstName, Ink);
        if (sheet.DueDisplay is { } due)
        {
            cursor.Y = Write(cursor.Page, regular, 11, cursor.Y, due, Ink);
        }

        if (sheet.FittingDisplay is { } fitting)
        {
            cursor.Y = Write(cursor.Page, regular, 11, cursor.Y, fitting, Ink);
        }

        if (sheet.OrderNotes is { } notes)
        {
            Ensure(16);
            cursor.Y = Write(cursor.Page, bold, 11, cursor.Y, "Order notes", Ink);
            Paragraph(cursor, regular, notes, Ensure);
        }

        foreach (var line in sheet.Lines)
        {
            Ensure(36);
            cursor.Y = Write(cursor.Page, bold, 12, cursor.Y, $"{line.Quantity} × {line.Garment}", Ink);
            if (line.Measurements.Count > 0)
            {
                cursor.Y = Write(cursor.Page, regular, 10, cursor.Y, $"Measurements ({line.Unit})", Muted);
                foreach (var measurement in line.Measurements)
                {
                    Ensure(16);
                    cursor.Y = Write(cursor.Page, regular, 11, cursor.Y, measurement, Ink);
                }
            }

            if (line.Notes is { } lineNotes)
            {
                Paragraph(cursor, regular, lineNotes, Ensure);
            }
        }

        const double boxMin = 120;
        if (FooterTop - cursor.Y < boxMin)
        {
            cursor.Page = doc.AddPage();
            cursor.Y = Header(cursor.Page, bold, regular, 32, shop, sheet, full: false, showCap: false);
        }

        var height = Math.Max(boxMin, FooterTop - cursor.Y);
        cursor.Page.Box(Left, cursor.Y, ContentW, height, Paper, Rule, 0.75);
        cursor.Page.Text(regular, 11, Left + 8, cursor.Y + 16, "Notes", Muted);
    }

    private static double Header(
        PdfPage page, PdfFontUse bold, PdfFontUse regular, double y, string shop, JobSheetDto sheet, bool full, bool showCap)
    {
        if (full)
        {
            y = Write(page, bold, 12, y, shop, Ink);
        }

        y = Write(page, bold, 14, y, $"Job sheet · Order #{sheet.DisplayRef}" + (full ? "" : " (continued)"), Ink);
        if (showCap)
        {
            y = Write(page, regular, 10, y, ProductionRules.ShowingFirst, Muted);
        }

        page.Line(Left, y, Right, y, Rule, 0.75);
        return y + 10;
    }

    private static void Paragraph(Cursor cursor, PdfFontUse font, string text, Action<double> ensure)
    {
        foreach (var raw in text.Replace("\r", string.Empty).Split('\n'))
        {
            var lines = Wrap(font, 11, raw, ContentW);
            if (lines.Count == 0)
            {
                lines.Add(string.Empty);
            }

            foreach (var line in lines)
            {
                ensure(16);
                cursor.Y = Write(cursor.Page, font, 11, cursor.Y, line, Ink);
            }
        }
    }

    private static List<string> Wrap(PdfFontUse font, double size, string text, double width)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var lines = new List<string>();
        var current = string.Empty;
        foreach (var word in words)
        {
            var next = current.Length == 0 ? word : current + " " + word;
            if (current.Length == 0 || font.Measure(next, size) <= width)
            {
                current = next;
            }
            else
            {
                lines.Add(current);
                current = word;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    private static double Write(PdfPage page, PdfFontUse font, double size, double y, string text, PdfColour colour)
    {
        page.Text(font, size, Left, y + size, text, colour);
        return y + size + 4;
    }
}
