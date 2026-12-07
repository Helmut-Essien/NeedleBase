using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Orders;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;
using OrdersIndex = NeedleBase.Web.Pages.Orders.IndexModel;

namespace NeedleBase.Web.Tests;

public class OrderBulkPageTests
{
    [Fact]
    public async Task Owner_with_office_tools_can_bulk_Tailor_and_Starter_and_read_only_cannot()
    {
        var owner = await LoadAsync(new FakeApi(), BusinessRole.Owner);
        Assert.True(owner.CanBulk);

        var tailor = await LoadAsync(new FakeApi(), BusinessRole.Tailor);
        Assert.False(tailor.CanBulk);

        var starter = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { CanOfficeTools = false })
        };
        Assert.False((await LoadAsync(starter, BusinessRole.Owner)).CanBulk);

        var lapsed = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { IsReadOnly = true })
        };
        Assert.False((await LoadAsync(lapsed, BusinessRole.Owner)).CanBulk);
    }

    [Fact]
    public async Task First_post_asks_for_confirmation_and_does_not_call_the_Api()
    {
        var api = new FakeApi();
        var page = Pages.With(new OrdersIndex(api), BusinessRole.Owner);
        page.Ids = ["o1", "o1", " o2 "];
        page.BulkStatus = "ready";

        var result = await page.OnPostBulkStatusAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Change 2 orders to Ready to collect? Customers who opted in will get the usual message.", page.ConfirmMessage);
        Assert.Equal(["o1", "o2"], page.Ids);
        Assert.DoesNotContain("bulk-status", api.Calls);
    }

    [Fact]
    public async Task Confirmed_status_posts_the_ids_and_shows_the_result_line()
    {
        var api = new FakeApi
        {
            BulkStatus = req => ApiResult<BulkOrdersResult>.Ok(BulkOrdersResult.From(
            [
                new BulkOrderItemResult(req.Ids![0], BulkItemOutcome.Updated, null),
                new BulkOrderItemResult(req.Ids[1], BulkItemOutcome.Skipped, BulkItemReason.AlreadyCollected)
            ]))
        };
        var page = Pages.With(new OrdersIndex(api) { Search = "ama" }, BusinessRole.Owner);
        page.Ids = ["o1", "o2"];
        page.BulkStatus = OrderStatus.Ready;
        page.ConfirmBulk = true;

        var result = await page.OnPostBulkStatusAsync(default);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.StartsWith("/Orders?", redirect.Url);
        Assert.Contains("search=ama", redirect.Url);
        Assert.Equal("1 order updated. 1 skipped: already collected.", page.Flash);
        Assert.Equal(["o1", "o2"], api.LastBulkStatus!.Ids);
        Assert.Equal(OrderStatus.Ready, api.LastBulkStatus.Status);
    }

    [Fact]
    public async Task Assign_confirm_names_the_person_and_clearing_says_so()
    {
        var api = new FakeApi
        {
            Staff = () => ApiResult<IReadOnlyList<StaffNameDto>>.Ok([new StaffNameDto("u2", "Kofi Boateng", "Tailor")])
        };
        var page = Pages.With(new OrdersIndex(api), BusinessRole.Manager);
        page.Ids = ["o1"];
        page.BulkAssignee = "u2";

        await page.OnPostBulkAssigneeAsync(default);
        Assert.Equal("Assign 1 order to Kofi Boateng?", page.ConfirmMessage);
        Assert.DoesNotContain("bulk-assignee", api.Calls);

        page.BulkAssignee = "";
        page.ConfirmBulk = false;
        await page.OnPostBulkAssigneeAsync(default);
        Assert.Equal("Clear the assignee on 1 order?", page.ConfirmMessage);
    }

    [Fact]
    public async Task Empty_selection_and_a_missing_status_stay_on_the_page()
    {
        var api = new FakeApi();
        var page = Pages.With(new OrdersIndex(api), BusinessRole.Owner);
        page.Ids = ["  "];
        page.BulkStatus = OrderStatus.Ready;
        await page.OnPostBulkStatusAsync(default);
        Assert.Equal(BulkOrderRules.EmptyMessage, page.BulkError);

        page.Ids = ["o1"];
        page.BulkStatus = "";
        await page.OnPostBulkStatusAsync(default);
        Assert.Equal(BulkOrderRules.ChooseStatusMessage, page.BulkError);
        Assert.DoesNotContain("bulk-status", api.Calls);
    }

    [Fact]
    public async Task Tailor_post_is_refused_without_calling_the_Api()
    {
        var api = new FakeApi();
        var page = Pages.With(new OrdersIndex(api), BusinessRole.Tailor);
        page.Ids = ["o1"];
        page.BulkStatus = OrderStatus.Ready;
        page.ConfirmBulk = true;

        Assert.IsType<PageResult>(await page.OnPostBulkStatusAsync(default));
        Assert.Equal(BulkOrderRules.ForbiddenMessage, page.BulkError);
        Assert.DoesNotContain("bulk-status", api.Calls);
    }

    private static async Task<OrdersIndex> LoadAsync(FakeApi api, string role)
    {
        api.Orders = _ => ApiResult<PaginatedResponse<OrderListItemDto>>.Ok(
            Data.Page<OrderListItemDto>([Data.Item("o1", OrderStatus.Sewing)]));
        var page = Pages.With(new OrdersIndex(api), role);
        Assert.IsType<PageResult>(await page.OnGetAsync(default));
        return page;
    }
}
