namespace NeedleBase.Application.Contracts.Auth;

/// <summary>One "Your name" field → first name + surname for the account (first word, then the rest).</summary>
public static class PersonName
{
    public static (string FirstName, string Surname) Split(string? fullName)
    {
        var parts = (fullName ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => (string.Empty, string.Empty),
            1 => (parts[0], string.Empty),
            _ => (parts[0], string.Join(' ', parts.Skip(1)))
        };
    }

    /// <summary>
    /// First name for a friendly greeting ("Hello Akosua"), shared by WhatsApp messages and customer emails.
    /// Null when there is no name. Capped at 40 characters.
    /// </summary>
    public static string? FirstName(string? fullName)
    {
        var first = Split(fullName).FirstName;
        return first.Length == 0 ? null : NeedleBase.Domain.Common.TextCut.Max(first, 40);
    }
}
