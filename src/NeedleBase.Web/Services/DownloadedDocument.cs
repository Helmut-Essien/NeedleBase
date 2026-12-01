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
            _ => "application/octet-stream",
        };
    }

    /// <summary>A relative <c>api/...</c> path (never an absolute URL, never "..", including percent-encoded).</summary>
    public static bool IsSafeApiPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !path.StartsWith("api/", StringComparison.Ordinal)
            || path.Contains('\\')
            || path.Contains("://", StringComparison.Ordinal)
            || path.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        // Reject encoding tricks (api/%2e%2e/admin, api/%252e%252e/admin) that become ".." after unescape.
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
        }

        return !decoded.Contains("..", StringComparison.Ordinal)
            && !decoded.Contains("://", StringComparison.Ordinal)
            && !decoded.Contains('\\')
            && decoded.StartsWith("api/", StringComparison.Ordinal);
    }
}
