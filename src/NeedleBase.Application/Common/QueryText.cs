using NeedleBase.Domain.Common;

namespace NeedleBase.Application.Common;

/// <summary>Trim and length-cap values from query strings and forms (web-plan D2).</summary>
public static class QueryText
{
    /// <summary>Null when blank after trim; otherwise trimmed text cut to <paramref name="maxLength"/> (never splits an emoji).</summary>
    public static string? Normalize(string? text, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        var cut = TextCut.Max(t, maxLength);
        return string.IsNullOrEmpty(cut) ? null : cut;
    }
}
