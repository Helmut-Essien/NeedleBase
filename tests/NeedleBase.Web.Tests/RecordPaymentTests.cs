using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Web.Pages.Orders;
using NeedleBase.Web.Pages.Payments;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>
/// WC4 record payment form: prefilled balance, money validation with the plan's copy, the date rules,
/// client-id reuse (double submit records once), role/read-only gates and the success state's receipt
/// actions (WhatsApp always, PDF only when the plan includes it).
/// </summary>
public class RecordPaymentTests
{
    private static string Today => BusinessTime.Today(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd");

    private static RecordModel Page(FakeApi api, string? role = "Owner")
    {
        var page = new RecordModel(api) { OrderId = "o1" };
        return Pages.With(page, role, "/Payments/Record", "?orderId=o1");
    }

    [Fact]
    public async Task Get_PrefillsWhatsLeft_MintsClientId()
    {
        var page = Page(new FakeApi());

        var result = await page.OnGetAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.True(page.ShowForm);
        Assert.Equal("60.00", page.AmountText); // 100 total, 40 paid
        Assert.Equal(Today, page.DateText);
        Assert.False(string.IsNullOrWhiteSpace(page.ClientId));
        Assert.Contains("MoMo", page.Methods);
    }

    [Fact]
    public async Task Get_Tailor_Forbidden_NoForm()
    {
        var page = Page(new FakeApi(), "Tailor");

        await page.OnGetAsync(default);

        Assert.Equal(RecordModel.ForbiddenMessage, page.PageError);
        Assert.False(page.ShowForm);
        Assert.Null(page.Order);
    }

    [Fact]
    public async Task Get_PaidInFullOrCancelled_NoForm()
    {
        var paidApi = new FakeApi
        {
            OrderPayments = () => ApiResult<OrderPaymentsDto>.Ok(new OrderPaymentsDto("o1", "New", 100m, 100m, []))
        };
        var paid = Page(paidApi);
        await paid.OnGetAsync(default);
        Assert.False(paid.ShowForm);
        Assert.Equal("", paid.AmountText);

        var cancelledApi = new FakeApi { Order = id => ApiResult<OrderDetailDto>.Ok(Data.Detail(id) with { Status = "Cancelled" }) };
        var cancelled = Page(cancelledApi);
        await cancelled.OnGetAsync(default);
        Assert.False(cancelled.ShowForm);
    }

    [Fact]
    public async Task Get_OrderMissing_Explains()
    {
        var api = new FakeApi
        {
            Order = _ => ApiResult<OrderDetailDto>.Fail(new ApiProblem(404, "ORDER_NOT_FOUND", null, "Order not found.", new Dictionary<string, string[]>()))
        };
        var page = Page(api);

        await page.OnGetAsync(default);

        Assert.Contains("wasn't found", page.PageError);
        Assert.False(page.ShowForm);
    }

    [Fact]
    public async Task Post_Records_Redirects_KeepingClientId()
    {
        var api = new FakeApi();
        var page = Page(api);
        await page.OnGetAsync(default);
        var minted = page.ClientId;
        page.AmountText = "60";
        page.Method = "MoMo";
        page.Note = "  Part payment  ";

        var result = await page.OnPostAsync(default);

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal(minted, redirect.RouteValues!["RecordedId"]);
        var sent = Assert.Single(api.RecordedPayments);
        Assert.Equal(minted, sent.Id); // a re-post would replay this id, not record twice
        Assert.Equal(60m, sent.Amount);
        Assert.Equal("MoMo", sent.Method);
        Assert.Equal("Part payment", sent.Note);
    }

    [Fact]
    public async Task Post_OverWhatsLeft_RefusedWithCopy_NothingSent()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.ClientId = "p1";
        page.AmountText = "70";
        page.DateText = Today;

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        var error = Assert.Single(page.ModelState[nameof(RecordModel.AmountText)]!.Errors);
        Assert.Equal("That's more than the GH₵ 60.00 left to pay on this order.", error.ErrorMessage);
        Assert.Empty(api.RecordedPayments);
    }

    [Fact]
    public async Task Post_FutureDate_Refused_NothingSent()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.ClientId = "p1";
        page.AmountText = "10";
        page.DateText = BusinessTime.Today(DateTimeOffset.UtcNow).AddDays(1).ToString("yyyy-MM-dd");

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        var error = Assert.Single(page.ModelState[nameof(RecordModel.DateText)]!.Errors);
        Assert.Equal("The payment date can't be in the future.", error.ErrorMessage);
        Assert.Empty(api.RecordedPayments);
    }

    [Fact]
    public async Task Post_Backdated_UsesMiddayThatDay()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.ClientId = "p1";
        page.AmountText = "10";
        var past = BusinessTime.Today(DateTimeOffset.UtcNow).AddDays(-3);
        page.DateText = past.ToString("yyyy-MM-dd");

        var result = await page.OnPostAsync(default);

        Assert.IsType<RedirectToPageResult>(result);
        var sent = Assert.Single(api.RecordedPayments);
        Assert.Equal(past, DateOnly.FromDateTime(sent.RecordedAtUtc!.Value.UtcDateTime));
        Assert.Equal(12, sent.RecordedAtUtc.Value.Hour);
    }

    [Fact]
    public async Task Post_ReadOnlyShop_Blocked_NothingSent()
    {
        var api = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { IsReadOnly = true })
        };
        var page = Page(api);
        page.ClientId = "p1";
        page.AmountText = "10";
        page.DateText = Today;

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.False(string.IsNullOrWhiteSpace(page.FormError));
        Assert.Empty(api.RecordedPayments);
        Assert.False(page.ShowForm);
    }

    [Fact]
    public async Task Post_ApiRefusal_KeepsInput_AndShowsMessage()
    {
        var api = new FakeApi
        {
            RecordPayment = (_, _) => ApiResult<PaymentDto>.Fail(new ApiProblem(
                409, "PAYMENT_EXCEEDS_BALANCE", null, "That's more than what's left to pay on this order.",
                new Dictionary<string, string[]> { ["Amount"] = ["Check the amount."] }))
        };
        var page = Page(api);
        page.ClientId = "p1";
        page.AmountText = "60";
        page.DateText = Today;

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal("That's more than what's left to pay on this order.", page.FormError);
        Assert.Equal("60", page.AmountText); // typed values survive
        Assert.Equal("Check the amount.", page.ModelState[nameof(RecordModel.AmountText)]!.Errors[0].ErrorMessage);
    }

    [Fact]
    public async Task Get_Recorded_ShowsReceiptActions_WhatsAppAndPdf()
    {
        var api = new FakeApi
        {
            OrderPayments = () => ApiResult<OrderPaymentsDto>.Ok(new OrderPaymentsDto(
                "o1", "New", 100m, 100m, [Data.Payment("p1", "o1", 60m, "MoMo")]))
        };
        var page = Page(api);
        page.RecordedId = "p1";

        await page.OnGetAsync(default);

        Assert.NotNull(page.RecordedPayment);
        Assert.Equal(0m, page.LeftToPay);
        Assert.False(page.ShowForm);
        Assert.True(page.CanPdf); // Unlocked includes PDF receipts
        Assert.StartsWith("https://wa.me/233245550123?text=", page.WhatsAppHref);
        Assert.Contains("Payment%20receipt", page.WhatsAppHref);
    }

    [Fact]
    public async Task Get_Recorded_PdfHidden_WhenPlanHasNoPdfReceipts()
    {
        var api = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { CanPdfReceipts = false }),
            OrderPayments = () => ApiResult<OrderPaymentsDto>.Ok(new OrderPaymentsDto(
                "o1", "New", 100m, 100m, [Data.Payment("p1", "o1", 60m, "MoMo")]))
        };
        var page = Page(api);
        page.RecordedId = "p1";

        await page.OnGetAsync(default);

        Assert.NotNull(page.RecordedPayment);
        Assert.False(page.CanPdf);
        Assert.NotNull(page.WhatsAppHref); // the text receipt costs nothing
    }

    [Fact]
    public async Task Overpaid_ShowsOverpaid_NoRecordForm()
    {
        // WC6: an offline phone paid an order the web had settled — the extra shows as overpaid, never a form.
        var api = new FakeApi
        {
            OrderPayments = () => ApiResult<OrderPaymentsDto>.Ok(new OrderPaymentsDto("o1", "New", 100m, 150m, []))
        };
        var page = Page(api);
        await page.OnGetAsync(default);
        Assert.False(page.ShowForm);

        var details = Pages.With(new DetailsModel(api) { Id = "o1" }, "Owner", "/Orders/Details");
        await details.OnGetAsync(default);
        Assert.Contains("overpaid", details.Payments!.BalanceDisplay);
        Assert.False(details.CanRecordPayment);
    }

    [Fact]
    public async Task OrderDetails_RecordButton_FollowsBalanceAndReadOnly()
    {
        var api = new FakeApi();
        var details = Pages.With(new DetailsModel(api) { Id = "o1" }, "Owner", "/Orders/Details");
        await details.OnGetAsync(default);
        Assert.True(details.CanRecordPayment); // 60 of 100 still left

        var readOnly = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { IsReadOnly = true })
        };
        var blocked = Pages.With(new DetailsModel(readOnly) { Id = "o1" }, "Owner", "/Orders/Details");
        await blocked.OnGetAsync(default);
        Assert.False(blocked.CanRecordPayment);

        var tailorApi = new FakeApi();
        var tailor = Pages.With(new DetailsModel(tailorApi) { Id = "o1" }, "Tailor", "/Orders/Details");
        await tailor.OnGetAsync(default);
        Assert.False(tailor.CanRecordPayment); // tailors never see payments at all
    }
}
