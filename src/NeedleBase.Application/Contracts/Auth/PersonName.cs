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
}
