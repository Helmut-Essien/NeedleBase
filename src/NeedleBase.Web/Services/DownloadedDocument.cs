using NeedleBase.Application.Documents;

namespace NeedleBase.Web.Services;

/// <summary>A CSV or PDF the Api built, ready for a page handler to return with <c>File(Bytes, ContentType, FileName)</c>.</summary>
/// <param name="Truncated">The Api stopped at its row cap; show <see cref="DocumentFiles.Truncated"/> on the page.</param>
public sealed record DownloadedDocument(byte[] Bytes, string FileName, string ContentType, bool Truncated)
{
    /// <summary>Only CSV and PDF are passed through; anything else is sent as a plain download.</summary>
    public static string SafeContentType(string? contentType)
    {
        var media = contentType?.Split(';')[0].Trim().ToLowerInvariant();
        return media switch
        {
            "text/csv" => DocumentFiles.CsvContentType,
            "application/pdf" => DocumentFiles.PdfContentType,
            "application/zip" => DocumentFiles.ZipContentType,
            _ => "application/octet-stream",
        };
    }

    /// <summary>A relative <c>api/...</c> path (never an absolute URL, never "..", including percent-encoded).</summary>
    public static bool IsSafeApiPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !PathPortionIsSafe(path))
        {
            return false;
        }

        // Reject encoding tricks (api/%2e%2e/admin, api/%252e%252e/admin) that become ".." after unescape.
        // ".." inside the query (a search for "a..b") is a filter value, not a path, so it stays allowed.
        var decoded = path;
        for (var i = 0; i < 4; i++)
        {
            string next;
            try
            {
                next = Uri.UnescapeDataString(decoded);
            }
            catch (UriFormatException)
            {
                return false;
            }

            if (string.Equals(next, decoded, StringComparison.Ordinal))
            {
                break;
            }

            decoded = next;
            if (!PathPortionIsSafe(decoded))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The part before <c>?</c> must be a relative <c>api/...</c> path with no traversal.</summary>
    private static bool PathPortionIsSafe(string value)
    {
        var query = value.IndexOf('?', StringComparison.Ordinal);
        var pathOnly = query >= 0 ? value[..query] : value;
        return pathOnly.StartsWith("api/", StringComparison.Ordinal)
            && !pathOnly.Contains('\\')
            && !pathOnly.Contains("://", StringComparison.Ordinal)
            && !pathOnly.Contains("..", StringComparison.Ordinal);
    }
}
