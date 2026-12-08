using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.WhatsApp;
using NeedleBase.Application.WhatsApp;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>
/// Customer page (C2). Replaces the WC2 contact card: figures, orders, payments and measurements
/// from <c>GET api/customers/{id}/summary</c>. A tailor sees the contact and the orders, with no amounts.
/// </summary>
public class DetailsModel : AppPageModel
{
    private static readonly CultureInfo Ghana = CultureInfo.GetCultureInfo("en-GH");
    private readonly INeedleBaseApi _api;

    public DetailsModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string Id { get; set; } = string.Empty;

    [TempData] public string? Flash { get; set; }
    public string? FlashMessage { get; private set; }

    public CustomerDetailDto? Customer { get; private set; }
    public CustomerSummaryDto? Summary { get; private set; }
    public CustomerEmailConsentDto? EmailConsent { get; private set; }
    public WhatsAppConsentDto? WhatsAppConsent { get; private set; }

    /// <summary>False while the shop is read-only (no New order or Edit; the Api refuses writes too).</summary>
    public bool CanEdit { get; private set; }

    /// <summary>Owner/Manager. Hides amounts, payments, the statement and notes for a tailor.</summary>
    public bool SeeMoney { get; private set; }

    public string? EmailUpdatesText => EmailConsent switch
    {
        null => null,
        { OptedIn: true } => "Email updates: agreed",
        _ => "Email updates: not agreed"
    };

    public string? WhatsAppText => WhatsAppConsent switch
    {
        null => null,
        { OptedIn: true } => "WhatsApp messages: agreed",
        _ => "WhatsApp messages: not agreed"
    };

    public string? CustomerSinceText => Customer is null ? null : $"Customer since {Money.Date(Customer.CreatedAtUtc)}";

    public string? LastVisitText => Summary is null
        ? null
        : Summary.LastVisitDisplay is { } day ? $"Last visit {day}" : "No visit yet.";

    public string? OrdersText => Summary is null ? null : Summary.OrderCount == 1 ? "1 order" : $"{Summary.OrderCount} orders";

    public bool ShowNotes => SeeMoney && !string.IsNullOrWhiteSpace(Customer?.Notes);

    public string? WhatsAppUrl => Customer is null
        ? null
        : WhatsAppLinks.Url(Customer.Phone, Hello());

    /// <summary>
    /// One owing order opens the payment form. Several open Who owes me for this person. None owing uses the newest order.
    /// Hidden on a read-only shop, same as New order (the Record page refuses the write too).
    /// </summary>
    public string? RecordPaymentHref
    {
        get
        {
            if (!SeeMoney || !CanEdit || Customer is null || Summary is null || Summary.Orders.Count == 0)
            {
                return null;
            }

            var owing = Summary.Orders.Where(o => o.Balance > 0).ToList();
            if (owing.Count > 1)
            {
                return "/Money/Owed?customer=" + Uri.EscapeDataString(Customer.Name);
            }

            var orderId = owing.Count == 1 ? owing[0].Id : Summary.Orders[0].Id;
            return "/Payments/Record?orderId=" + Uri.EscapeDataString(orderId);
        }
    }

    public string? MoreOrdersText => Summary is { } s && s.OrderTotal > s.Orders.Count
        ? $"Showing the newest {s.Orders.Count} of {s.OrderTotal}."
        : null;

    public string? MorePaymentsText => SeeMoney && Summary is { } s && s.PaymentTotal > s.Payments.Count
        ? $"Showing the newest {s.Payments.Count} of {s.PaymentTotal}."
        : null;

    public bool OrderOverdue(CustomerSummaryOrderDto order) =>
        OrderStatus.IsOverdue(order.Status, order.DueDate, BusinessTime.Today(DateTimeOffset.UtcNow));

    public static string DueText(DateOnly? due) => due?.ToString("dd MMM yyyy", Ghana) ?? "No due date";

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        FlashMessage = Flash;
        SeeMoney = User.CanSeePayments();

        var customerTask = _api.GetCustomerAsync(Id, cancellationToken);
        var summaryTask = _api.GetCustomerSummaryAsync(Id, cancellationToken);
        var emailTask = _api.GetEmailConsentAsync(Id, cancellationToken);
        var whatsAppTask = _api.GetWhatsAppConsentAsync(Id, cancellationToken);
        var statusTask = ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        await Task.WhenAll(customerTask, summaryTask, emailTask, whatsAppTask, statusTask);

        var customer = await customerTask;
        if (!customer.IsSuccess)
        {
            return Fail(customer) ?? Page();
        }

        var summary = await summaryTask;
        if (!summary.IsSuccess)
        {
            return Fail(summary) ?? Page();
        }

        Customer = customer.Value;
        Summary = summary.Value;
        var emailConsent = await emailTask;
        EmailConsent = emailConsent.IsSuccess ? emailConsent.Value : null;
        var whatsAppConsent = await whatsAppTask;
        WhatsAppConsent = whatsAppConsent.IsSuccess ? whatsAppConsent.Value : null;
        CanEdit = WriteAccess.CanWrite(await statusTask);
        Loaded = true;
        return Page();
    }

    private string Hello()
    {
        var first = NeedleBase.Application.Contracts.Auth.PersonName.FirstName(Customer?.Name);
        var hello = first is null ? "Hello" : $"Hello {first}";
        var shop = string.IsNullOrWhiteSpace(User.BusinessName()) ? "NeedleBase" : User.BusinessName();
        return $"{hello}, this is {shop}.";
    }
}
