using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Orders;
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
    private SubscriptionStatusDto? _subscription;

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
    [BindProperty(SupportsGet = true)] public string? FittingFrom { get; set; }
    [BindProperty(SupportsGet = true)] public string? FittingTo { get; set; }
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

    /// <summary>Bulk status and assign (web-plan O3): Owner/Manager, Workshop office tools, and the shop can still make changes.</summary>
    public bool CanBulk { get; private set; }

    [TempData] public string? Flash { get; set; }

    public string? FlashMessage { get; private set; }

    /// <summary>Ticked order ids (the bulk form). Not read from the query string.</summary>
    [BindProperty] public List<string> Ids { get; set; } = [];

    [BindProperty] public string? BulkStatus { get; set; }

    [BindProperty] public string? BulkAssignee { get; set; }

    [BindProperty] public bool ConfirmBulk { get; set; }

    /// <summary><c>status</c> or <c>assign</c> while the confirm step is showing.</summary>
    public string? ConfirmKind { get; private set; }

    public string? ConfirmMessage { get; private set; }

    public string? BulkError { get; private set; }

    /// <summary>The balance filter is money: only Owner/Manager see it (the Api ignores it for Tailors anyway).</summary>
    public bool ShowBalanceFilter => User.CanSeePayments();

    /// <summary>Dates, totals, status and the balance ticks. More filters starts open when one of them is set.</summary>
    public bool MoreFilters =>
        Status.Count > 0
        || DueFrom is not null || DueTo is not null
        || CreatedFrom is not null || CreatedTo is not null
        || FittingFrom is not null || FittingTo is not null
        || MinTotal is not null || MaxTotal is not null
        || HasBalance || OverdueOnly;

    public string AssigneeLabel(string? userId) =>
        string.IsNullOrEmpty(userId)
            ? "No one"
            : Staff.FirstOrDefault(s => s.UserId == userId)?.Name ?? "Former team member";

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
        ("fittingFrom", FittingFrom),
        ("fittingTo", FittingTo),
        ("minTotal", MinTotal),
        ("maxTotal", MaxTotal),
        ("hasBalance", HasBalance ? "true" : null),
        ("overdue", OverdueOnly ? "true" : null),
        ("sort", ApiSort));

    public string FilterUrl() => FilterQuery.Path("/Orders", FilterValues());

    /// <summary>CSV download link carrying the current filters, not the current page (O4).</summary>
    public string CsvUrl()
    {
        var query = string.Join("&", FilterValues()
            .Where(kv => kv.Value is not null)
            .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));
        return "/Orders?handler=Csv" + (query.Length == 0 ? string.Empty : "&" + query);
    }

    /// <summary>Same filters, staying on the current page (bulk confirm and the result redirect).</summary>
    public string ReturnUrl() => FilterQuery.Path("/Orders", FilterValues(), PageNumber > 1 ? PageNumber : null);

    /// <summary>Filter query values for the bulk form, so a post keeps the list the owner was looking at.</summary>
    public IDictionary<string, string> FilterRoute()
    {
        var route = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in FilterValues())
        {
            if (!string.IsNullOrEmpty(value))
            {
                route[key] = value;
            }
        }

        if (PageNumber > 1)
        {
            route[FilterQuery.PageKey] = PageNumber.ToString(CultureInfo.InvariantCulture);
        }

        return route;
    }

    public bool Filtered => FilterValues().Count > 0;

    /// <summary>"Showing 1–50 of 213 orders" over the rows on this page; null when the page is empty.</summary>
    public string? ShowingText => Result is { TotalCount: > 0, Data.Count: > 0 } r
        ? $"Showing {(r.Page - 1) * r.PageSize + 1}–{(r.Page - 1) * r.PageSize + r.Data.Count} of {r.TotalCount} orders"
        : null;

    public string SortLabel => SortOptions.FirstOrDefault(o => o.Value == (ApiSort ?? string.Empty)).Label ?? "Newest first";

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        FlashMessage = Flash;
        return await LoadPageAsync(cancellationToken) ?? Page();
    }

    public Task<IActionResult> OnPostBulkStatusAsync(CancellationToken cancellationToken) =>
        PostBulkAsync(assign: false, cancellationToken);

    public Task<IActionResult> OnPostBulkAssigneeAsync(CancellationToken cancellationToken) =>
        PostBulkAsync(assign: true, cancellationToken);

    private async Task<IActionResult> PostBulkAsync(bool assign, CancellationToken cancellationToken)
    {
        var failed = await LoadPageAsync(cancellationToken);
        if (failed is not null || !Loaded)
        {
            return failed ?? Page();
        }

        if (!CanBulk)
        {
            BulkError = User.CanEditOrders()
                ? CanCreate
                    ? "This comes with the Workshop plan."
                    : WriteAccess.BlockedMessage(_subscription, User)
                      ?? "Your plan has ended. You can still view everything, but not add or change records."
                : BulkOrderRules.ForbiddenMessage;
            return Page();
        }

        var ids = BulkOrderRules.Normalize(Ids);
        Ids = ids.Ids.ToList();
        if (ids.Error == BulkOrderError.TooMany)
        {
            BulkError = BulkOrderRules.TooManyMessage;
            return Page();
        }

        if (ids.Error is not null)
        {
            BulkError = BulkOrderRules.EmptyMessage;
            return Page();
        }

        if (!assign)
        {
            BulkStatus = OrderStatus.All.FirstOrDefault(s => string.Equals(s, BulkStatus?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (BulkStatus is null)
            {
                BulkError = BulkOrderRules.ChooseStatusMessage;
                return Page();
            }
        }
        else
        {
            BulkAssignee = string.IsNullOrWhiteSpace(BulkAssignee) ? null : BulkAssignee.Trim();
            if (BulkAssignee is not null && Staff.All(s => !string.Equals(s.UserId, BulkAssignee, StringComparison.Ordinal)))
            {
                BulkError = "That person isn't on your team. Pick someone else.";
                return Page();
            }
        }

        if (!ConfirmBulk)
        {
            ConfirmKind = assign ? "assign" : "status";
            ConfirmMessage = assign
                ? BulkOrderCopy.AssignConfirm(Ids.Count, Staff.FirstOrDefault(s => s.UserId == BulkAssignee)?.Name)
                : BulkOrderCopy.StatusConfirm(Ids.Count, BulkStatus!);
            return Page();
        }

        var result = assign
            ? await _api.BulkSetAssigneeAsync(new BulkOrderAssigneeRequest { Ids = Ids, AssignedToUserId = BulkAssignee }, cancellationToken)
            : await _api.BulkSetStatusAsync(new BulkOrderStatusRequest { Ids = Ids, Status = BulkStatus }, cancellationToken);
        if (!result.IsSuccess)
        {
            return Fail(result) ?? Page();
        }

        Flash = BulkOrderCopy.Result(result.Value!);
        return Redirect(ReturnUrl());
    }

    /// <summary>
    /// Downloads the orders CSV (O4) through the Api. Workshop office tools; a read-only shop can still download.
    /// Starter is sent back to the list, which already shows the office-tools upsell.
    /// </summary>
    public async Task<IActionResult> OnGetCsvAsync(CancellationToken cancellationToken)
    {
        var staffResult = await _api.GetStaffNamesAsync(cancellationToken);
        Staff = staffResult.IsSuccess ? staffResult.Value! : [];
        NormalizeFilters();
        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        if (status is not { CanOfficeTools: true })
        {
            return Redirect(FilterUrl());
        }

        var result = await _api.DownloadDocumentAsync(CsvApiPath(), "needlebase-orders.csv", cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Redirect(FilterUrl());
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    /// <summary>Api path for the CSV, using the list's filter names (<c>assigned</c> on the page is <c>assignedTo</c> on the Api).</summary>
    private string CsvApiPath()
    {
        var parts = new List<string>();
        void Add(string key, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                parts.Add($"{key}={Uri.EscapeDataString(value)}");
            }
        }

        Add("search", Search);
        Add("status", ApiStatus);
        Add("sort", ApiSort);
        Add("assignedTo", Assigned);
        Add("dueFrom", DueFrom);
        Add("dueTo", DueTo);
        Add("createdFrom", CreatedFrom);
        Add("createdTo", CreatedTo);
        Add("fittingFrom", FittingFrom);
        Add("fittingTo", FittingTo);
        Add("minTotal", MinTotal);
        Add("maxTotal", MaxTotal);
        if (HasBalance)
        {
            Add("hasBalance", "true");
        }

        if (OverdueOnly)
        {
            Add("overdue", "true");
        }

        return "api/orders.csv" + (parts.Count == 0 ? string.Empty : "?" + string.Join("&", parts));
    }

    private async Task<IActionResult?> LoadPageAsync(CancellationToken cancellationToken)
    {
        var staffResult = await _api.GetStaffNamesAsync(cancellationToken);
        Staff = staffResult.IsSuccess ? staffResult.Value! : [];

        NormalizeFilters();

        var ordersTask = _api.ListOrdersAsync(
            new OrderQuery(
                Math.Max(1, PageNumber), PaginationDefaults.DefaultPageSize, Search, ApiStatus, ApiSort, Assigned,
                DueFrom, DueTo, CreatedFrom, CreatedTo, MinTotalValue, MaxTotalValue, HasBalance, OverdueOnly,
                FittingFrom, FittingTo),
            cancellationToken);
        var statusTask = ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        await Task.WhenAll(ordersTask, statusTask);

        var result = await ordersTask;
        if (!result.IsSuccess)
        {
            return Fail(result);
        }

        Result = result.Value;
        var status = await statusTask;
        _subscription = status;
        CanCreate = WriteAccess.CanWrite(status);
        CanPrint = status?.CanOfficeTools ?? false;
        CanBulk = User.CanEditOrders() && CanPrint && CanCreate;
        Loaded = true;
        return null;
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

        FittingFrom = NormalizeDate(FittingFrom);
        FittingTo = NormalizeDate(FittingTo);
        if (FittingFrom is not null && FittingTo is not null
            && string.CompareOrdinal(FittingFrom, FittingTo) > 0)
        {
            FittingFrom = FittingTo = null;
        }

        MinTotalValue = ParseAmount(MinTotal);
        MaxTotalValue = ParseAmount(MaxTotal);
        if (MinTotalValue is { } low && MaxTotalValue is { } high && low > high)
        {
            MinTotalValue = MaxTotalValue = null;
        }

        MinTotal = MinTotalValue?.ToString(CultureInfo.InvariantCulture);
        MaxTotal = MaxTotalValue?.ToString(CultureInfo.InvariantCulture);

        var assignedToken = Assigned?.Trim();
        Assigned = string.Equals(assignedToken, "me", StringComparison.OrdinalIgnoreCase)
            ? "me"
            : string.Equals(assignedToken, OrderListQuery.UnassignedAssignee, StringComparison.OrdinalIgnoreCase)
                ? OrderListQuery.UnassignedAssignee
                : Staff.FirstOrDefault(s => string.Equals(s.UserId, assignedToken, StringComparison.Ordinal))?.UserId;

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
