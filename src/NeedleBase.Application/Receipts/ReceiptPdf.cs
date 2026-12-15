namespace NeedleBase.Application.Receipts;

/// <summary>
/// Payment receipt layout on A5 portrait (148 × 210 mm). A5 reads well on a phone screen (most customers open it
/// in WhatsApp or email) and still prints cleanly on A4 (two to a sheet, or scaled to fit). Black text on white,
/// with a thin NeedleBase green accent, a light green "amount paid" panel and light grey rules, so it prints
/// clearly in black and white. Long garment lists continue on more pages with a short header and page numbers.
/// </summary>
internal static class ReceiptPdf
{
    private const double PageW = 419.53; // A5 in points
    private const double PageH = 595.28;
    private const double Left = 36;
    private const double Right = PageW - 36;
    private const double ContentW = Right - Left;
    private const double FooterTop = PageH - 52;

    // Brand (design-system Colors.xaml): PrimaryDark, Primary, PrimaryLight, Charcoal, Gray600, Gray500, Gray300/200.
    private static readonly PdfColour Accent = PdfColour.Hex("#247A2B");
    private static readonly PdfColour AccentBar = PdfColour.Hex("#2E9E36");
    private static readonly PdfColour AccentTint = PdfColour.Hex("#E8F5E9");
    private static readonly PdfColour Ink = PdfColour.Hex("#202A32");
    private static readonly PdfColour Muted = PdfColour.Hex("#5B656B");
    private static readonly PdfColour Faint = PdfColour.Hex("#8A949A");
    private static readonly PdfColour Rule = PdfColour.Hex("#DDE3DF");
    private static readonly PdfColour RuleLight = PdfColour.Hex("#E8ECEA");
    private static readonly PdfColour Neutral = PdfColour.Hex("#F4F6F5");
    private static readonly PdfColour Danger = PdfColour.Hex("#B91C1C");
    private static readonly PdfColour DangerTint = PdfColour.Hex("#FEE2E2");

    private static readonly Lazy<TrueTypeFont> RegularFont = new(() => TrueTypeFont.Load("NotoSans-Regular-Receipt.ttf", "NotoSans-Regular"));
    private static readonly Lazy<TrueTypeFont> BoldFont = new(() => TrueTypeFont.Load("NotoSans-Bold-Receipt.ttf", "NotoSans-Bold"));

    // Garment table columns (right edges for numbers).
    private const double QtyRight = Left + 214;
    private const double PriceRight = Left + 284;
    private const double TotalRight = Right;
    private const double RowH = 18;

    public static byte[] Build(PaymentReceiptShareModel m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var doc = new PdfDocumentWriter(PageW, PageH);
        var regular = doc.AddFont(RegularFont.Value);
        var bold = doc.AddFont(BoldFont.Value);
        var ctx = new Ctx(doc, regular, bold, m);

        var page = ctx.NewPage();
        var y = FirstPageHeader(page, ctx);

        y = Details(page, ctx, y);
        y = StatusBanner(page, ctx, y);
        y = AmountPanel(page, ctx, y);

        if (m.Garments is { Count: > 0 } garments)
        {
            (page, y) = GarmentTable(page, ctx, y, garments);
        }

        const double totalsNeed = 96;
        if (y + totalsNeed > FooterTop - 8)
        {
            page = ctx.NewPage();
            y = ContinuationHeader(page, ctx);
        }

        Totals(page, ctx, y);

        Footers(ctx);
        return doc.Build();
    }

    private static double FirstPageHeader(PdfPage page, Ctx c)
    {
        page.Box(0, 0, PageW, 6, AccentBar);
        page.Text(c.Bold, 17, Left, 46, Fit(c.Bold, 17, c.M.BusinessName.Trim(), ContentW), Ink);
        var y = 46.0;
        if (!string.IsNullOrWhiteSpace(c.M.BusinessPhone))
        {
            y += 16;
            page.Text(c.Regular, 9.5, Left, y, NeedleBase.Application.Common.CustomerSearchKeys.FormatPhone(c.M.BusinessPhone), Muted);
        }

        y += 12;
        page.Line(Left, y, Right, y, Rule);
        y += 24;
        page.Text(c.Bold, 13, Left, y, "Payment receipt", Accent);
        return y + 8;
    }

    private static double ContinuationHeader(PdfPage page, Ctx c)
    {
        page.Box(0, 0, PageW, 6, AccentBar);
        // Two lines, so a long shop name never runs into the continuation label.
        page.Text(c.Bold, 11, Left, 32, Fit(c.Bold, 11, c.M.BusinessName.Trim(), ContentW), Ink);
        page.Text(c.Regular, 9, Left, 46, Fit(c.Regular, 9, $"Payment receipt · Order #{c.M.OrderDisplayRef} (continued)", ContentW), Muted);
        page.Line(Left, 56, Right, 56, Rule);
        return 64;
    }

    private static double Details(PdfPage page, Ctx c, double top)
    {
        var col2 = Left + ContentW / 2 + 8;
        var colW = ContentW / 2 - 8;
        var y = top + 16;
        Field(page, c, Left, y, "CUSTOMER", c.M.CustomerName, colW);
        Field(page, c, col2, y, "ORDER", $"#{c.M.OrderDisplayRef}", colW);
        y += 32;
        Field(page, c, Left, y, "DATE PAID", c.M.DateText, colW);
        Field(page, c, col2, y, "PAID BY", c.M.MethodText, colW);
        return y + 20;
    }

    private static void Field(PdfPage page, Ctx c, double x, double labelBaseline, string label, string value, double width)
    {
        page.Text(c.Bold, 7.5, x, labelBaseline, label, Faint);
        page.Text(c.Regular, 10.5, x, labelBaseline + 14, Fit(c.Regular, 10.5, value, width), Ink);
    }

    private static double StatusBanner(PdfPage page, Ctx c, double top)
    {
        if (c.M.IsVoided)
        {
            page.Box(Left, top + 6, ContentW, 30, DangerTint, Danger, 0.75);
            page.Text(c.Bold, 10, Left + 10, top + 25, "VOIDED", Danger);
            page.Text(c.Regular, 8.5, Left + 62, top + 25,
                Fit(c.Regular, 8.5, PaymentReceiptShare.VoidedLine, ContentW - 72), Danger);
            return top + 44;
        }

        if (c.M.IsOrderCancelled)
        {
            page.Box(Left, top + 6, ContentW, 30, Neutral, Muted, 0.75);
            page.Text(c.Bold, 10, Left + 10, top + 25, "ORDER CANCELLED", Ink);
            page.Text(c.Regular, 8.5, Left + 124, top + 25, Fit(c.Regular, 8.5, "Payments already made stay on record.", ContentW - 134), Muted);
            return top + 44;
        }

        return top;
    }

    private static double AmountPanel(PdfPage page, Ctx c, double top)
    {
        var y = top + 6;
        const double h = 50;
        var voided = c.M.IsVoided;
        page.Box(Left, y, ContentW, h, voided ? Neutral : AccentTint);
        page.Text(c.Bold, 7.5, Left + 12, y + 17, voided ? "AMOUNT (VOIDED)" : "AMOUNT PAID", voided ? Muted : Accent);
        var amountColour = voided ? Muted : Ink;
        page.Text(c.Bold, 18, Left + 12, y + 39, c.M.AmountText, amountColour);
        if (voided && !string.IsNullOrEmpty(c.M.AmountText))
        {
            var w = c.Bold.Measure(c.M.AmountText, 18);
            page.Line(Left + 10, y + 33, Left + 14 + w, y + 33, Danger, 1.2);
        }

        return y + h + 6;
    }

    private static (PdfPage Page, double Y) GarmentTable(PdfPage page, Ctx c, double top, IReadOnlyList<PaymentReceiptLine> garments)
    {
        var y = TableHeader(page, c, top + 14);
        foreach (var g in garments)
        {
            var nameWidth = QtyRight - Left - 34;
            var lines = WrapWords(c.Regular, 9.5, g.Garment, nameWidth);
            var height = 5 + lines.Count * 12;
            if (y + height > FooterTop - 8 && y > 80)
            {
                page = c.NewPage();
                y = TableHeader(page, c, ContinuationHeader(page, c) + 8);
            }

            var baseline = y + 13;
            for (var n = 0; n < lines.Count; n++)
            {
                page.Text(c.Regular, 9.5, Left, baseline + n * 12, lines[n], Ink);
            }

            page.TextRight(c.Regular, 9.5, QtyRight, baseline, g.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture), Ink);
            page.TextRight(c.Regular, 9.5, PriceRight, baseline, g.UnitPriceText, Muted);
            page.TextRight(c.Regular, 9.5, TotalRight, baseline, g.LineTotalText, Ink);
            y += height;
            page.Line(Left, y, Right, y, RuleLight, 0.5);
        }

        return (page, y);
    }

    private static double TableHeader(PdfPage page, Ctx c, double top)
    {
        page.Text(c.Bold, 7.5, Left, top + 8, "GARMENT", Faint);
        page.TextRight(c.Bold, 7.5, QtyRight, top + 8, "QTY", Faint);
        page.TextRight(c.Bold, 7.5, PriceRight, top + 8, "PRICE", Faint);
        page.TextRight(c.Bold, 7.5, TotalRight, top + 8, "TOTAL", Faint);
        var y = top + 14;
        page.Line(Left, y, Right, y, Rule);
        return y;
    }

    private static double Totals(PdfPage page, Ctx c, double top)
    {
        var labelX = Left + ContentW * 0.45;
        var y = top + 20;
        page.Text(c.Regular, 9.5, labelX, y, "Order total", Muted);
        page.TextRight(c.Regular, 9.5, Right, y, c.M.OrderTotalText, Ink);
        y += 16;
        page.Text(c.Regular, 9.5, labelX, y, "Paid so far", Muted);
        page.TextRight(c.Regular, 9.5, Right, y, c.M.PaidSoFarText, Ink);
        y += 9;
        page.Line(labelX, y, Right, y, Rule);
        y += 18;

        var (label, value) = SplitBalance(c.M.BalanceLine);
        var settled = value is "Paid in full";
        if (label.Length == 0)
        {
            page.TextRight(c.Bold, 10, Right, y, Fit(c.Bold, 10, value, Right - labelX), Ink);
            return y + 6;
        }

        page.Text(c.Bold, 11.5, labelX, y, label, Ink);
        page.TextRight(c.Bold, 11.5, Right, y, Fit(c.Bold, 11.5, value, Right - labelX - 60), settled ? Accent : Ink);
        return y + 6;
    }

    private static (string Label, string Value) SplitBalance(string line)
    {
        const string prefix = "Balance: ";
        if (line.StartsWith(prefix, StringComparison.Ordinal))
        {
            return ("Balance", line[prefix.Length..]);
        }

        if (line.StartsWith("Order cancelled", StringComparison.Ordinal))
        {
            return (string.Empty, line);
        }

        return ("Balance", line);
    }

    private static void Footers(Ctx c)
    {
        var pages = c.Doc.Pages;
        for (var i = 0; i < pages.Count; i++)
        {
            var p = pages[i];
            p.Line(Left, FooterTop, Right, FooterTop, Rule);
            p.Text(c.Regular, 8.5, Left, FooterTop + 14, Fit(c.Regular, 8.5, $"Thank you — {c.M.BusinessName.Trim()}", ContentW), Muted);
            p.Text(c.Regular, 7, Left, FooterTop + 28, "HelmutCode Solutions", Faint);
            p.TextRight(c.Regular, 7, Right, FooterTop + 28, "https://helmutcode.com", Faint);
            if (pages.Count > 1)
            {
                p.Text(c.Regular, 7.5, Left, FooterTop + 40, $"Page {i + 1} of {pages.Count}", Faint);
            }
        }
    }

    /// <summary>Words stay whole. A single word wider than the cell is shortened.</summary>
    private static List<string> WrapWords(PdfFontUse font, double size, string text, double maxWidth)
    {
        var words = (text ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [string.Empty];
        }

        var lines = new List<string>();
        var current = string.Empty;
        foreach (var word in words)
        {
            var piece = font.Measure(word, size) <= maxWidth ? word : Fit(font, size, word, maxWidth);
            if (current.Length == 0)
            {
                current = piece;
                continue;
            }

            var candidate = current + " " + piece;
            if (font.Measure(candidate, size) <= maxWidth)
            {
                current = candidate;
            }
            else
            {
                lines.Add(current);
                current = piece;
            }
        }

        lines.Add(current);
        return lines;
    }

    /// <summary>Shortens text with "…" so it fits the width.</summary>
    internal static string Fit(PdfFontUse font, double size, string text, double maxWidth)
    {
        text = (text ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ').Trim();
        if (font.Measure(text, size) <= maxWidth)
        {
            return text;
        }

        var runes = text.EnumerateRunes().ToList();
        while (runes.Count > 1)
        {
            runes.RemoveAt(runes.Count - 1);
            var candidate = string.Concat(runes.Select(r => r.ToString())).TrimEnd() + "…";
            if (font.Measure(candidate, size) <= maxWidth)
            {
                return candidate;
            }
        }

        return "…";
    }

    private sealed class Ctx(PdfDocumentWriter doc, PdfFontUse regular, PdfFontUse bold, PaymentReceiptShareModel m)
    {
        public PdfDocumentWriter Doc { get; } = doc;
        public PdfFontUse Regular { get; } = regular;
        public PdfFontUse Bold { get; } = bold;
        public PaymentReceiptShareModel M { get; } = m;

        public PdfPage NewPage() => Doc.AddPage();
    }
}
