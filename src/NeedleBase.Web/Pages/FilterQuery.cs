using System.Text;
using NeedleBase.Application.Common;

namespace NeedleBase.Web.Pages;

/// <summary>
/// Query-string helpers for filter forms and the shared <see cref="PagerModel"/> (web-plan D2).
/// Page number uses <c>p</c> because Razor Pages reserves <c>page</c>.
/// </summary>
public static class FilterQuery
{
    public const string PageKey = "p";

    /// <summary>Drops blank values so links stay short and shareable.</summary>
    public static IReadOnlyDictionary<string, string?> Of(params (string Key, string? Value)[] pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        var map = new Dictionary<string, string?>(pairs.Length, StringComparer.Ordinal);
        foreach (var (key, value) in pairs)
        {
            if (string.IsNullOrWhiteSpace(key) || string.Equals(key, PageKey, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var trimmed = QueryText.Normalize(value, 500);
            if (trimmed is not null)
            {
                map[key] = trimmed;
            }
        }

        return map;
    }

    /// <summary><c>/Orders?status=Ready&amp;p=2</c> — omits blank filters; always sets <c>p</c> when page is set.</summary>
    public static string Path(string path, IReadOnlyDictionary<string, string?> query, int? page = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(query);
        var sb = new StringBuilder(path);
        var first = true;
        foreach (var (key, value) in query)
        {
            if (string.IsNullOrWhiteSpace(value) || string.Equals(key, PageKey, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            sb.Append(first ? '?' : '&');
            first = false;
            sb.Append(Uri.EscapeDataString(key)).Append('=').Append(Uri.EscapeDataString(value));
        }

        if (page is { } p)
        {
            sb.Append(first ? '?' : '&').Append(PageKey).Append('=').Append(Math.Max(1, p));
        }

        return sb.ToString();
    }
}
