using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Staff;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Staff;

/// <summary>
/// Team overview (S2–S4): Right now + workload balance, Finished + CSV, Who can do what.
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
    [BindProperty(SupportsGet = true)] public string? Preset { get; set; }
    [BindProperty(SupportsGet = true)] public string? From { get; set; }
    [BindProperty(SupportsGet = true)] public string? To { get; set; }

    public string ActiveView { get; private set; } = StaffTeamRules.ViewNow;

    public bool IsNow => ActiveView == StaffTeamRules.ViewNow;
    public bool IsFinished => ActiveView == StaffTeamRules.ViewFinished;
    public bool IsPermissions => ActiveView == StaffTeamRules.ViewPermissions;

    /// <summary>Finished needs office tools; Starter sees the Workshop note.</summary>
    public bool NeedsUpgrade { get; private set; }

    /// <summary>Workload bars on Right now (Workshop+). Starter sees Right now without this block.</summary>
    public bool ShowBalance { get; private set; }

    public StaffNowOverviewDto? Now { get; private set; }

    public StaffPermissionsDto? Permissions { get; private set; }

    public StaffFinishedOverviewDto? Finished { get; private set; }

    public string FinishedPreset { get; private set; } = StaffTeamRules.PresetThisMonth;

    public string? FinishedFrom { get; private set; }

    public string? FinishedTo { get; private set; }

    public string? RangeError { get; private set; }

    public string AssignedFilter(StaffNowPersonDto row) =>
        string.IsNullOrEmpty(row.UserId) ? OrderListQuery.UnassignedAssignee : row.UserId;

    public string CardLine(StaffNowPersonDto row) => StaffTeamRules.CardLine(row);

    public string NextDueText(StaffNowPersonDto row) =>
        row.NextDue is { } d
            ? d.ToString("dd MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB"))
            : "—";

    public int BalanceBarPercent(StaffNowPersonDto row) =>
        Now is { } now ? StaffTeamRules.BarPercent(row.Pieces, now.People) : 0;

    public string AveragePiecesNote() =>
        Now is { } now ? StaffTeamRules.AveragePiecesNote(now.AveragePieces) : string.Empty;

    public string PersonLabel(StaffFinishedPersonDto row) => StaffTeamRules.PersonLabel(row);

    /// <summary>Named without an On* prefix so Razor Pages does not treat it as a handler.</summary>
    public string FinishedOnTime(StaffFinishedPersonDto row) => StaffTeamRules.OnTimeDisplay(row);

    public string FinishedAverageDays(StaffFinishedPersonDto row) => StaffTeamRules.AverageDaysDisplay(row);

    public string? FiguresNote => Finished?.FiguresStartDate is { } start
        ? StaffTeamRules.FiguresStartNote(start)
        : null;

    public string? PeriodLabel => Finished is { } f
        ? StaffTeamRules.PeriodLabel(f.From, f.To)
        : null;

    public string CsvUrl()
    {
        var parts = new List<string> { "handler=Csv", "view=" + StaffTeamRules.ViewFinished };
        if (!string.IsNullOrEmpty(FinishedFrom))
        {
            parts.Add("from=" + FinishedFrom);
        }

        if (!string.IsNullOrEmpty(FinishedTo))
        {
            parts.Add("to=" + FinishedTo);
        }

        if (!string.IsNullOrEmpty(FinishedPreset) && FinishedPreset != StaffTeamRules.PresetThisMonth)
        {
            parts.Add("preset=" + FinishedPreset);
        }

        return "/Staff/Overview?" + string.Join("&", parts);
    }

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
            return await LoadFinishedAsync(cancellationToken);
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
        if (Now is { JustYou: false, People.Count: > 0 })
        {
            var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
            ShowBalance = status?.CanOfficeTools == true;
        }

        Loaded = true;
        return Page();
    }

    /// <summary>CSV of the Finished table. Tailor refused; Starter redirected to the Workshop note.</summary>
    public async Task<IActionResult> OnGetCsvAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeeStaff())
        {
            return Forbid();
        }

        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        if (status is not { CanOfficeTools: true })
        {
            return RedirectToPage(new { view = StaffTeamRules.ViewFinished });
        }

        if (!TryResolveFinishedDates(out var from, out var to, out var preset))
        {
            return RedirectToPage(new { view = StaffTeamRules.ViewFinished });
        }

        FinishedPreset = preset;
        FinishedFrom = FilterDates.Format(from);
        FinishedTo = FilterDates.Format(to);
        var path = $"api/staff/overview/finished.csv?from={FinishedFrom}&to={FinishedTo}";
        var result = await _api.DownloadDocumentAsync(path, "needlebase-staff-finished.csv", cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return RedirectToPage(new { view = StaffTeamRules.ViewFinished, preset = FinishedPreset, from = FinishedFrom, to = FinishedTo });
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    private async Task<IActionResult> LoadFinishedAsync(CancellationToken cancellationToken)
    {
        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        if (status?.CanOfficeTools != true)
        {
            NeedsUpgrade = true;
            Loaded = true;
            return Page();
        }

        if (!TryResolveFinishedDates(out var from, out var to, out var preset))
        {
            RangeError = StaffTeamRules.RangeInvalidMessage;
            FinishedPreset = string.IsNullOrWhiteSpace(Preset) ? StaffTeamRules.PresetCustom : Preset.Trim().ToLowerInvariant();
            FinishedFrom = From;
            FinishedTo = To;
            Loaded = true;
            return Page();
        }

        FinishedPreset = preset;
        FinishedFrom = FilterDates.Format(from);
        FinishedTo = FilterDates.Format(to);

        var result = await _api.GetStaffOverviewFinishedAsync(from, to, cancellationToken);
        if (!result.IsSuccess)
        {
            return Fail(result) ?? Page();
        }

        Finished = result.Value;
        Loaded = true;
        return Page();
    }

    private bool TryResolveFinishedDates(out DateOnly from, out DateOnly to, out string preset)
    {
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        return StaffTeamRules.TryResolveFinishedPeriod(
            Preset,
            FilterDates.TryParse(From),
            FilterDates.TryParse(To),
            today,
            out preset,
            out from,
            out to);
    }
}
