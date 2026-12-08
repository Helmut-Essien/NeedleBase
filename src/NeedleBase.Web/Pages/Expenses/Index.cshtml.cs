using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Expenses;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Expenses;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Reports;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Expenses;

/// <summary>
/// Expenses list (expenses plan 7.2 + web-plan E1): Accra month or custom from/to (≤24 months), category filter,
/// totals, paging, Print and CSV (Workshop+ OfficeTools). Owner/Manager; the Api decides the plan
/// (Starter → upgrade card) and read-only (no Record/Void).
/// </summary>
public class IndexModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public IndexModel(INeedleBaseApi api)
    {
        _api = api;
    }

    /// <summary>Accra month <c>yyyy-MM</c>; blank = this month. Ignored when <see cref="OrderId"/> or a custom range is set.</summary>
    [BindProperty(SupportsGet = true)] public string? Month { get; set; }

    [BindProperty(SupportsGet = true)] public string? From { get; set; }

    [BindProperty(SupportsGet = true)] public string? To { get; set; }

    [BindProperty(SupportsGet = true)] public string? Category { get; set; }

    [BindProperty(SupportsGet = true)] public string? OrderId { get; set; }

    /// <summary>"Include voided" (default on: voided rows stay visible, they never count in the totals).</summary>
    [BindProperty(SupportsGet = true, Name = "voided")] public bool IncludeVoided { get; set; } = true;

    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    [TempData] public string? Flash { get; set; }

    /// <summary>Clock for tests.</summary>
    public Func<DateTimeOffset> UtcNow { get; set; } = () => DateTimeOffset.UtcNow;

    public ExpenseListResponse? Result { get; private set; }
    public DateOnly SelectedMonth { get; private set; }
    public DateOnly? RangeFrom { get; private set; }
    public DateOnly? RangeTo { get; private set; }
    public string? FlashMessage { get; private set; }
    public bool NeedsUpgrade { get; private set; }
    public bool IsReadOnly { get; private set; }
    public bool CanOfficeTools { get; private set; }
    public string? OrderTitle { get; private set; }
    public string? RangeError { get; private set; }
    public IReadOnlyList<StaffNameDto> Staff { get; private set; } = Array.Empty<StaffNameDto>();

    public string MonthKey => ReportRules.Key(SelectedMonth);
    public string MonthLabel => ExpenseWeb.MonthLabel(SelectedMonth);
    public string LatestMonthKey => ReportRules.Key(ExpenseWeb.ThisMonth(UtcNow()));
    public string EarliestMonthKey => ReportRules.Key(ReportRules.EarliestMonth);
    public string? PreviousMonthKey => !IsCustomRange && SelectedMonth > ReportRules.EarliestMonth
        ? ReportRules.Key(SelectedMonth.AddMonths(-1)) : null;
    public string? NextMonthKey => !IsCustomRange && SelectedMonth < ExpenseWeb.ThisMonth(UtcNow())
        ? ReportRules.Key(SelectedMonth.AddMonths(1)) : null;
    public bool IsOrderView => !string.IsNullOrWhiteSpace(OrderId);
    public bool IsCustomRange => RangeFrom is not null && RangeTo is not null;
    public string PeriodLabel => IsOrderView
        ? OrderTitle ?? "This order"
        : IsCustomRange
            ? ReportRules.RangeLabel(RangeFrom!.Value, RangeTo!.Value)
            : MonthLabel;
    public string? CategoryLabel => Category is null ? null : ExpenseCategory.DisplayName(Category);
    public bool CanRecord => Loaded && !IsReadOnly;
    public bool ShowPrintCsv => CanOfficeTools && Result is { Items.Data.Count: > 0 };
    public string? TopCategory => Result?.ByCategory.FirstOrDefault() is { Total: > 0 } top
        ? $"{top.Label} ({top.TotalDisplay})" : null;

    public string EmptyText => IsOrderView
        ? CategoryLabel is null ? "No expenses for this order yet." : $"No {CategoryLabel.ToLowerInvariant()} expenses for this order."
        : CategoryLabel is null
            ? $"No expenses in {PeriodLabel}. Record fabric, staff pay, rent and other costs to see your profit."
            : $"No {CategoryLabel.ToLowerInvariant()} expenses in {PeriodLabel}. Choose All to see every expense.";

    public PagerModel? Pager => Result is null ? null : new PagerModel("/Expenses", Result.Items.Page, Result.Items.TotalPages, Result.Items.TotalCount,
        Query(Category));

    /// <summary>Query values for links that keep the page's filters (category replaced by <paramref name="category"/>).</summary>
    public IReadOnlyDictionary<string, string?> Query(string? category) => FilterQuery.Of(
        ("month", IsOrderView || IsCustomRange ? null : MonthKey),
        ("from", IsCustomRange ? FilterDates.Format(RangeFrom!.Value) : null),
        ("to", IsCustomRange ? FilterDates.Format(RangeTo!.Value) : null),
        ("orderId", IsOrderView ? OrderId : null),
        ("category", category),
        ("voided", IncludeVoided ? null : "false"));

    public string FilterUrl(string? category) => FilterQuery.Path("/Expenses", Query(category));

    /// <summary>Same filters, another month (clears a custom range).</summary>
    public string MonthUrl(string monthKey) =>
        $"/Expenses?month={monthKey}{(Category is null ? "" : "&category=" + Uri.EscapeDataString(Category))}{(IncludeVoided ? "" : "&voided=false")}";

    public string Who(string? userId) => ExpenseWeb.Who(userId, Staff);

    public string CsvUrl()
    {
        var parts = new List<string> { "handler=Csv" };
        if (IsCustomRange)
        {
            parts.Add("from=" + FilterDates.Format(RangeFrom!.Value));
            parts.Add("to=" + FilterDates.Format(RangeTo!.Value));
        }
        else if (!IsOrderView)
        {
            parts.Add("month=" + MonthKey);
        }

        if (IsOrderView && !string.IsNullOrEmpty(OrderId))
        {
            parts.Add("orderId=" + Uri.EscapeDataString(OrderId));
        }

        if (Category is not null)
        {
            parts.Add("category=" + Uri.EscapeDataString(Category));
        }

        if (!IncludeVoided)
        {
            parts.Add("voided=false");
        }

        return "/Expenses?" + string.Join("&", parts);
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        FlashMessage = Flash;
        if (!User.CanSeeExpenses())
        {
            PageError = ExpenseRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        Category = ExpenseCategory.IsValid(Category) ? Category : null;
        OrderId = string.IsNullOrWhiteSpace(OrderId) ? null : OrderId.Trim();

        var wantsRange = !string.IsNullOrWhiteSpace(From) || !string.IsNullOrWhiteSpace(To);
        if (wantsRange)
        {
            if (!TryBindPeriod(out _))
            {
                RangeError = ReportRules.RangeInvalidMessage;
                RangeFrom = FilterDates.TryParse(From);
                RangeTo = FilterDates.TryParse(To);
                SelectedMonth = ExpenseWeb.ThisMonth(UtcNow());
                From = From?.Trim();
                To = To?.Trim();
                Loaded = true;
                return Page();
            }
        }
        else if (!TryBindPeriod(out var redirectHome))
        {
            return redirectHome ? RedirectToPage("/Expenses/Index") : Page();
        }

        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        IsReadOnly = status?.IsReadOnly == true;
        CanOfficeTools = status?.CanOfficeTools == true;

        var listTask = _api.GetExpensesAsync(new ExpenseListQuery
        {
            Month = IsOrderView || IsCustomRange ? null : MonthKey,
            From = IsCustomRange ? RangeFrom : null,
            To = IsCustomRange ? RangeTo : null,
            OrderId = OrderId,
            Category = Category,
            IncludeVoided = IncludeVoided,
            Page = Math.Max(1, PageNumber),
            PageSize = PaginationDefaults.DefaultPageSize
        }, cancellationToken);
        var staffTask = _api.GetStaffNamesAsync(cancellationToken);
        var orderTask = IsOrderView ? _api.GetOrderAsync(OrderId!, cancellationToken) : null;
        await Task.WhenAll(new Task?[] { listTask, staffTask, orderTask }.OfType<Task>());

        var result = await listTask;
        if (!result.IsSuccess)
        {
            if (result.Code == RecordErrorMessages.ExpensesNotAllowed)
            {
                NeedsUpgrade = true;
                return Page();
            }

            return Fail(result) ?? Page();
        }

        Result = result.Value;
        if (Result is { From: { } apiFrom, To: { } apiTo })
        {
            RangeFrom = apiFrom;
            RangeTo = apiTo;
        }

        if ((await staffTask) is { IsSuccess: true } staff)
        {
            Staff = staff.Value!;
        }

        if (orderTask is not null)
        {
            var order = await orderTask;
            OrderTitle = order.IsSuccess ? $"Order #{order.Value!.DisplayRef} · {order.Value.CustomerName}" : "Order removed";
        }

        Loaded = true;
        return Page();
    }

    /// <summary>CSV of the current filter. Tailor refused; missing office tools redirects to the list.</summary>
    public async Task<IActionResult> OnGetCsvAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeeExpenses())
        {
            return Forbid();
        }

        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        if (status is not { CanOfficeTools: true })
        {
            return RedirectToPage();
        }

        if (!TryBindPeriod(out _))
        {
            return RedirectToPage();
        }

        Category = ExpenseCategory.IsValid(Category) ? Category : null;
        OrderId = string.IsNullOrWhiteSpace(OrderId) ? null : OrderId.Trim();

        var path = "api/expenses.csv?" + string.Join("&", CsvQueryParts());
        var download = await _api.DownloadDocumentAsync(path, "needlebase-expenses.csv", cancellationToken);
        if (!download.IsSuccess || download.Value is null)
        {
            return RedirectToPage(new
            {
                month = IsCustomRange ? null : MonthKey,
                from = IsCustomRange ? From : null,
                to = IsCustomRange ? To : null,
                category = Category,
                orderId = OrderId,
                voided = IncludeVoided ? null : "false"
            });
        }

        return File(download.Value.Bytes, download.Value.ContentType, download.Value.FileName);
    }

    private bool TryBindPeriod(out bool redirectHome)
    {
        redirectHome = false;
        var today = BusinessTime.Today(UtcNow());
        var fromValue = FilterDates.TryParse(From);
        var toValue = FilterDates.TryParse(To);
        var wantsRange = !string.IsNullOrWhiteSpace(From) || !string.IsNullOrWhiteSpace(To);
        if (wantsRange)
        {
            if (!ReportRules.TryResolveRange(fromValue, toValue, today, out var rangeFrom, out var rangeTo))
            {
                return false;
            }

            RangeFrom = rangeFrom;
            RangeTo = rangeTo;
            SelectedMonth = ReportRules.FirstOfMonth(rangeTo);
            From = FilterDates.Format(rangeFrom);
            To = FilterDates.Format(rangeTo);
            return true;
        }

        var month = string.IsNullOrWhiteSpace(Month) ? null : Month.Trim();
        if (!ReportRules.TryResolveMonth(month, today, out var chosen))
        {
            redirectHome = true;
            return false;
        }

        SelectedMonth = chosen;
        return true;
    }

    private IEnumerable<string> CsvQueryParts()
    {
        if (IsCustomRange)
        {
            yield return "from=" + Uri.EscapeDataString(FilterDates.Format(RangeFrom!.Value));
            yield return "to=" + Uri.EscapeDataString(FilterDates.Format(RangeTo!.Value));
        }
        else if (!IsOrderView)
        {
            yield return "month=" + Uri.EscapeDataString(MonthKey);
        }

        if (IsOrderView && OrderId is not null)
        {
            yield return "orderId=" + Uri.EscapeDataString(OrderId);
        }

        if (Category is not null)
        {
            yield return "category=" + Uri.EscapeDataString(Category);
        }

        yield return "includeVoided=" + (IncludeVoided ? "true" : "false");
    }
}
