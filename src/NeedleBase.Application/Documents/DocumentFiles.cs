using System.Globalization;
using System.Text;

namespace NeedleBase.Application.Documents;

/// <summary>File names, content types and audit wording for downloaded documents (CSV and PDF).</summary>
public static class DocumentFiles
{
    public const string CsvContentType = "text/csv; charset=utf-8";
    public const string PdfContentType = "application/pdf";
    public const string ZipContentType = "application/zip";

    /// <summary>Response header set to "true" when a CSV hit its row cap, so the web page can say the file is not complete.</summary>
    public const string TruncatedHeader = "X-NeedleBase-Truncated";

    /// <summary>Shown when a CSV or PDF stopped at its row cap.</summary>
    public const string TruncatedMessage = "This file shows the first {0} rows only. Narrow the filters to get the rest.";

    /// <summary><c>needlebase-{what}-{yyyy-MM-dd}.{extension}</c>, e.g. <c>needlebase-money-owed-2026-12-01.csv</c>.</summary>
    public static string FileName(string what, DateOnly date, string extension)
    {
        var ext = Slug(extension, 8);
        if (ext.Length == 0)
        {
            throw new ArgumentException("A file extension is needed.", nameof(extension));
        }

        var slug = Slug(what, 60);
        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return slug.Length == 0 ? $"needlebase-{day}.{ext}" : $"needlebase-{slug}-{day}.{ext}";
    }

    public static string Truncated(int rows) =>
        string.Format(CultureInfo.GetCultureInfo("en-GH"), TruncatedMessage, rows.ToString("N0", CultureInfo.GetCultureInfo("en-GH")));

    /// <summary>Lower-case ASCII letters, digits and single hyphens (accents dropped: "Ɛfua's Kaba" → "efuas-kaba").</summary>
    internal static string Slug(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var normalised = text
            .Replace('ɛ', 'e').Replace('Ɛ', 'e').Replace('ɔ', 'o').Replace('Ɔ', 'o')
            .Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalised.Length);
        var pendingHyphen = false;
        foreach (var ch in normalised)
        {
            var c = char.ToLowerInvariant(ch);
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (pendingHyphen && sb.Length > 0)
                {
                    sb.Append('-');
                }

                pendingHyphen = false;
                sb.Append(c);
            }
            else if (c is ' ' or '-' or '_' or '.' or '/' or '\\')
            {
                pendingHyphen = true;
            }
        }

        var result = sb.ToString();
        return result.Length <= maxLength ? result : result[..maxLength].TrimEnd('-');
    }
}
