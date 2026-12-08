using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Customers;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>
/// Customers list (C2): search, sort, and the visit / orders / owes columns from <c>GET api/customers</c>.
/// A tailor does not get the owes filter, the owes column or the spend sort. Spend sort needs office tools.
/// </summary>
public class IndexModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public IndexModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public string? Sort { get; set; }
    [BindProperty(SupportsGet = true)] public bool Owes { get; set; }
    [BindProperty(SupportsGet = true)] public bool ActiveOrder { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    public PaginatedResponse<CustomerListItemDto>? Result { get; private set; }

    /// <summary>False while the shop is read-only (no New customer button; the Api refuses writes too).</summary>
    public bool CanCreate { get; private set; }

    /// <summary>Owner/Manager when the shop can write. Import beside New customer; not office tools.</summary>
    public bool CanImport { get; private set; }

    /// <summary>Owner/Manager. The owes column, the owes filter and the amount-owed sort.</summary>
    public bool CanOwes { get; private set; }

    /// <summary>Owner/Manager on Workshop or Production. Amount spent is a sort only then.</summary>
    public bool CanSpendSort { get; private set; }

    /// <summary>Owner/Manager on Workshop or Production. The Regulars link beside the title. A tailor does not get it.</summary>
    public bool CanInsights { get; private set; }

    /// <summary>Sort sent to the Api. Null means name (the default, omitted from the query).</summary>
    public string? ApiSort { get; private set; }

    public bool MoreFilters => (CanOwes && Owes) || ActiveOrder;

    public IReadOnlyList<(string Value, string Label)> SortOptions
    {
        get
        {
            var options = new List<(string, string)> { (CustomerListRules.Name, "Name"), (CustomerListRules.LastVisit, "Last visit") };
            if (CanOwes)
            {
                options.Add((CustomerListRules.Owes, "Amount owed"));
            }

            if (CanSpendSort)
            {
                options.Add((CustomerListRules.Spend, "Amount spent"));
            }

            return options;
        }
    }

    public string SelectedSort => ApiSort ?? CustomerListRules.Name;

    public IReadOnlyDictionary<string, string?> FilterValues() => FilterQuery.Of(
        ("search", Search),
        ("sort", ApiSort),
        ("owes", CanOwes && Owes ? "true" : null),
        ("activeOrder", ActiveOrder ? "true" : null));

    public string FilterUrl() => FilterQuery.Path("/Customers", FilterValues());

    public PagerModel? Pager => Result is null ? null : new PagerModel("/Customers", Result.Page, Result.TotalPages, Result.TotalCount, FilterValues());

    public bool Filtered => FilterValues().Count > 0;

    /// <summary>Search, or the owes / active-order filters. A sort on its own is not a search.</summary>
    public bool Narrowed => !string.IsNullOrWhiteSpace(Search) || (CanOwes && Owes) || ActiveOrder;

    public string EmptyText => !Narrowed
        ? "No customers yet."
        : string.IsNullOrWhiteSpace(Search)
            ? "No customers match these filters."
            : "No customers match. Try part of the name or the phone number.";

    public string? ShowingText => Result is { TotalCount: > 0, Data.Count: > 0 } r
        ? $"Showing {(r.Page - 1) * r.PageSize + 1}–{(r.Page - 1) * r.PageSize + r.Data.Count} of {r.TotalCount}"
        : null;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        Search = QueryText.Normalize(Search, 100);
        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        CanCreate = WriteAccess.CanWrite(status);
        CanOwes = User.CanSeePayments();
        CanImport = CanOwes && CanCreate;
        CanSpendSort = CanOwes && status?.CanOfficeTools == true;
        CanInsights = CanSpendSort;

        if (!CustomerListRules.TryNormalize(Sort, out var sort))
        {
            sort = CustomerListRules.Name;
        }

        if (sort == CustomerListRules.Spend && !CanSpendSort)
        {
            sort = CustomerListRules.Name;
        }

        if (sort == CustomerListRules.Owes && !CanOwes)
        {
            sort = CustomerListRules.Name;
        }

        if (!CanOwes)
        {
            Owes = false;
        }

        ApiSort = sort == CustomerListRules.Name ? null : sort;
        var result = await _api.ListCustomersAsync(
            Search,
            Math.Max(1, PageNumber),
            PaginationDefaults.DefaultPageSize,
            cancellationToken,
            ApiSort,
            Owes,
            ActiveOrder);
        if (!result.IsSuccess)
        {
            return Fail(result) ?? Page();
        }

        Result = result.Value;
        Loaded = true;
        return Page();
    }
}
