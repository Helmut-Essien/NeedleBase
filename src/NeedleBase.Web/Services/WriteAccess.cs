using System.Security.Claims;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Licensing;

namespace NeedleBase.Web.Services;

/// <summary>
/// Read-only gate for write forms (web-plan WC1): when the shop's plan has ended, forms hide and show one plain
/// message instead. The Api refuses the writes too (<c>SubscriptionWriteGuard</c>); this only shapes the page.
/// Fetch the status with <c>ExpenseWeb.StatusAsync</c> (cached per shop, shared with the banner).
/// </summary>
public static class WriteAccess
{
    /// <summary>Null when the shop may add or change records; otherwise the message to show for this role.</summary>
    public static string? BlockedMessage(SubscriptionStatusDto? status, ClaimsPrincipal user) =>
        status?.IsReadOnly == true ? LicenseErrors.ReadOnlyMessageFor(user.Role()) : null;

    /// <summary>True when write forms may be shown (status unknown counts as writable; the Api decides).</summary>
    public static bool CanWrite(SubscriptionStatusDto? status) => status?.IsReadOnly != true;
}
