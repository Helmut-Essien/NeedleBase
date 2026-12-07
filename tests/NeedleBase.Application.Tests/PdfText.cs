using System.Text;
using System.Text.RegularExpressions;

namespace NeedleBase.TestSupport;

/// <summary>
/// Reads the text back out of a NeedleBase receipt PDF (Identity-H glyph strings decoded through each font's
/// ToUnicode map), one line per text run, in drawing order. Only for our own uncompressed content streams.
/// </summary>
internal static class PdfText
{
    public static string Extract(byte[] pdf)
    {
        var s = Encoding.Latin1.GetString(pdf);
        var maps = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (Match f in Regex.Matches(s, @"/(F\d+) (\d+) 0 R"))
        {
            var name = f.Groups[1].Value;
            if (maps.ContainsKey(name))
            {
                continue;
            }

            var type0 = Obj(s, int.Parse(f.Groups[2].Value));
            var cmapObj = int.Parse(Regex.Match(type0, @"/ToUnicode (\d+) 0 R").Groups[1].Value);
            var cmap = Obj(s, cmapObj);
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var body = cmap[cmap.IndexOf("beginbfchar", StringComparison.Ordinal)..];
            foreach (Match e in Regex.Matches(body, @"<([0-9A-F]{4})> <([0-9A-F]+)>"))
            {
                var hex = e.Groups[2].Value;
                var chars = Enumerable.Range(0, hex.Length / 4).Select(i => (char)Convert.ToInt32(hex.Substring(i * 4, 4), 16));
                map[e.Groups[1].Value] = new string(chars.ToArray());
            }

            maps[name] = map;
        }

        var sb = new StringBuilder();
        foreach (Match t in Regex.Matches(s, @"BT /(F\d+) [\d.]+ Tf [^<]*<([0-9A-F]*)> Tj ET"))
        {
            var map = maps[t.Groups[1].Value];
            var hex = t.Groups[2].Value;
            for (var i = 0; i < hex.Length; i += 4)
            {
                sb.Append(map.TryGetValue(hex.Substring(i, 4), out var ch) ? ch : "\uFFFD");
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }

    public static int PageCount(byte[] pdf) =>
        Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type /Page /Parent").Count;

    private static string Obj(string s, int n) =>
        Regex.Match(s, $@"(?<![0-9]){n} 0 obj\n(.*?)\nendobj", RegexOptions.Singleline).Groups[1].Value;
}
