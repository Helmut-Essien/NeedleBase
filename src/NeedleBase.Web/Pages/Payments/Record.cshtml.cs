using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Receipts;
using NeedleBase.Application.WhatsApp;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Pages.Orders;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Payments;

/// <summary>
/// Record a payment for one order (web-plan WC4): amount prefilled with what's left, method, date
/// (today by default, never in the future) and an optional note. The hidden client id is minted on GET
/// and kept on re-post, so a double submit records the payment once (the Api replays the same id).
/// Owner/Manager only, like everywhere money is touched; the Api enforces the same rules. After a
/// save, the page redirects to its own success state: receipt on WhatsApp, the A5 PDF (Workshop and
/// above) and "Record another". Read-only shops see why they can't record and no form.
/// </summary>
public class RecordModel : AppPageModel
{
    /// <summary>Payments section copy shared with the Api's own refusal (RecordErrorMessages).</summary>
    public const string ForbiddenMessage = "Only the owner or a manager can record payments.";

    private readonly INeedleBaseApi _api;

    public RecordModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string OrderId { get; set; } = string.Empty;

    /// <summary>Set after a successful save (PRG): the success panel keys off the saved payment.</summary>
    [BindProperty(SupportsGet = true)] public string? RecordedId { get; set; }

    /// <summary>Client ULID for the payment (minted on GET, kept across re-posts and retries).</summary>
    [BindProperty] public string ClientId { get; set; } = string.Empty;

    [BindProperty, MaxLength(32)] public string AmountText { get; set; } = string.Empty;

    [BindProperty, MaxLength(32)] public string Method { get; set; } = PaymentMethod.Cash;

    /// <summary>yyyy-MM-dd. Today by default; earlier is fine, later is refused.</summary>
    [BindProperty, MaxLength(10)] public string DateText { get; set; } = string.Empty;

    [BindProperty, MaxLength(500)] public string? Note { get; set; }

    public OrderDetailDto? Order { get; private set; }
    public OrderPaymentsDto? Payments { get; private set; }

    /// <summary>The saved payment once the success state is showing (null = show the form).</summary>
    public PaymentDto? RecordedPayment { get; private set; }

    /// <summary>The shop's subscription (PDF receipt button, read-only gate); null when it didn't load.</summary>
    public SubscriptionStatusDto? Status { get; private set; }

    public string? FormError { get; private set; }

    [TempData] public string? Notice { get; set; }

    public bool CanSee => User.CanSeePayments();

    /// <summary>What the plan/paused state says when saving is blocked (null = saving allowed).</summary>
    public string? BlockedMessage => Status is null ? null : WriteAccess.BlockedMessage(Status, User);

    public bool CanPdf => Status?.CanPdfReceipts == true;

    public decimal LeftToPay => Payments?.Balance ?? 0m;

    public bool ShowForm => Order is not null && Payments is not null && RecordedPayment is null &&
        CanSee && BlockedMessage is null && Order.Status != OrderStatus.Cancelled && Payments.Balance > 0m;

    /// <summary>WhatsApp receipt (the shared receipt text); null when the customer's number can't open WhatsApp.</summary>
    public string? WhatsAppHref => RecordedPayment is null || Order is null || Payments is null
        ? null
        // BusinessPhone is null: the website doesn't know the shop's number; the phone receipt includes it.
        : WhatsAppLinks.Url(Order.CustomerPhone, PaymentReceiptShare.ToShareText(new PaymentReceiptShareModel(
            string.IsNullOrWhiteSpace(User.BusinessName()) ? "NeedleBase" : User.BusinessName()!,
            null,
            Order.CustomerName,
            Order.DisplayRef,
            Money.Date(RecordedPayment.RecordedAtUtc),
            RecordedPayment.AmountDisplay,
            RecordedPayment.MethodDisplay,
            RecordedPayment.IsVoided,
            Money.Format(Order.TotalAmount),
            Money.Format(Payments.PaidAmount),
            PaymentReceiptShare.BalanceLine(Order.TotalAmount, Payments.PaidAmount, Order.Status == OrderStatus.Cancelled),
            IsPending: false,
            Order.Lines.Select(l => PaymentReceiptLine.From(l.GarmentTemplate, l.Quantity, l.UnitPrice)).ToList(),
            Order.Status == OrderStatus.Cancelled)));

    public IReadOnlyList<string> Methods => PaymentMethod.All;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(Notice))
        {
            FormError = Notice;
        }

        if (!CanSee)
        {
            PageError = ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        if (string.IsNullOrWhiteSpace(OrderId))
        {
            PageError = "Pick an order first, then record the payment.";
            CanRetry = false;
            return Page();
        }

        var failure = await LoadContextAsync(cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        if (Order is null || Payments is null)
        {
            return Page(); // order not found: PageError explains
        }

        if (RecordedPayment is null)
        {
            ClientId = ClientIds.New();
            if (LeftToPay > 0m)
            {
                AmountText = LeftToPay.ToString("0.00", CultureInfo.InvariantCulture);
            }

            DateText = BusinessTime.Today(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!CanSee)
        {
            PageError = ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        ClientId = ClientIds.KeepOrNew(ClientId);
        var failure = await LoadContextAsync(cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        if (Order is null || Payments is null)
        {
            return Page(); // order not found: PageError explains
        }

        if (BlockedMessage is { } blocked)
        {
            FormError = blocked;
            return Page();
        }

        if (Order!.Status == OrderStatus.Cancelled)
        {
            FormError = "This order was cancelled, so payments can't be recorded on it.";
            return Page();
        }

        if (Payments!.Balance <= 0m)
        {
            FormError = "This order is already paid in full.";
            return Page();
        }

        var amount = EditModel.ParseMoney(AmountText);
        if (amount is null or <= 0m)
        {
            ModelState.AddModelError(nameof(AmountText), "Enter the amount as a number, e.g. 200 or 150.50.");
        }
        else if (amount > Payments.Balance)
        {
            ModelState.AddModelError(nameof(AmountText),
                $"That's more than the {Money.Format(Payments.Balance)} left to pay on this order.");
        }

        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        DateOnly date = default;
        if (!DateOnly.TryParseExact(DateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            ModelState.AddModelError(nameof(DateText), "Pick the payment date.");
        }
        else if (date > today)
        {
            ModelState.AddModelError(nameof(DateText), "The payment date can't be in the future.");
        }
        else if (date < new DateOnly(2020, 1, 1))
        {
            ModelState.AddModelError(nameof(DateText), "The payment date looks too far in the past. Check the date.");
        }

        if (!PaymentMethod.All.Contains(Method))
        {
            ModelState.AddModelError(nameof(Method), "Choose how the customer paid.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        // A payment made today carries the real time (a future noon would be refused); a backdated one is dated midday.
        var recordedAt = date == today
            ? DateTimeOffset.UtcNow
            : new DateTimeOffset(date.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        var result = await _api.RecordPaymentAsync(OrderId, new RecordPaymentRequest
        {
            Id = ClientId,
            Amount = amount!.Value,
            Method = Method,
            Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
            RecordedAtUtc = recordedAt
        }, cancellationToken);
        if (result.IsSuccess)
        {
            return RedirectToPage(new { OrderId, RecordedId = result.Value!.Id });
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

        if (result.Code == NeedleBase.Application.Licensing.LicenseErrors.ReadOnly)
        {
            FormError = Status is null ? result.Message : WriteAccess.BlockedMessage(Status, User);
            return Page();
        }

        FailForm(result);
        FormError = result.Message;
        PageError = null; // the form alert carries the message; the page banner would repeat it
        // The Api keys the amount error "Amount"; the form field is AmountText.
        if (result.Problem?.FieldError("Amount") is { } amountError)
        {
            ModelState.AddModelError(nameof(AmountText), amountError);
        }

        return Page();
    }

    /// <summary>The A5 receipt PDF (Workshop and above; the Api gates the plan). Failures return to the success state.</summary>
    public async Task<IActionResult> OnGetReceiptAsync(string paymentId, CancellationToken cancellationToken)
    {
        if (!CanSee)
        {
            return Forbid();
        }

        var result = await _api.DownloadDocumentAsync(
            $"api/payments/{Uri.EscapeDataString(paymentId)}/receipt.pdf", "receipt.pdf", cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            Notice = result.Message;
            return RedirectToPage(new { OrderId, RecordedId = paymentId });
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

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
        Payments = payments.Value;
        Loaded = true;
        if (!string.IsNullOrWhiteSpace(RecordedId))
        {
            RecordedPayment = Payments!.Payments.FirstOrDefault(p => p.Id == RecordedId);
        }

        return null;
    }
}
