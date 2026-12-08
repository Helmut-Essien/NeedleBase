using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Expenses;
using NeedleBase.Application.Orders;
using NeedleBase.Application.Payments;
using NeedleBase.Application.Reports;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Staff;

/// <summary>
/// Team overview copy and the Who can do what table. Every Yes/No comes from the same role rules the app uses,
/// so the table cannot drift from invite, payments, orders or reports.
/// </summary>
public static class StaffTeamRules
{
    public const string ViewNow = "now";
    public const string ViewFinished = "finished";
    public const string ViewPermissions = "permissions";

    public const string ForbiddenMessage = "Only the owner or a manager can see the team overview.";
    public const string EmptyNow = "It's just you for now. Invite staff from the Staff page.";
    public const string Subtitle = "Who is working on what, and what has been finished.";
    public const string UnassignedName = "Unassigned";
    public const string FormerLabel = "(no longer on the team)";

    /// <summary>Accra days from today through today+7 count as "due this week" (same window as the dashboard).</summary>
    public const int DueThisWeekDays = 7;

    public static bool TryView(string? view, out string normalized)
    {
        if (string.IsNullOrWhiteSpace(view))
        {
            normalized = ViewNow;
            return true;
        }

        normalized = view.Trim().ToLowerInvariant() switch
        {
            "now" => ViewNow,
            "finished" => ViewFinished,
            "permissions" => ViewPermissions,
            _ => string.Empty
        };
        return normalized.Length > 0;
    }

    /// <summary>Card line under the name. Omits "Next due" when there is no due date.</summary>
    public static string CardLine(StaffNowPersonDto row)
    {
        var next = row.NextDue is { } d
            ? $" · Next due {d.ToString("dd MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB"))}"
            : string.Empty;
        return $"{row.ActiveOrders} active orders · {row.Pieces} pieces · {row.Overdue} overdue{next}";
    }

    /// <summary>Permissions table: Owner / Manager / Tailor columns from the live Can* rules.</summary>
    public static StaffPermissionsDto Permissions() => new(
    [
        Row("See the team overview", StaffRoles.CanView),
        Row("Invite people and change roles", StaffRoles.CanManage),
        Row("See and record payments", PaymentRules.CanManage),
        Row("Create and edit orders", OrderEditor.CanEdit),
        Row("See expenses", ExpenseRules.CanManage),
        Row("See reports", ReportRules.CanView),
        Row("See the activity log", r => r is BusinessRole.Owner or BusinessRole.Manager),
        Row("Attach a licence key", r => r == BusinessRole.Owner),
        Row("Update progress on assigned work", _ => true),
    ]);

    private static StaffPermissionRowDto Row(string action, Func<string, bool> rule) =>
        new(action, rule(BusinessRole.Owner), rule(BusinessRole.Manager), rule(BusinessRole.Tailor));
}
