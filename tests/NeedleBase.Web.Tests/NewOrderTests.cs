using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Measurements;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Web.Pages.Orders;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>WC3: the New order desk form (J8b steps 1–4) against FakeApi.</summary>
public class NewOrderTests
{
    private static NewModel Page(FakeApi api, string role = "Owner")
    {
        var page = Pages.With(new NewModel(api), role, "/Orders/New");
        page.ClientId = "ord-1";
        page.CustomerClientId = "cust-1";
        page.DepositClientId = "dep-1";
        page.CustomerId = "c1";
        page.Lines = [new NewModel.LineInput { Garment = "dress", Quantity = "2", UnitPrice = "150" }];
        return page;
    }

    [Fact]
    public async Task Get_shows_the_form_with_one_row_and_minted_ids()
    {
        var page = Pages.With(new NewModel(new FakeApi()), "Owner", "/Orders/New");
        await page.OnGetAsync(default);

        Assert.True(page.ShowForm);
        Assert.Single(page.Lines);
        Assert.True(ClientIds.IsUsable(page.ClientId));
        Assert.True(ClientIds.IsUsable(page.DepositClientId));
    }

    [Fact]
    public async Task Post_saves_the_order_and_opens_it_with_the_saved_message()
    {
        var api = new FakeApi();
        var page = Page(api);

        var result = await page.OnPostAsync(default);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Orders/Details/ord-1", redirect.Url);
        Assert.Equal("Order #ORD-1 saved for Ama Mensah.", page.Flash);
        var saved = Assert.Single(api.CreatedOrders);
        Assert.Equal("c1", saved.CustomerId);
        Assert.Null(saved.TotalAmount); // the server works the total out
        var line = Assert.Single(saved.Lines);
        Assert.Equal("dress", line.GarmentTemplate);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(150m, line.UnitPrice);
        Assert.Empty(api.RecordedPayments);
    }

    [Fact]
    public async Task Post_with_deposit_records_it_with_its_own_id()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.DepositAmount = "300";
        page.DepositMethod = "MoMo";

        var result = await page.OnPostAsync(default);

        Assert.IsType<RedirectResult>(result);
        Assert.Equal("Order #ORD-1 saved for Ama Mensah. Deposit of GH₵ 300.00 recorded.", page.Flash);
        var deposit = Assert.Single(api.RecordedPayments);
        Assert.Equal("dep-1", deposit.Id);
        Assert.Equal(300m, deposit.Amount);
        Assert.Equal("MoMo", deposit.Method);
    }

    [Fact]
    public async Task Post_deposit_over_the_total_is_refused_with_the_plan_copy()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.DepositAmount = "500"; // lines total GH₵ 300

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal("That's more than the GH₵ 300.00 left to pay on this order.", page.DepositError);
        Assert.Empty(api.CreatedOrders);
    }

    [Fact]
    public async Task Post_deposit_failure_keeps_the_page_and_the_retry_uses_the_same_id()
    {
        var api = new FakeApi();
        var attempts = 0;
        api.RecordPayment = (orderId, r) => ++attempts == 1
            ? Data.Problem<PaymentDto>(HttpStatusCode.BadRequest, detail: "Card machine offline.")
            : ApiResult<PaymentDto>.Ok(Data.Payment(r.Id ?? "p1", orderId, r.Amount, r.Method));
        var page = Page(api);
        page.DepositAmount = "300";

        var first = await page.OnPostAsync(default);
        Assert.IsType<PageResult>(first);
        Assert.True(page.DepositFailed);
        Assert.Equal("ord-1", page.SavedOrderId);

        var retry = await page.OnPostDepositAsync(default);
        Assert.IsType<RedirectResult>(retry);
        Assert.Equal(2, attempts);
        Assert.All(api.RecordedPayments, p => Assert.Equal("dep-1", p.Id));
    }

    [Fact]
    public async Task Post_tailor_deposit_is_ignored_even_when_posted()
    {
        var api = new FakeApi();
        var page = Page(api, role: "Tailor");
        page.DepositAmount = "300";

        var result = await page.OnPostAsync(default);

        Assert.IsType<RedirectResult>(result);
        Assert.Single(api.CreatedOrders);
        Assert.Empty(api.RecordedPayments);
    }

    [Fact]
    public async Task Post_new_customer_is_created_first_then_the_order()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.CustomerMode = "new";
        page.CustomerId = null;
        page.NewCustomerName = "Abena Owusu";
        page.NewCustomerPhone = "024 555 9999";

        var result = await page.OnPostAsync(default);

        Assert.IsType<RedirectResult>(result);
        var customer = Assert.Single(api.CreatedCustomers);
        Assert.Equal("cust-1", customer.Id);
        Assert.Equal("cust-1", Assert.Single(api.CreatedOrders).CustomerId);
    }

    [Fact]
    public async Task Post_new_customer_with_an_existing_number_warns_and_saves_nothing()
    {
        var api = new FakeApi();
        api.PhoneMatches = (_, _) => ApiResult<IReadOnlyList<CustomerListItemDto>>.Ok([Data.CustomerItem("c9", "Ama Serwaa")]);
        var page = Page(api);
        page.CustomerMode = "new";
        page.CustomerId = null;
        page.NewCustomerName = "Abena Owusu";
        page.NewCustomerPhone = "024 555 0123";

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Single(page.Duplicates);
        Assert.Empty(api.CreatedCustomers);
        Assert.Empty(api.CreatedOrders);
    }

    [Fact]
    public async Task Post_add_garment_appends_a_blank_row_keeping_the_typed_one()
    {
        var api = new FakeApi();
        var page = Page(api);

        await page.OnPostAddLineAsync(default);

        Assert.Equal(2, page.Lines.Count);
        Assert.Equal("dress", page.Lines[0].Garment);
        Assert.Null(page.Lines[1].Garment);
    }

    [Fact]
    public async Task Post_bad_price_marks_the_row_and_saves_nothing()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.Lines = [new NewModel.LineInput { Garment = "dress", Quantity = "1", UnitPrice = "abc" }];

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.NotNull(page.LineErrors[0]);
        Assert.Empty(api.CreatedOrders);
    }

    [Fact]
    public async Task Post_without_a_customer_asks_for_one()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.CustomerId = null;

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.NotNull(page.CustomerError);
        Assert.Empty(api.CreatedOrders);
    }

    [Fact]
    public async Task Post_read_only_shop_blocks_and_saves_nothing()
    {
        var api = new FakeApi();
        api.Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(new SubscriptionStatusDto { IsReadOnly = true });
        var page = Page(api);

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.False(page.ShowForm);
        Assert.Empty(api.CreatedOrders);
    }

    [Fact]
    public async Task Get_with_a_preset_customer_loads_their_measurements()
    {
        var api = new FakeApi();
        api.Measurements = id => ApiResult<PaginatedResponse<MeasurementListItemDto>>.Ok(
            Data.Page<MeasurementListItemDto>([new MeasurementListItemDto("m1", id, "dress", "cm", Data.Modified, Data.Modified)]));
        var page = Pages.With(new NewModel(api) { PresetCustomerId = "c1" }, "Owner", "/Orders/New");

        await page.OnGetAsync(default);

        Assert.Equal("Efua Mensah", page.ChosenCustomer!.Name);
        var measurement = Assert.Single(page.Measurements);
        Assert.Equal("Dress", measurement.GarmentTemplateDisplay);
    }
}
