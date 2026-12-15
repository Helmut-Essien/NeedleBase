using System.Security.Cryptography;
using System.Text;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Production;

/// <summary>Shop display (web-production P6): token hashing, caps, role and copy.</summary>
public static class ShopDisplayRules
{
    public const int BoardRowCap = 40;
    public const int TokenBytes = 32;

    public const string ForbiddenCode = "SHOP_DISPLAY_FORBIDDEN";
    public const string LimitCode = "SHOP_DISPLAY_LIMIT";
    public const string NotFoundCode = "SHOP_DISPLAY_NOT_FOUND";
    public const string SwitchedOffCode = "SHOP_DISPLAY_OFF";

    public const string ForbiddenMessage = "Only the owner or a manager can manage the shop display.";
    public const string LimitMessage = "You already have 5 display links. Switch one off to make another.";
    public const string NotFoundMessage = "We couldn't find that display link.";
    public const string SwitchedOffMessage = "This display has been switched off.";
    public const string EmptyBoardMessage = "Nothing due today.";
    public const string SectionEmpty = "None.";
    public const string OneTimeTitle = "Copy this link now — it is only shown once.";
    public const string OneTimeHint = "Open it on the TV or shop computer. You can switch it off later from this page.";
    public const string SetupWarning =
        "Show the production board on a shop computer or TV. Anyone who can see the screen will see order numbers, first names and due dates — no money or phone numbers.";
    public const string EmptySettings =
        "No shop display yet. Create a link to show Due today, Overdue and Ready to collect on a TV.";
    public const string CreateButton = "Create display link";
    public const string UrlPathPrefix = "/Production/Display?token=";

    public static bool CanManage(string? role) =>
        role is BusinessRole.Owner or BusinessRole.Manager;

    public static string HashToken(string plaintext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plaintext.Trim())));
    }

    public static string NewPlaintextToken()
    {
        Span<byte> bytes = stackalloc byte[TokenBytes];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string UrlPath(string plaintextToken) => UrlPathPrefix + Uri.EscapeDataString(plaintextToken);

    public static string RevokeConfirm(string name) =>
        $"Switch off \"{name}\"? The TV will stop updating.";

    public static string AndMore(int remaining) => remaining <= 0 ? "" : $"and {remaining} more";

    public static string NormalizeName(string? name)
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? DisplayToken.DefaultName : name.Trim();
        return trimmed.Length <= DisplayToken.NameMax ? trimmed : trimmed[..DisplayToken.NameMax];
    }
}
