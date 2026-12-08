using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Staff;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Staff;

/// <summary>
/// Team overview (S2): Right now and Who can do what. Finished is the Workshop note until S3.
/// Owner/Manager only; a Tailor sees the forbidden sentence. A read-only shop can still view.
/// </summary>
public class OverviewModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public OverviewModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? View { get; set; }

    public string ActiveView { get; private set; } = StaffTeamRules.ViewNow;

    public bool IsNow => ActiveView == StaffTeamRules.ViewNow;
    public bool IsFinished => ActiveView == StaffTeamRules.ViewFinished;
    public bool IsPermissions => ActiveView == StaffTeamRules.ViewPermissions;

    /// <summary>Finished needs office tools; Starter sees the Workshop note (S3 builds the table).</summary>
    public bool NeedsUpgrade { get; private set; }

    public StaffNowOverviewDto? Now { get; private set; }

    public StaffPermissionsDto? Permissions { get; private set; }

    public string AssignedFilter(StaffNowPersonDto row) =>
        string.IsNullOrEmpty(row.UserId) ? OrderListQuery.UnassignedAssignee : row.UserId;

    public string CardLine(StaffNowPersonDto row) => StaffTeamRules.CardLine(row);

    public string NextDueText(StaffNowPersonDto row) =>
        row.NextDue is { } d
            ? d.ToString("dd MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB"))
            : "—";

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeeStaff())
        {
            PageError = StaffTeamRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        if (!StaffTeamRules.TryView(View, out var view))
        {
            return RedirectToPage(new { view = StaffTeamRules.ViewNow });
        }

        ActiveView = view;

        if (IsFinished)
        {
            var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
            if (status?.CanOfficeTools != true)
            {
                NeedsUpgrade = true;
                Loaded = true;
                return Page();
            }

            // S3 builds Finished; Workshop+ still gets a short empty note until then.
            NeedsUpgrade = false;
            Loaded = true;
            return Page();
        }

        if (IsPermissions)
        {
            var result = await _api.GetStaffPermissionsAsync(cancellationToken);
            if (!result.IsSuccess)
            {
                return Fail(result) ?? Page();
            }

            Permissions = result.Value;
            Loaded = true;
            return Page();
        }

        var now = await _api.GetStaffOverviewNowAsync(cancellationToken);
        if (!now.IsSuccess)
        {
            return Fail(now) ?? Page();
        }

        Now = now.Value;
        Loaded = true;
        return Page();
    }
}
