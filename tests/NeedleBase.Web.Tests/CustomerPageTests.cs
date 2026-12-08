using System.Net;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Customers;
using NeedleBase.Web.Pages.Customers;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>Customer list and customer page (C2). The Api already returns the figures; these tests check the page sends the right query and hides money from a tailor.</summary>
public class CustomerPageTests
{
    [Fact]
    public async Task List_sends_sort_owes_and_active_order()
    {
        var api = new FakeApi();
        var page = Pages.With(new IndexModel(api) { Search = "  ama ", Sort = "lastVisit", Owes = true, ActiveOrder = true }, "Owner");

        var result = await page.OnGetAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.True(page.Loaded);
        Assert.True(page.CanOwes);
        Assert.True(page.CanSpendSort);
        Assert.True(page.CanInsights);
        Assert.True(page.CanImport);
        Assert.Equal("ama", page.Search);
        Assert.Equal(CustomerListRules.LastVisit, page.ApiSort);
        Assert.Equal(("ama", CustomerListRules.LastVisit, true, true), api.LastCustomerList);
        Assert.Contains((CustomerListRules.Spend, "Amount spent"), page.SortOptions);
        Assert.Contains((CustomerListRules.Owes, "Amount owed"), page.SortOptions);
    }

    [Fact]
    public async Task List_tailor_drops_money_sort_and_the_owes_filter()
    {
        var api = new FakeApi();
        var page = Pages.With(new IndexModel(api) { Sort = "spend", Owes = true, ActiveOrder = true }, "Tailor");

        await page.OnGetAsync(default);

        Assert.False(page.CanOwes);
        Assert.False(page.CanSpendSort);
        Assert.False(page.CanInsights);
        Assert.False(page.CanImport);
        Assert.Null(page.ApiSort);
        Assert.Equal((null, null, false, true), api.LastCustomerList);
        Assert.DoesNotContain(page.SortOptions, o => o.Value is CustomerListRules.Spend or CustomerListRules.Owes);
    }

    [Fact]
    public async Task List_without_office_tools_drops_the_spend_sort()
    {
        var api = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(new SubscriptionStatusDto { CanOfficeTools = false })
        };
        var page = Pages.With(new IndexModel(api) { Sort = "spend" }, "Owner");

        await page.OnGetAsync(default);

        Assert.True(page.CanOwes);
        Assert.False(page.CanSpendSort);
        Assert.False(page.CanInsights);
        Assert.True(page.CanImport);
        Assert.Null(page.ApiSort);
        Assert.Equal((null, null, false, false), api.LastCustomerList);
        Assert.Contains((CustomerListRules.Owes, "Amount owed"), page.SortOptions);
        Assert.DoesNotContain(page.SortOptions, o => o.Value == CustomerListRules.Spend);
    }

    [Fact]
    public async Task List_empty_copy_depends_on_search_or_filters()
    {
        var api = new FakeApi();
        var plain = Pages.With(new IndexModel(api), "Owner");
        await plain.OnGetAsync(default);
        Assert.Equal("No customers yet.", plain.EmptyText);

        var search = Pages.With(new IndexModel(api) { Search = "ama" }, "Owner");
        await search.OnGetAsync(default);
        Assert.Equal("No customers match. Try part of the name or the phone number.", search.EmptyText);

        var owes = Pages.With(new IndexModel(api) { Owes = true }, "Owner");
        await owes.OnGetAsync(default);
        Assert.Equal("No customers match these filters.", owes.EmptyText);
    }

    [Fact]
    public async Task List_bad_sort_is_treated_as_name()
    {
        var api = new FakeApi();
        var page = Pages.With(new IndexModel(api) { Sort = "nope" }, "Manager");

        await page.OnGetAsync(default);

        Assert.Null(page.ApiSort);
        Assert.Equal(CustomerListRules.Name, page.SelectedSort);
        Assert.Equal((null, null, false, false), api.LastCustomerList);
    }

    [Fact]
    public async Task Details_one_owing_order_opens_the_payment_form()
    {
        var api = new FakeApi();
        var page = Pages.With(new DetailsModel(api) { Id = "c1" }, "Owner");

        var result = await page.OnGetAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Efua Mensah", page.Customer!.Name);
        Assert.True(page.SeeMoney);
        Assert.Equal("Customer since 20 Oct 2026", page.CustomerSinceText);
        Assert.Equal("Last visit 01 Dec 2026", page.LastVisitText);
        Assert.Equal("1 order", page.OrdersText);
        Assert.Equal("Email updates: not agreed", page.EmailUpdatesText);
        Assert.Equal("WhatsApp messages: not agreed", page.WhatsAppText);
        Assert.Equal("/Payments/Record?orderId=o1", page.RecordPaymentHref);
        Assert.StartsWith("https://wa.me/233245550123", page.WhatsAppUrl);
        Assert.True(page.CanEdit);
    }

    [Fact]
    public async Task Details_several_owing_orders_open_who_owes_me()
    {
        var api = new FakeApi
        {
            CustomerSummary = id => ApiResult<CustomerSummaryDto>.Ok(new CustomerSummaryDto(
                id, null, null, null, null, 2, 100m, "Spent with you GH₵ 100.00", 80m, "Owes GH₵ 80.00",
                [
                    new("o1", "AAAA1111", "Sewing", "Sewing", null, 50m, 40m),
                    new("o2", "BBBB2222", "New", "New", null, 50m, 40m)
                ],
                2, [], 0, []))
        };
        var page = Pages.With(new DetailsModel(api) { Id = "c1" }, "Manager");

        await page.OnGetAsync(default);

        Assert.Equal("/Money/Owed?customer=Efua%20Mensah", page.RecordPaymentHref);
        Assert.Equal("2 orders", page.OrdersText);
    }

    [Fact]
    public async Task Details_tailor_sees_no_money_and_no_notes()
    {
        var api = new FakeApi
        {
            Customer = id => ApiResult<CustomerDetailDto>.Ok(Data.Customer(id, notes: "Private note"))
        };
        var page = Pages.With(new DetailsModel(api) { Id = "c1" }, "Tailor");

        await page.OnGetAsync(default);

        Assert.True(page.Loaded);
        Assert.False(page.SeeMoney);
        Assert.False(page.ShowNotes);
        Assert.Null(page.RecordPaymentHref);
        Assert.Equal("1 order", page.OrdersText);
    }

    [Fact]
    public async Task Details_missing_summary_is_an_error()
    {
        var api = new FakeApi
        {
            CustomerSummary = _ => ApiResult<CustomerSummaryDto>.Fail(new NeedleBase.Application.Contracts.Errors.ApiProblem(
                (int)HttpStatusCode.NotFound, "CUSTOMER_NOT_FOUND", null, "That customer was not found.", new Dictionary<string, string[]>()))
        };
        var page = Pages.With(new DetailsModel(api) { Id = "c1" }, "Owner");

        await page.OnGetAsync(default);

        Assert.False(page.Loaded);
        Assert.Null(page.Summary);
        Assert.False(page.CanRetry);
    }
}
