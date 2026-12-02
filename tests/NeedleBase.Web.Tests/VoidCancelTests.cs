using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Pages.Orders;
using NeedleBase.Web.Pages.Payments;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>
/// WC5: the void-payment confirm page (role/read-only gates, stale guard, double-submit safety) and the
/// order-details Cancel confirm (Cancelled leaves the status picker; tick required; repeat submit is
/// explained, not an error).
/// </summary>
public class VoidCancelTests
{
    private static OrderPaymentsDto Money(params PaymentDto[] payments) =>
        new("o1", "New", 100m, 40m, payments);

    private static VoidModel VoidPage(FakeApi api, string? role = "Owner")
    {
        var page = new VoidModel(api) { PaymentId = "p1", OrderId = "o1" };
        return Pages.With(page, role, "/Payments/Void", "?paymentId=p1&orderId=o1");
    }

    private static FakeApi ApiWithPayment(bool voided = false) => new()
    {
        OrderPayments = () => ApiResult<OrderPaymentsDto>.Ok(Money(
            Data.Payment("p1", "o1", 40m, "Cash") with { IsVoided = voided, VoidReason = voided ? "Wrong amount" : null }))
    };

    [Fact]
    public async Task VoidGet_ShowsPaymentAndConfirm()
    {
        var page = VoidPage(ApiWithPayment());

        var result = await page.OnGetAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.True(page.ShowForm);
        Assert.Equal(40m, page.Payment!.Amount);
        Assert.False(string.IsNullOrWhiteSpace(page.BaseModified));
    }

    [Fact]
    public async Task VoidGet_TailorForbidden_AlreadyVoidedHidesForm()
    {
        var tailor = VoidPage(ApiWithPayment(), "Tailor");
        await tailor.OnGetAsync(default);
        Assert.Equal(VoidModel.ForbiddenMessage, tailor.PageError);
        Assert.False(tailor.ShowForm);

        var done = VoidPage(ApiWithPayment(voided: true));
        await done.OnGetAsync(default);
        Assert.False(done.ShowForm);
        Assert.NotNull(done.Payment);
    }

    [Fact]
    public async Task VoidGet_PaymentNotOnOrder_Explains()
    {
        var page = VoidPage(new FakeApi()); // default payments list is empty
        await page.OnGetAsync(default);
        Assert.Contains("wasn't found", page.PageError);
        Assert.False(page.ShowForm);
    }

    [Fact]
    public async Task VoidPost_Voids_RedirectsToOrder_WithFlash()
    {
        var api = ApiWithPayment();
        VoidPaymentRequest? sent = null;
        api.VoidPayment = (id, r) => { sent = r; return ApiResult<PaymentDto>.Ok(Data.Payment(id) with { IsVoided = true, VoidReason = r.Reason }); };
        var page = VoidPage(api);
        page.Reason = "  Wrong amount ";

        var result = await page.OnPostAsync(default);

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("/Orders/Details", redirect.PageName);
        Assert.Equal("o1", redirect.RouteValues!["id"]);
        Assert.Equal("Payment of GH₵ 40.00 voided.", page.Flash);
        Assert.NotNull(sent);
        Assert.Equal("Wrong amount", sent!.Reason);
        Assert.NotNull(sent.BaseModifiedUtc); // stale guard round-trips
    }

    [Fact]
    public async Task VoidPost_OptionalReason_NullWhenBlank()
    {
        var api = ApiWithPayment();
        VoidPaymentRequest? sent = null;
        api.VoidPayment = (id, r) => { sent = r; return ApiResult<PaymentDto>.Ok(Data.Payment(id) with { IsVoided = true }); };
        var page = VoidPage(api);
        page.Reason = "   ";

        await page.OnPostAsync(default);

        Assert.NotNull(sent);
        Assert.Null(sent!.Reason);
    }

    [Fact]
    public async Task VoidPost_ReadOnly_Blocked_NothingSent()
    {
        var api = ApiWithPayment();
        api.Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { IsReadOnly = true });
        var calls = 0;
        api.VoidPayment = (id, r) => { calls++; return ApiResult<PaymentDto>.Ok(Data.Payment(id)); };
        var page = VoidPage(api);

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.False(string.IsNullOrWhiteSpace(page.FormError));
        Assert.Equal(0, calls);
        Assert.False(page.ShowForm);
    }

    [Fact]
    public async Task VoidPost_Stale_GetsFriendlyConflictCopy()
    {
        // WC6: a phone changed the payment first — the web explains in the plan's words, not raw Api text.
        var api = ApiWithPayment();
        api.VoidPayment = (_, _) => ApiResult<PaymentDto>.Fail(new ApiProblem(
            409, "STALE_UPDATE", null, "Changed by someone else since you opened it.", new Dictionary<string, string[]>()));
        var page = VoidPage(api);

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Contains("changed on another device", page.FormError);
        Assert.Contains("latest version", page.FormError);
        Assert.Null(page.PageError); // no duplicate banner
    }

    [Fact]
    public async Task VoidPost_ApiFailure_KeepsPage_WithMessage()
    {
        var api = ApiWithPayment();
        api.VoidPayment = (_, _) => ApiResult<PaymentDto>.Fail(new ApiProblem(
            400, "PAYMENT_INVALID", null, "Check the amount and how the customer paid.", new Dictionary<string, string[]>()));
        var page = VoidPage(api);

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Check the amount and how the customer paid.", page.FormError);
        Assert.Null(page.PageError); // no duplicate banner
    }

    [Fact]
    public async Task StatusPicker_NoLongerOffersCancelled()
    {
        var api = new FakeApi();
        var page = Pages.With(new DetailsModel(api) { Id = "o1" }, "Owner", "/Orders/Details");

        await page.OnGetAsync(default);

        Assert.DoesNotContain(OrderStatus.Cancelled, page.StatusChoices);
        Assert.Contains("Sewing", page.StatusChoices);
        Assert.True(page.CanCancelOrder);
    }

    [Fact]
    public async Task Cancel_NeedsTick_ThenCancelsAndRedirects()
    {
        var api = new FakeApi();
        var page = Pages.With(new DetailsModel(api) { Id = "o1" }, "Owner", "/Orders/Details");
        await page.OnGetAsync(default);

        var noTick = await page.OnPostCancelAsync(default);
        Assert.IsType<PageResult>(noTick);
        Assert.Equal(DetailsModel.CancelConfirmMessage, page.CancelError);
        Assert.DoesNotContain("status", api.Calls); // nothing sent yet

        page.ConfirmCancel = true;
        var result = await page.OnPostCancelAsync(default);

        Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal(OrderStatus.Cancelled, api.LastUpdate!.Status);
        Assert.Equal("Order #ORD-1 cancelled.", page.Flash);
    }

    [Fact]
    public async Task Cancel_NotOffered_WhenTerminalOrNotYours()
    {
        var collected = Pages.With(new DetailsModel(new FakeApi
        {
            Order = id => ApiResult<OrderDetailDto>.Ok(Data.Detail(id, OrderStatus.Collected))
        })
        { Id = "o1" }, "Owner", "/Orders/Details");
        await collected.OnGetAsync(default);
        Assert.False(collected.CanCancelOrder);

        var tailor = Pages.With(new DetailsModel(new FakeApi
        {
            Order = id => ApiResult<OrderDetailDto>.Ok(Data.Detail(id, "New", assignee: "someone-else"))
        })
        { Id = "o1" }, "Tailor", "/Orders/Details");
        await tailor.OnGetAsync(default);
        Assert.False(tailor.CanCancelOrder);
    }

    [Fact]
    public async Task Cancel_DoubleSubmit_SaysAlreadyCancelled()
    {
        // The cancel landed (from the first submit or someone else); the retry fails stale,
        // the reload shows Cancelled, and the page says so instead of showing an error.
        var api = new FakeApi
        {
            UpdateStatus = (_, _) => ApiResult<OrderDetailDto>.Fail(new ApiProblem(
                409, "STALE_UPDATE", null, "Changed.", new Dictionary<string, string[]>())),
            Order = id => ApiResult<OrderDetailDto>.Ok(Data.Detail(id, OrderStatus.Cancelled))
        };
        var page = Pages.With(new DetailsModel(api) { Id = "o1" }, "Owner", "/Orders/Details");
        page.ConfirmCancel = true;

        var result = await page.OnPostCancelAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal("This order is cancelled.", page.StatusMessage);
        Assert.Null(page.CancelError);
    }
}
