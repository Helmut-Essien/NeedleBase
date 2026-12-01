using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Owed;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Owed;

/// <summary>
/// Who owes me (web-owes OW2). Owner/Manager. List + filters on every paid plan; Statement/CSV/Print need
/// <c>OfficeTools</c> (Starter sees the Workshop upsell). Reminders and Record payment ship in later chunks.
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
        Loaded = true;
        return Page();
    }
}
