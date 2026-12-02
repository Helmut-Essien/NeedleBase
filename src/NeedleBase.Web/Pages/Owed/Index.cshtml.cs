using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Owed;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Owed;

/// <summary>
/// Who owes me (web-owes OW2 + OW3 reminders). Owner/Manager. List + filters on every paid plan; Statement/CSV/Print need
/// <c>OfficeTools</c> (Starter sees the Workshop upsell). Reminders are drafts the owner sends herself (WhatsApp
/// link, her own email app, or copied text); Record payment ships with the web create forms (WC4).
/// </summary>
public class IndexModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public IndexModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? Age { get; set; }
    [BindProperty(SupportsGet = true)] public string? MinAmount { get; set; }
    [BindProperty(SupportsGet = true)] public string? Customer { get; set; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    [BindProperty(SupportsGet = true)] public bool CollectedOnly { get; set; }
    [BindProperty(SupportsGet = true)] public string? Sort { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    public OwedListResponse? Result { get; private set; }
    public bool CanOfficeTools { get; private set; }

    /// <summary>"Record payment" row actions hide on a read-only shop (WC4; the Record page gates the same way).</summary>
    public bool CanRecordPayments { get; private set; } = true;
    public bool Filtered { get; private set; }
    public decimal? MinAmountValue { get; private set; }

    public string EmptyText => Filtered
        ? "No customers match these filters."
        : "No one owes you money right now.";

    public PagerModel? Pager => Result is null
        ? null
        : new PagerModel("/Money/Owed", Result.Items.Page, Result.Items.TotalPages, Result.Items.TotalCount, FilterValues());

    public IReadOnlyDictionary<string, string?> FilterValues(
        string? age = null,
        string? status = null,
        string? sort = null,
        bool? collectedOnly = null) => FilterQuery.Of(
        ("age", age ?? Age),
        ("minAmount", MinAmountValue?.ToString(CultureInfo.InvariantCulture)),
        ("customer", Customer),
        ("status", status ?? (Status is null or "any" ? null : Status)),
        ("collectedOnly", (collectedOnly ?? CollectedOnly) ? "true" : null),
        ("sort", sort ?? (Sort is null or "oldest" ? null : Sort)));

    public string FilterUrl(
        string? age = null,
        string? status = null,
        string? sort = null,
        bool? collectedOnly = null) =>
        FilterQuery.Path("/Money/Owed", FilterValues(age, status, sort, collectedOnly));

    public string ClearFiltersUrl => "/Money/Owed";

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            PageError = OwedRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        NormalizeFilters();

        var owedTask = _api.GetOwedAsync(new OwedQuery
        {
            Age = Age,
            MinAmount = MinAmountValue,
            Customer = Customer,
            Status = Status ?? OwedRules.StatusAny,
            CollectedOnly = CollectedOnly,
            Sort = Sort ?? OwedRules.SortOldest,
            Page = Math.Max(1, PageNumber),
            PageSize = PaginationDefaults.DefaultPageSize
        }, cancellationToken);
        var subTask = _api.GetSubscriptionAsync(cancellationToken);
        await Task.WhenAll(owedTask, subTask);

        var owed = await owedTask;
        if (!owed.IsSuccess)
        {
            return Fail(owed) ?? Page();
        }

        Result = owed.Value;
        CanOfficeTools = (await subTask) is { IsSuccess: true, Value: SubscriptionStatusDto sub } && sub.CanOfficeTools;
        CanRecordPayments = (await subTask) is not { IsSuccess: true, Value: SubscriptionStatusDto ro } || !ro.IsReadOnly;
        Loaded = true;
        return Page();
    }

    /// <summary>
    /// Records that a reminder draft was opened (site.js beacon on the WhatsApp/email/copy clicks; the link
    /// itself still opens, so a failed log never blocks the reminder). 204 either way once the role checks out.
    /// </summary>
    public async Task<IActionResult> OnPostReminderAsync(string? customerId, string? channel, CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(customerId) || OwedReminder.NormalizeChannel(channel) is not { } normalized)
        {
            return BadRequest();
        }

        try
        {
            await _api.RecordOwedReminderAsync(customerId.Trim(), normalized, cancellationToken);
        }
        catch (Exception)
        {
            // Best effort: the reminder draft already opened in WhatsApp or the mail app.
        }

        return new StatusCodeResult(StatusCodes.Status204NoContent);
    }

    /// <summary>CSV download link carrying the current filters (OW5).</summary>
    public string CsvUrl()
    {
        var query = string.Join("&", FilterValues()
            .Where(kv => kv.Value is not null)
            .Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value!)}"));
        return "/Money/Owed?handler=Csv" + (query.Length == 0 ? string.Empty : "&" + query);
    }

    /// <summary>Downloads the who-owes-me CSV (OW5) through the Api and streams the bytes back.</summary>
    public async Task<IActionResult> OnGetCsvAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            return Forbid();
        }

        NormalizeFilters();
        var query = string.Join("&", FilterValues()
            .Where(kv => kv.Value is not null)
            .Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value!)}"));
        var apiPath = "api/money/owed.csv" + (query.Length == 0 ? string.Empty : "?" + query);
        var result = await _api.DownloadDocumentAsync(apiPath, "needlebase-money-owed.csv", cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            // Back to the list, which renders the upsell or error state for the same gates.
            return Redirect(FilterUrl());
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    private void NormalizeFilters()
    {
        Age = OwedAge.IsValid(Age) ? Age : null;
        // Blank / "any" / "oldest" stay null so Filtered and the query string stay clean.
        Status = !string.IsNullOrWhiteSpace(Status)
            && OwedRules.IsValidStatusFilter(Status)
            && !string.Equals(Status, OwedRules.StatusAny, StringComparison.OrdinalIgnoreCase)
            ? OwedRules.NormalizeStatusFilter(Status)
            : null;
        Sort = !string.IsNullOrWhiteSpace(Sort)
            && OwedRules.IsValidSort(Sort)
            && !string.Equals(Sort, OwedRules.SortOldest, StringComparison.OrdinalIgnoreCase)
            ? OwedRules.NormalizeSort(Sort)
            : null;
        Customer = QueryText.Normalize(Customer, 100);

        if (!string.IsNullOrWhiteSpace(MinAmount)
            && decimal.TryParse(MinAmount.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var min)
            && min >= 0)
        {
            MinAmountValue = decimal.Round(min, 2, MidpointRounding.AwayFromZero);
        }
        else
        {
            MinAmount = null;
            MinAmountValue = null;
        }

        Filtered = Age is not null || MinAmountValue is not null || Customer is not null || Status is not null
            || CollectedOnly || Sort is not null;
    }
}
