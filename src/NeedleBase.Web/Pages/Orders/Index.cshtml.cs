using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Orders;

/// <summary>
/// Orders table (web-plan O2): server-side search (ref, name, phone keys), status (multi), due/created
/// ranges, assignee, total range, balance/overdue flags and sorts — all in the query string (O1 API).
/// Bad filter values are dropped, never sent: the Api would refuse them with a 400 nobody can fix here.
/// </summary>
public class IndexModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public IndexModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? Search { get; set; }

    /// <summary>Ticked statuses (repeated <c>status</c> values; a comma-joined value is split too).</summary>
    [BindProperty(SupportsGet = true)] public List<string> Status { get; set; } = [];

    [BindProperty(SupportsGet = true)] public string? DueFrom { get; set; }
    [BindProperty(SupportsGet = true)] public string? DueTo { get; set; }
    [BindProperty(SupportsGet = true)] public string? CreatedFrom { get; set; }
    [BindProperty(SupportsGet = true)] public string? CreatedTo { get; set; }
    [BindProperty(SupportsGet = true)] public string? MinTotal { get; set; }
    [BindProperty(SupportsGet = true)] public string? MaxTotal { get; set; }
    [BindProperty(SupportsGet = true)] public bool HasBalance { get; set; }
    [BindProperty(SupportsGet = true, Name = "overdue")] public bool OverdueOnly { get; set; }
    [BindProperty(SupportsGet = true)] public string? Sort { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    /// <summary>"me" = only orders assigned to me (the board's "See all" keeps its filter), or a staff user id.</summary>
    [BindProperty(SupportsGet = true)] public string? Assigned { get; set; }

    public bool MineOnly => Assigned == "me";

    /// <summary>The requested page is past the last one (e.g. an old link after orders were removed).</summary>
    public bool PastEnd => Result is { Data.Count: 0, TotalCount: > 0 };

    public PaginatedResponse<OrderListItemDto>? Result { get; private set; }
    public IReadOnlyList<StaffNameDto> Staff { get; private set; } = [];

    /// <summary>False while the shop is read-only (no New order button; the Api refuses writes too).</summary>
    public bool CanCreate { get; private set; }

    /// <summary>Print layout for this list is an <c>OfficeTools</c> extra (Workshop+); without it the button shows the upsell.</summary>
    public bool CanPrint { get; private set; }

    /// <summary>The balance filter is money: only Owner/Manager see it (the Api ignores it for Tailors anyway).</summary>
    public bool ShowBalanceFilter => User.CanSeePayments();

    public static IReadOnlyList<(string Value, string Label)> StatusOptions { get; } =
        new[] { (OrderListSort.OpenFilter, "Active (not collected or cancelled)") }
            .Concat(OrderStatus.All.Select(s => (s, OrderStatus.DisplayName(s)))).ToList();

    public static IReadOnlyList<(string Value, string Label)> SortOptions { get; } =
    [
        (string.Empty, "Newest first"),
        (OrderListSort.Due, "Due date"),
        (OrderListSort.Oldest, "Oldest first"),
        (OrderListSort.Customer, "Customer name"),
        (OrderListSort.Total, "Highest total")
    ];

    /// <summary>Composed API status: one value, a comma list, or <c>open</c>; null = any status.</summary>
    public string? ApiStatus { get; private set; }

    public string? ApiSort { get; private set; }
    public decimal? MinTotalValue { get; private set; }
    public decimal? MaxTotalValue { get; private set; }

    public PagerModel? Pager => Result is null ? null : new PagerModel("/Orders", Result.Page, Result.TotalPages, Result.TotalCount, FilterValues());

    public IReadOnlyDictionary<string, string?> FilterValues() => FilterQuery.Of(
        ("search", Search),
        ("status", ApiStatus),
        ("assigned", Assigned),
        ("dueFrom", DueFrom),
        ("dueTo", DueTo),
        ("createdFrom", CreatedFrom),
        ("createdTo", CreatedTo),
        ("minTotal", MinTotal),
        ("maxTotal", MaxTotal),
        ("hasBalance", HasBalance ? "true" : null),
        ("overdue", OverdueOnly ? "true" : null),
        ("sort", ApiSort));

    public string FilterUrl() => FilterQuery.Path("/Orders", FilterValues());

    public bool Filtered => FilterValues().Count > 0;

    /// <summary>"Showing 1–50 of 213 orders" over the rows on this page; null when the page is empty.</summary>
    public string? ShowingText => Result is { TotalCount: > 0, Data.Count: > 0 } r
        ? $"Showing {(r.Page - 1) * r.PageSize + 1}–{(r.Page - 1) * r.PageSize + r.Data.Count} of {r.TotalCount} orders"
        : null;

    public string SortLabel => SortOptions.FirstOrDefault(o => o.Value == (ApiSort ?? string.Empty)).Label ?? "Newest first";

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        var staffResult = await _api.GetStaffNamesAsync(cancellationToken);
        Staff = staffResult.IsSuccess ? staffResult.Value! : [];

        NormalizeFilters();

        var ordersTask = _api.ListOrdersAsync(
            new OrderQuery(
                Math.Max(1, PageNumber), PaginationDefaults.DefaultPageSize, Search, ApiStatus, ApiSort, Assigned,
                DueFrom, DueTo, CreatedFrom, CreatedTo, MinTotalValue, MaxTotalValue, HasBalance, OverdueOnly),
            cancellationToken);
        var statusTask = ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        await Task.WhenAll(ordersTask, statusTask);

        var result = await ordersTask;
        if (!result.IsSuccess)
        {
            return Fail(result) ?? Page();
        }

        Result = result.Value;
        var status = await statusTask;
        CanCreate = WriteAccess.CanWrite(status);
        CanPrint = status?.CanOfficeTools ?? false;
        Loaded = true;
        return Page();
    }

    private void NormalizeFilters()
    {
        Search = QueryText.Normalize(Search, 100);

        var tokens = Status
            .SelectMany(s => s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(NormalizeStatusToken)
            .Where(t => t is not null)
            .Select(t => t!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        // "Active" only means something on its own; with real statuses ticked it adds nothing.
        if (tokens.Count > 1)
        {
            tokens.Remove(OrderListSort.OpenFilter);
        }

        Status = tokens;
        ApiStatus = tokens.Count == 0 ? null : string.Join(",", tokens);

        ApiSort = SortOptions.Any(o => o.Value.Length > 0 && string.Equals(o.Value, Sort?.Trim(), StringComparison.OrdinalIgnoreCase))
            ? Sort!.Trim().ToLowerInvariant()
            : null;
        Sort = ApiSort;

        DueFrom = NormalizeDate(DueFrom);
        DueTo = NormalizeDate(DueTo);
        if (DueFrom is not null && DueTo is not null
            && string.CompareOrdinal(DueFrom, DueTo) > 0)
        {
            DueFrom = DueTo = null;
        }

        CreatedFrom = NormalizeDate(CreatedFrom);
        CreatedTo = NormalizeDate(CreatedTo);
        if (CreatedFrom is not null && CreatedTo is not null
            && string.CompareOrdinal(CreatedFrom, CreatedTo) > 0)
        {
            CreatedFrom = CreatedTo = null;
        }

        MinTotalValue = ParseAmount(MinTotal);
        MaxTotalValue = ParseAmount(MaxTotal);
        if (MinTotalValue is { } low && MaxTotalValue is { } high && low > high)
        {
            MinTotalValue = MaxTotalValue = null;
        }

        MinTotal = MinTotalValue?.ToString(CultureInfo.InvariantCulture);
        MaxTotal = MaxTotalValue?.ToString(CultureInfo.InvariantCulture);

        Assigned = string.Equals(Assigned?.Trim(), "me", StringComparison.OrdinalIgnoreCase)
            ? "me"
            : Staff.FirstOrDefault(s => string.Equals(s.UserId, Assigned?.Trim(), StringComparison.Ordinal))?.UserId;

        if (!ShowBalanceFilter)
        {
            HasBalance = false;
        }
    }

    private static string? NormalizeStatusToken(string token)
    {
        if (string.Equals(token, OrderListSort.OpenFilter, StringComparison.OrdinalIgnoreCase))
        {
            return OrderListSort.OpenFilter;
        }

        return OrderStatus.All.FirstOrDefault(s => string.Equals(s, token, StringComparison.OrdinalIgnoreCase));
    }

    private static string? NormalizeDate(string? value)
    {
        var day = FilterDates.TryParse(value);
        return day is null ? null : FilterDates.Format(day.Value);
    }

    private static decimal? ParseAmount(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            && amount >= 0
            ? decimal.Round(amount, 2, MidpointRounding.AwayFromZero)
            : null;
    }

    /// <summary>Kept for existing tests; prefer <see cref="QueryText.Normalize"/>.</summary>
    internal static string? Normalize(string? text, int max) => QueryText.Normalize(text, max);
}
