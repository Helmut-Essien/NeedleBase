using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Customers;
using NeedleBase.Application.WhatsApp;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>
/// Regulars and not seen lately (C3). Owner/Manager and office tools.
/// A tailor gets the forbidden sentence. Starter gets the Workshop note. A read-only shop can still view and download.
/// </summary>
public class InsightsModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public InsightsModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true)] public int? Days { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    /// <summary>The shop's plan doesn't include office tools (Starter, trial, unknown plan).</summary>
    public bool NeedsUpgrade { get; private set; }

    public bool IsRegulars { get; private set; } = true;

    public int SelectedDays { get; private set; } = CustomerInsightRules.DefaultDays;

    public PaginatedResponse<CustomerInsightRowDto>? Result { get; private set; }

    public IReadOnlyList<int> DayChoices => CustomerInsightRules.DayChoices;

    public string EmptyText => IsRegulars
        ? CustomerInsightRules.EmptyRegulars
        : CustomerInsightRules.EmptyLapsed(SelectedDays);

    public string? ShowingText => Result is { TotalCount: > 0, Data.Count: > 0 } r
        ? $"Showing {(r.Page - 1) * r.PageSize + 1}–{(r.Page - 1) * r.PageSize + r.Data.Count} of {r.TotalCount}"
        : null;

    public IReadOnlyDictionary<string, string?> FilterValues() => FilterQuery.Of(
        ("kind", IsRegulars ? null : CustomerInsightRules.Lapsed),
        ("days", !IsRegulars && SelectedDays != CustomerInsightRules.DefaultDays ? SelectedDays.ToString() : null));

    public string PageUrl() => FilterQuery.Path("/Customers/Insights", FilterValues());

    public PagerModel? Pager => Result is null
        ? null
        : new PagerModel("/Customers/Insights", Result.Page, Result.TotalPages, Result.TotalCount, FilterValues());

    /// <summary>WhatsApp "We miss you" only when they have agreed and the number can be a WhatsApp number.</summary>
    public string? WhatsAppHref(CustomerInsightRowDto row)
    {
        if (!row.WhatsAppAgreed)
        {
            return null;
        }

        var text = CustomerInsightRules.MissYou(PersonName.FirstName(row.Name), User.BusinessName());
        return WhatsAppLinks.Url(row.Phone, text);
    }

    public string CsvUrl()
    {
        var parts = new List<string> { "handler=Csv", "kind=" + (IsRegulars ? CustomerInsightRules.Regulars : CustomerInsightRules.Lapsed) };
        if (!IsRegulars)
        {
            parts.Add("days=" + SelectedDays.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return "/Customers/Insights?" + string.Join("&", parts);
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            PageError = CustomerInsightRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        if (status?.CanOfficeTools != true)
        {
            NeedsUpgrade = true;
            return Page();
        }

        Prepare();
        var result = await _api.CustomerInsightsAsync(
            IsRegulars ? CustomerInsightRules.Regulars : CustomerInsightRules.Lapsed,
            IsRegulars ? null : SelectedDays,
            Math.Max(1, PageNumber),
            PaginationDefaults.DefaultPageSize,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return Fail(result) ?? Page();
        }

        Result = result.Value;
        Loaded = true;
        return Page();
    }

    /// <summary>CSV of the current list. A tailor is refused. Starter goes back to the page, which shows the Workshop note.</summary>
    public async Task<IActionResult> OnGetCsvAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            return Forbid();
        }

        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        Prepare();
        if (status is not { CanOfficeTools: true })
        {
            return Redirect(PageUrl());
        }

        var result = await _api.DownloadDocumentAsync(CsvApiPath(), FallbackFileName(), cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Redirect(PageUrl());
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    private void Prepare()
    {
        IsRegulars = !CustomerInsightRules.TryKind(Kind, out var kind) || kind == CustomerInsightRules.Regulars;
        SelectedDays = !IsRegulars && CustomerInsightRules.TryDays(Days, out var days)
            ? days
            : CustomerInsightRules.DefaultDays;
    }

    private string CsvApiPath()
    {
        var kind = IsRegulars ? CustomerInsightRules.Regulars : CustomerInsightRules.Lapsed;
        var path = "api/customers/insights.csv?kind=" + kind;
        return IsRegulars
            ? path
            : path + "&days=" + SelectedDays.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private string FallbackFileName() =>
        "needlebase-" + CustomerInsightRules.FileSlug(IsRegulars ? CustomerInsightRules.Regulars : CustomerInsightRules.Lapsed) + ".csv";
}
