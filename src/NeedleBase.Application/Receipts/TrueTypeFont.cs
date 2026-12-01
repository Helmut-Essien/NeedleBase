using System.Buffers.Binary;

namespace NeedleBase.Application.Receipts;

/// <summary>
/// Just enough of a TrueType font for the receipt PDF: the character → glyph map (cmap format 4),
/// advance widths and the metrics a PDF font descriptor needs. The whole (already subset) file is embedded.
/// </summary>
internal sealed class TrueTypeFont
{
    private readonly Dictionary<int, ushort> _glyphs = new();
    private readonly ushort[] _advances;

    public byte[] Data { get; }
    public string PostScriptName { get; }
    public int UnitsPerEm { get; }
    public short Ascent { get; }
    public short Descent { get; }
    public short CapHeight { get; }
    public (short XMin, short YMin, short XMax, short YMax) BBox { get; }
    public ushort FallbackGlyph { get; }

    private TrueTypeFont(byte[] data, string postScriptName)
    {
        Data = data;
        PostScriptName = postScriptName;
        var tables = ReadTables(data);

        var head = tables["head"];
        UnitsPerEm = U16(data, head + 18);
        BBox = (S16(data, head + 36), S16(data, head + 38), S16(data, head + 40), S16(data, head + 42));

        var hhea = tables["hhea"];
        Ascent = S16(data, hhea + 4);
        Descent = S16(data, hhea + 6);
        int hMetrics = U16(data, hhea + 34);

        int numGlyphs = U16(data, tables["maxp"] + 4);
        var hmtx = tables["hmtx"];
        _advances = new ushort[numGlyphs];
        for (var g = 0; g < numGlyphs; g++)
        {
            _advances[g] = g < hMetrics ? U16(data, hmtx + g * 4) : _advances[hMetrics - 1];
        }

        CapHeight = (short)(UnitsPerEm * 0.714);
        if (tables.TryGetValue("OS/2", out var os2) && U16(data, os2) >= 2)
        {
            CapHeight = S16(data, os2 + 88);
        }

        ReadCmap(data, tables["cmap"]);
        FallbackGlyph = _glyphs.TryGetValue('?', out var q) ? q : (ushort)0;
    }

    public static TrueTypeFont Load(string resourceFile, string postScriptName)
    {
        var asm = typeof(TrueTypeFont).Assembly;
        using var stream = asm.GetManifestResourceStream($"NeedleBase.Receipts.Fonts.{resourceFile}")
            ?? throw new InvalidOperationException($"Receipt font {resourceFile} is missing from {asm.GetName().Name}.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return new TrueTypeFont(ms.ToArray(), postScriptName);
    }

    public bool Has(int codePoint) => _glyphs.ContainsKey(codePoint);

    public ushort Glyph(int codePoint) => _glyphs.TryGetValue(codePoint, out var g) ? g : FallbackGlyph;

    /// <summary>Advance width in PDF text space units (1/1000 of the font size).</summary>
    public int Width(ushort glyph) => (int)Math.Round(_advances[Math.Min(glyph, (ushort)(_advances.Length - 1))] * 1000.0 / UnitsPerEm);

    public double Measure(string text, double size)
    {
        double total = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            total += Width(Glyph(rune.Value));
        }

        return total * size / 1000.0;
    }

    private void ReadCmap(byte[] d, int cmap)
    {
        int count = U16(d, cmap + 2);
        var sub = -1;
        for (var i = 0; i < count; i++)
        {
            var rec = cmap + 4 + i * 8;
            int platform = U16(d, rec), encoding = U16(d, rec + 2);
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(rec + 4));
            if (platform == 3 && encoding == 1 && U16(d, cmap + offset) == 4)
            {
                sub = cmap + offset;
                break;
            }

            if (platform == 0 && U16(d, cmap + offset) == 4)
            {
                sub = cmap + offset;
            }
        }

        if (sub < 0)
        {
            throw new InvalidOperationException("Receipt font has no Unicode (format 4) cmap.");
        }

        int segCount = U16(d, sub + 6) / 2;
        var ends = sub + 14;
        var starts = ends + segCount * 2 + 2;
        var deltas = starts + segCount * 2;
        var ranges = deltas + segCount * 2;
        for (var s = 0; s < segCount; s++)
        {
            int end = U16(d, ends + s * 2), start = U16(d, starts + s * 2);
            var delta = S16(d, deltas + s * 2);
            int rangeOffset = U16(d, ranges + s * 2);
            if (start == 0xFFFF)
            {
                continue;
            }

            for (var c = start; c <= end; c++)
            {
                int glyph;
                if (rangeOffset == 0)
                {
                    glyph = (c + delta) & 0xFFFF;
                }
                else
                {
                    var at = ranges + s * 2 + rangeOffset + (c - start) * 2;
                    glyph = U16(d, at);
                    if (glyph != 0)
                    {
                        glyph = (glyph + delta) & 0xFFFF;
                    }
                }

                if (glyph != 0)
                {
                    _glyphs[c] = (ushort)glyph;
                }
            }
        }
    }

    private static Dictionary<string, int> ReadTables(byte[] d)
    {
        int numTables = U16(d, 4);
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < numTables; i++)
        {
            var rec = 12 + i * 16;
            var tag = System.Text.Encoding.ASCII.GetString(d, rec, 4);
            map[tag] = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(rec + 8));
        }

        return map;
    }

    private static ushort U16(byte[] d, int at) => BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(at));

    private static short S16(byte[] d, int at) => BinaryPrimitives.ReadInt16BigEndian(d.AsSpan(at));
}
