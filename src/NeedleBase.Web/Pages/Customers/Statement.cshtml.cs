using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Owed;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>
/// Customer statement (web-owes OW4). Owner/Manager; the Api decides the plan (Starter → Workshop upsell).
/// Screen and print share one layout; the PDF download is OW5.
/// </summary>
public class StatementModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public StatementModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string Id { get; set; } = string.Empty;

    /// <summary>Start of the period (Accra day, yyyy-MM-dd); blank = all time.</summary>
    [BindProperty(SupportsGet = true)] public string? From { get; set; }

    /// <summary>End of the period (Accra day, yyyy-MM-dd); blank = up to today.</summary>
    [BindProperty(SupportsGet = true)] public string? To { get; set; }

    public CustomerStatementDto? Statement { get; private set; }

    /// <summary>The shop's plan doesn't include office tools (Starter, trial, unknown plan).</summary>
    public bool NeedsUpgrade { get; private set; }

    public DateOnly Today { get; } = BusinessTime.Today(DateTimeOffset.UtcNow);

    /// <summary>"Printed 2 Dec 2026" (Accra).</summary>
    public string PrintedDisplay => Today.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GH"));

    public string PeriodUrl(DateOnly? from, DateOnly? to)
    {
        var parts = new List<string>();
        if (from is { } f)
        {
            parts.Add("from=" + f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        if (to is { } t)
        {
            parts.Add("to=" + t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        return $"/Customers/Statement/{Uri.EscapeDataString(Id)}" + (parts.Count == 0 ? string.Empty : "?" + string.Join("&", parts));
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            PageError = OwedRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        var from = ParseDay(From);
        var to = ParseDay(To);
        if ((!string.IsNullOrWhiteSpace(From) && from is null) || (!string.IsNullOrWhiteSpace(To) && to is null))
        {
            PageError = "Check the dates.";
            CanRetry = false;
            return Page();
        }

        if (from is { } f && to is { } t && f > t)
        {
            PageError = "The start date can't be after the end date.";
            CanRetry = false;
            return Page();
        }

        var result = await _api.GetCustomerStatementAsync(Id, from, to, cancellationToken);
        if (!result.IsSuccess)
        {
            if (result.Code == OfficeToolsRules.NotAllowedCode)
            {
                NeedsUpgrade = true;
                return Page();
            }

            return Fail(result) ?? Page();
        }

        Statement = result.Value;
        Loaded = true;
        return Page();
    }

    private static DateOnly? ParseDay(string? value) =>
        DateOnly.TryParseExact(value?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;
}
