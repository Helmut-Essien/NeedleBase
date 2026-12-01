using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace NeedleBase.Application.Receipts;

/// <summary>
/// Tiny PDF 1.4 writer for the receipt: pages of text, filled boxes and lines with embedded TrueType fonts
/// (Type0 / Identity-H, so any glyph in the font prints, including the cedi sign). Text stays searchable and
/// copyable through a ToUnicode map. No external libraries, so it runs on the phone and the server alike.
/// </summary>
internal sealed class PdfDocumentWriter
{
    private readonly List<PdfFontUse> _fonts = new();
    private readonly List<PdfPage> _pages = new();

    public PdfDocumentWriter(double width, double height)
    {
        Width = width;
        Height = height;
    }

    public double Width { get; }
    public double Height { get; }
    public IReadOnlyList<PdfPage> Pages => _pages;

    public PdfFontUse AddFont(TrueTypeFont font)
    {
        var use = new PdfFontUse(font, $"F{_fonts.Count + 1}");
        _fonts.Add(use);
        return use;
    }

    public PdfPage AddPage()
    {
        var page = new PdfPage(Height);
        _pages.Add(page);
        return page;
    }

    public byte[] Build()
    {
        // Object numbers: 1 catalog, 2 pages, then 5 per font, then 2 per page (page + contents).
        var objects = new List<byte[]>();
        var fontObjStart = 3;
        var pageObjStart = fontObjStart + _fonts.Count * 5;

        objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));
        var kids = string.Join(' ', Enumerable.Range(0, _pages.Count).Select(i => $"{pageObjStart + i * 2} 0 R"));
        objects.Add(Ascii($"<< /Type /Pages /Kids [{kids}] /Count {_pages.Count} >>"));

        var fontRefs = new StringBuilder();
        for (var i = 0; i < _fonts.Count; i++)
        {
            var f = _fonts[i];
            var n = fontObjStart + i * 5;
            fontRefs.Append('/').Append(f.Name).Append(' ').Append(n).Append(" 0 R ");
            var baseFont = "NBRCPT+" + f.Font.PostScriptName;
            objects.Add(Ascii(
                $"<< /Type /Font /Subtype /Type0 /BaseFont /{baseFont} /Encoding /Identity-H " +
                $"/DescendantFonts [{n + 1} 0 R] /ToUnicode {n + 4} 0 R >>"));
            objects.Add(Ascii(
                $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{baseFont} " +
                "/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> " +
                $"/FontDescriptor {n + 2} 0 R /CIDToGIDMap /Identity /DW 600 /W [{f.WidthsArray()}] >>"));
            var bb = f.Font.BBox;
            objects.Add(Ascii(
                $"<< /Type /FontDescriptor /FontName /{baseFont} /Flags 32 " +
                $"/FontBBox [{Scale(f.Font, bb.XMin)} {Scale(f.Font, bb.YMin)} {Scale(f.Font, bb.XMax)} {Scale(f.Font, bb.YMax)}] " +
                $"/ItalicAngle 0 /Ascent {Scale(f.Font, f.Font.Ascent)} /Descent {Scale(f.Font, f.Font.Descent)} " +
                $"/CapHeight {Scale(f.Font, f.Font.CapHeight)} /StemV 80 /FontFile2 {n + 3} 0 R >>"));
            var compressed = Deflate(f.Font.Data);
            objects.Add(Stream($"/Length {compressed.Length} /Length1 {f.Font.Data.Length} /Filter /FlateDecode", compressed));
            var cmap = Ascii(f.ToUnicodeCMap());
            objects.Add(Stream($"/Length {cmap.Length}", cmap));
        }

        for (var i = 0; i < _pages.Count; i++)
        {
            var n = pageObjStart + i * 2;
            objects.Add(Ascii(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(Width)} {Num(Height)}] " +
                $"/Resources << /Font << {fontRefs}>> >> /Contents {n + 1} 0 R >>"));
            var content = Ascii(_pages[i].Content);
            objects.Add(Stream($"/Length {content.Length}", content));
        }

        using var ms = new MemoryStream();
        Write(ms, Ascii("%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n"));
        var offsets = new long[objects.Count + 1];
        for (var i = 0; i < objects.Count; i++)
        {
            offsets[i + 1] = ms.Position;
            Write(ms, Ascii($"{i + 1} 0 obj\n"));
            Write(ms, objects[i]);
            Write(ms, Ascii("\nendobj\n"));
        }

        var xref = ms.Position;
        var sb = new StringBuilder();
        sb.Append("xref\n0 ").Append(objects.Count + 1).Append('\n');
        sb.Append("0000000000 65535 f \n");
        for (var i = 1; i <= objects.Count; i++)
        {
            sb.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        sb.Append("trailer\n<< /Size ").Append(objects.Count + 1).Append(" /Root 1 0 R >>\nstartxref\n")
            .Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        Write(ms, Ascii(sb.ToString()));
        return ms.ToArray();
    }

    internal static string Num(double v) =>
        Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);

    private static int Scale(TrueTypeFont font, int v) => (int)Math.Round(v * 1000.0 / font.UnitsPerEm);

    private static byte[] Ascii(string s) => Encoding.Latin1.GetBytes(s);

    private static byte[] Stream(string dict, byte[] data)
    {
        var head = Ascii($"<< {dict} >>\nstream\n");
        var tail = Ascii("\nendstream");
        var all = new byte[head.Length + data.Length + tail.Length];
        head.CopyTo(all, 0);
        data.CopyTo(all, head.Length);
        tail.CopyTo(all, head.Length + data.Length);
        return all;
    }

    private static byte[] Deflate(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            z.Write(data, 0, data.Length);
        }

        return ms.ToArray();
    }

    private static void Write(Stream s, byte[] b) => s.Write(b, 0, b.Length);
}

/// <summary>A font as used in one document: tracks which glyphs were drawn (for widths and ToUnicode).</summary>
internal sealed class PdfFontUse
{
    private readonly SortedDictionary<ushort, int> _used = new();

    public PdfFontUse(TrueTypeFont font, string name)
    {
        Font = font;
        Name = name;
    }

    public TrueTypeFont Font { get; }
    public string Name { get; }

    public double Measure(string text, double size) => Font.Measure(text, size);

    /// <summary>Hex glyph string for Tj; records each glyph's character.</summary>
    public string Encode(string text)
    {
        var sb = new StringBuilder(text.Length * 4 + 2);
        sb.Append('<');
        foreach (var rune in text.EnumerateRunes())
        {
            var cp = rune.Value;
            if (!Font.Has(cp))
            {
                cp = '?';
            }

            var g = Font.Glyph(cp);
            _used.TryAdd(g, cp);
            sb.Append(g.ToString("X4", CultureInfo.InvariantCulture));
        }

        return sb.Append('>').ToString();
    }

    public string WidthsArray()
    {
        var sb = new StringBuilder();
        foreach (var g in _used.Keys)
        {
            sb.Append(g).Append(" [").Append(Font.Width(g)).Append("] ");
        }

        return sb.ToString().TrimEnd();
    }

    public string ToUnicodeCMap()
    {
        var sb = new StringBuilder();
        sb.Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n");
        sb.Append("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n");
        sb.Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n");
        sb.Append("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        var entries = _used.ToList();
        for (var i = 0; i < entries.Count; i += 100)
        {
            var chunk = entries.Skip(i).Take(100).ToList();
            sb.Append(chunk.Count).Append(" beginbfchar\n");
            foreach (var (g, cp) in chunk)
            {
                var utf16 = char.ConvertFromUtf32(cp);
                sb.Append('<').Append(g.ToString("X4", CultureInfo.InvariantCulture)).Append("> <");
                foreach (var ch in utf16)
                {
                    sb.Append(((int)ch).ToString("X4", CultureInfo.InvariantCulture));
                }

                sb.Append(">\n");
            }

            sb.Append("endbfchar\n");
        }

        sb.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return sb.ToString();
    }
}

/// <summary>One page's drawing commands. Coordinates are from the top-left in points (y grows downwards).</summary>
internal sealed class PdfPage
{
    private readonly StringBuilder _content = new();
    private readonly double _height;

    public PdfPage(double height) => _height = height;

    public string Content => _content.ToString();

    public void Text(PdfFontUse font, double size, double x, double baselineFromTop, string text, PdfColour colour)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        _content.Append("BT /").Append(font.Name).Append(' ').Append(PdfDocumentWriter.Num(size)).Append(" Tf ")
            .Append(colour.Fill).Append(' ')
            .Append(PdfDocumentWriter.Num(x)).Append(' ').Append(PdfDocumentWriter.Num(_height - baselineFromTop)).Append(" Td ")
            .Append(font.Encode(text)).Append(" Tj ET\n");
    }

    public void TextRight(PdfFontUse font, double size, double rightX, double baselineFromTop, string text, PdfColour colour) =>
        Text(font, size, rightX - font.Measure(text, size), baselineFromTop, text, colour);

    public void Box(double x, double top, double width, double height, PdfColour fill, PdfColour? stroke = null, double lineWidth = 0.75)
    {
        _content.Append("q ").Append(fill.Fill).Append(' ');
        if (stroke is { } s)
        {
            _content.Append(s.Stroke).Append(' ').Append(PdfDocumentWriter.Num(lineWidth)).Append(" w ");
        }

        _content.Append(PdfDocumentWriter.Num(x)).Append(' ').Append(PdfDocumentWriter.Num(_height - top - height)).Append(' ')
            .Append(PdfDocumentWriter.Num(width)).Append(' ').Append(PdfDocumentWriter.Num(height))
            .Append(stroke is null ? " re f Q\n" : " re B Q\n");
    }

    public void Line(double x1, double y1, double x2, double y2, PdfColour colour, double lineWidth = 0.75)
    {
        _content.Append("q ").Append(colour.Stroke).Append(' ').Append(PdfDocumentWriter.Num(lineWidth)).Append(" w ")
            .Append(PdfDocumentWriter.Num(x1)).Append(' ').Append(PdfDocumentWriter.Num(_height - y1)).Append(" m ")
            .Append(PdfDocumentWriter.Num(x2)).Append(' ').Append(PdfDocumentWriter.Num(_height - y2)).Append(" l S Q\n");
    }
}

internal readonly record struct PdfColour(byte R, byte G, byte B)
{
    public static PdfColour Hex(string hex) => new(
        Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16), Convert.ToByte(hex.Substring(5, 2), 16));

    private string Rgb => $"{PdfDocumentWriter.Num(R / 255.0)} {PdfDocumentWriter.Num(G / 255.0)} {PdfDocumentWriter.Num(B / 255.0)}";

    public string Fill => Rgb + " rg";
    public string Stroke => Rgb + " RG";
}
