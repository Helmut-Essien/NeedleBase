using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Dashboard;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Pages;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Dashboard;

/// <summary>
/// Dashboard plus the morning view (web-plan M2). The lists come from the one summary call.
/// Due next and recent payments stay as their own calls; a failure there hides that block only.
/// </summary>
public class IndexModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public IndexModel(INeedleBaseApi api)
    {
        _api = api;
    }

    public DashboardSummaryDto? Summary { get; private set; }
    public IReadOnlyList<OrderListItemDto> DueNext { get; private set; } = [];
    public IReadOnlyList<PaymentListItemDto> RecentPayments { get; private set; } = [];
    public bool ShowMoney { get; private set; }

    public IReadOnlyList<MorningOrderDto> DueToday => Summary?.DueToday ?? [];
    public IReadOnlyList<MorningOrderDto> OverdueList => Summary?.OverdueList ?? [];

    /// <summary>Owner/Manager, including Starter (Who owes me is not an office-tools extra).</summary>
    public IReadOnlyList<TopOwingCustomerDto> TopOwing =>
        ShowMoney ? Summary?.TopOwing ?? [] : [];

    public UpsellModel? MorningUpsell =>
        Summary is { OfficeTools: false }
            ? new UpsellModel
            {
                Title = "More on the Workshop plan",
                Body = User.CanSeePayments()
                    ? "Fittings today and orders that are ready to collect come with the Workshop plan."
                    : "Fittings today come with the Workshop plan.",
                ShowLicenseLink = User.IsOwner(),
                LicenseCta = "See plans",
                AskOwner = User.Role() == BusinessRole.Manager ? OfficeToolsRules.AskOwnerWorkshop : null
            }
            : null;

    public MorningList DueTodayBlock => Block("Due today", "due-today-heading", DueToday, "Nothing due today.", DueTodayUrl);
    public MorningList OverdueBlock => Block("Overdue", "overdue-list-heading", OverdueList, "No overdue orders. Well done.", OverdueUrl);
    public MorningList FittingsBlock => Block("Fittings today", "fittings-today-heading", Summary?.FittingsToday ?? [], "No fittings today.", FittingsTodayUrl);
    public MorningList ReadyBlock => Block("Ready but not collected", "ready-heading", Summary?.ReadyNotCollected ?? [], "Nothing is waiting to be collected.", ReadyUrl);

    public string DueTodayUrl => DayUrl("status=open&dueFrom={0}&dueTo={0}", ownWork: true);
    public string OverdueUrl => "/Orders?overdue=true" + (OwnWork ? "&assigned=me" : "");
    public string FittingsTodayUrl => DayUrl("status=open&fittingFrom={0}&fittingTo={0}", ownWork: false);
    public string ReadyUrl => "/Orders?status=" + OrderStatus.Ready;

    private bool OwnWork => User.Role() == BusinessRole.Tailor;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        ShowMoney = User.CanSeePayments();
        var summaryTask = _api.GetDashboardAsync(cancellationToken);
        var dueTask = _api.ListOrdersAsync(new OrderQuery(PageSize: 8, Status: OrderListSort.OpenFilter, Sort: OrderListSort.Due), cancellationToken);
        var paymentsTask = ShowMoney
            ? Nullable(_api.ListPaymentsAsync(1, 5, cancellationToken))
            : Task.FromResult<ApiResult<PaginatedResponse<PaymentListItemDto>>?>(null);
        await Task.WhenAll(summaryTask, dueTask, paymentsTask);

        var summary = await summaryTask;
        if (!summary.IsSuccess)
        {
            return Fail(summary) ?? Page();
        }

        Summary = summary.Value;
        ShowMoney = ShowMoney && Summary!.Money is not null; // both must agree: the Api decides, the cookie role never widens it
        var due = await dueTask;
        if (due.IsSuccess)
        {
            DueNext = due.Value!.Data;
        }

        var payments = await paymentsTask;
        if (payments is { IsSuccess: true })
        {
            RecentPayments = payments.Value!.Data;
        }

        Loaded = true;
        return Page();
    }

    private static MorningList Block(
        string title, string headingId, IReadOnlyList<MorningOrderDto> rows, string empty, string seeAll) =>
        new()
        {
            Title = title,
            HeadingId = headingId,
            Rows = rows,
            Empty = empty,
            SeeAllHref = rows.Count == 0 ? null : seeAll
        };

    private string DayUrl(string template, bool ownWork)
    {
        var day = Summary?.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
        var url = "/Orders?" + string.Format(CultureInfo.InvariantCulture, template, day);
        return ownWork && OwnWork ? url + "&assigned=me" : url;
    }

    private static async Task<T?> Nullable<T>(Task<T> task) where T : class => await task;
}

/// <summary>One morning-view list (heading, rows, empty sentence, and the filtered orders link).</summary>
public sealed class MorningList
{
    public required string Title { get; init; }
    public required string HeadingId { get; init; }
    public required IReadOnlyList<MorningOrderDto> Rows { get; init; }
    public required string Empty { get; init; }
    public string? SeeAllHref { get; init; }
}
