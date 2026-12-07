using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Production;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Production;

/// <summary>
/// Who is busy over the next 7 days (web-production P4). Owner and Manager, Workshop office tools.
/// A day with more than <see cref="ProductionRules.ComfortPieces"/> pieces is marked Busy.
/// </summary>
public class WorkloadModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public WorkloadModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? From { get; set; }

    public bool NeedsUpgrade { get; private set; }
    public ProductionWorkloadDto? Workload { get; private set; }
    public string FromText { get; private set; } = string.Empty;
    public string Previous { get; private set; } = string.Empty;
    public string Next { get; private set; } = string.Empty;
    public string TodayText { get; private set; } = string.Empty;
    public bool NothingDue { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            PageError = ProductionRules.WorkloadForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        TodayText = Text(today);
        var from = DateOnly.TryParseExact(From, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : today;
        FromText = Text(from);
        Previous = Text(from.AddDays(-7));
        Next = Text(from.AddDays(7));

        var result = await _api.GetProductionWorkloadAsync(FromText, ProductionRules.DefaultWorkloadDays, cancellationToken);
        if (!result.IsSuccess)
        {
            if (result.Code == OfficeToolsRules.NotAllowedCode)
            {
                NeedsUpgrade = true;
                return Page();
            }

            return Fail(result) ?? Page();
        }

        Workload = result.Value;
        NothingDue = Workload is null
            || Workload.Rows.All(r => r.OverdueOrders == 0 && r.Cells.All(c => c.Orders == 0 && c.Pieces == 0));
        Loaded = true;
        return Page();
    }

    public async Task<IActionResult> OnGetSheetsAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            return RedirectToPage();
        }

        var from = string.IsNullOrWhiteSpace(From) ? Text(BusinessTime.Today(DateTimeOffset.UtcNow)) : From.Trim();
        if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
        {
            return RedirectToPage();
        }

        var to = Text(start.AddDays(ProductionRules.DefaultWorkloadDays - 1));
        var result = await _api.DownloadDocumentAsync(
            $"api/production/job-sheets.pdf?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}",
            "job-sheets.pdf",
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            var empty = result.Code == OrderErrorMessages.OrderNotFound;
            return RedirectToPage(new { from, sheets = empty ? "none" : null });
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    [BindProperty(SupportsGet = true)] public string? Sheets { get; set; }

    public static string DayHeading(DateOnly day) => day.ToString("ddd d MMM", CultureInfo.GetCultureInfo("en-GH"));

    public static string Assigned(string? userId) => string.IsNullOrEmpty(userId) ? "unassigned" : userId;

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
