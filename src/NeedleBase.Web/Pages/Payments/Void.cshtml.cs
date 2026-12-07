using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Common;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Payments;

/// <summary>
/// Void one payment (web-plan WC5): a dedicated confirm page reached from the order's payments list and
/// the Payments page. The reason is optional, like on the phone. Voiding keeps the payment on record,
/// struck through, and it stops counting; the Api replays a repeat void instead of erroring, and the
/// customer gets one correction email if they agreed to emails (queued server-side on the save).
/// Owner/Manager only; read-only shops see why they can't.
/// </summary>
public class VoidModel : AppPageModel
{
    public const string ForbiddenMessage = "Only the owner or a manager can void payments.";

    private readonly INeedleBaseApi _api;

    public VoidModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string PaymentId { get; set; } = string.Empty;

    [BindProperty(SupportsGet = true)] public string OrderId { get; set; } = string.Empty;

    [BindProperty, MaxLength(FieldLimits.Notes)] public string? Reason { get; set; }

    /// <summary>Round-tripped "o" timestamp of the payment version the user saw (stale = someone else touched it).</summary>
    [BindProperty, MaxLength(64)] public string? BaseModified { get; set; }

    public OrderDetailDto? Order { get; private set; }
    public PaymentDto? Payment { get; private set; }
    public SubscriptionStatusDto? Status { get; private set; }
    public string? FormError { get; private set; }

    [TempData] public string? Flash { get; set; }

    public bool CanSee => User.CanSeePayments();

    /// <summary>What the plan/paused state says when saving is blocked (null = saving allowed).</summary>
    public string? BlockedMessage => Status is null ? null : WriteAccess.BlockedMessage(Status, User);

    public bool ShowForm => Payment is { IsVoided: false } && BlockedMessage is null;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!CanSee)
        {
            PageError = ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        if (string.IsNullOrWhiteSpace(PaymentId) || string.IsNullOrWhiteSpace(OrderId))
        {
            PageError = "Pick a payment first, then void it.";
            CanRetry = false;
            return Page();
        }

        return await LoadContextAsync(cancellationToken) ?? Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!CanSee)
        {
            PageError = ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        var failure = await LoadContextAsync(cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        if (Payment is null)
        {
            return Page(); // not found: PageError explains
        }

        if (Payment.IsVoided)
        {
            return RedirectToOrder(); // already voided (double submit): the result is the same
        }

        if (BlockedMessage is { } blocked)
        {
            FormError = blocked;
            return Page();
        }

        DateTimeOffset? baseModified = DateTimeOffset.TryParse(BaseModified, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : null;
        var result = await _api.VoidPaymentAsync(PaymentId, new VoidPaymentRequest
        {
            Reason = string.IsNullOrWhiteSpace(Reason) ? null : Reason.Trim(),
            BaseModifiedUtc = baseModified
        }, cancellationToken);
        if (result.IsSuccess)
        {
            Flash = $"Payment of {Payment.AmountDisplay} voided.";
            return RedirectToOrder();
        }

        if (result.Status == HttpStatusCode.Unauthorized)
        {
            return Fail(result)!;
        }

        if (result.Unreachable)
        {
            FormError = NeedleBase.Web.Pages.Customers.CustomerFormModel.OfflineFormMessage;
            return Page();
        }

        if (result.Code == LicenseErrors.ReadOnly)
        {
            FormError = Status is null ? result.Message : WriteAccess.BlockedMessage(Status, User);
            return Page();
        }

        await LoadContextAsync(cancellationToken); // fresh copy for the retry
        FailForm(result);
        FormError = result.Code == StaleUpdate.Code
            ? "This payment was changed on another device. The page now shows the latest version — check it, then try again if you still need to."
            : result.Message;
        PageError = null; // the form alert carries the message; the page banner would repeat it
        return Page();
    }

    private RedirectToPageResult RedirectToOrder() => RedirectToPage("/Orders/Details", new { id = OrderId });

    /// <summary>Order, its payments and the subscription status. Returns a redirect on 401, else null.</summary>
    private async Task<IActionResult?> LoadContextAsync(CancellationToken cancellationToken)
    {
        var statusTask = ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        var orderTask = _api.GetOrderAsync(OrderId, cancellationToken);
        var paymentsTask = _api.GetOrderPaymentsAsync(OrderId, cancellationToken);
        await Task.WhenAll(statusTask, orderTask, paymentsTask);

        Status = await statusTask;
        var order = await orderTask;
        if (!order.IsSuccess)
        {
            if (order.Status == HttpStatusCode.NotFound)
            {
                PageError = "This order wasn't found. It may have been deleted, or it belongs to another business.";
                CanRetry = false;
                return null;
            }

            return Fail(order);
        }

        var payments = await paymentsTask;
        if (!payments.IsSuccess)
        {
            return Fail(payments);
        }

        Order = order.Value;
        Payment = payments.Value!.Payments.FirstOrDefault(p => p.Id == PaymentId);
        Loaded = true;
        if (Payment is null)
        {
            PageError = "This payment wasn't found on this order.";
            CanRetry = false;
            return null;
        }

        BaseModified = Payment.DateModifiedUtc.ToString("o", CultureInfo.InvariantCulture);
        return null;
    }
}
