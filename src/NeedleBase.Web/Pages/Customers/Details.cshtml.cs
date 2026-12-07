using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.WhatsApp;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>
/// Customer page (web-plan WC2 minimal; the fuller C2 history/regulars view comes with the Customers group).
/// Contact details and message choices, with the way into Edit, orders and the statement.
/// </summary>
public class DetailsModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public DetailsModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string Id { get; set; } = string.Empty;

    [TempData] public string? Flash { get; set; }
    public string? FlashMessage { get; private set; }

    public CustomerDetailDto? Customer { get; private set; }
    public CustomerEmailConsentDto? EmailConsent { get; private set; }
    public WhatsAppConsentDto? WhatsAppConsent { get; private set; }

    /// <summary>False while the shop is read-only (no Edit button; the Api refuses writes too).</summary>
    public bool CanEdit { get; private set; }

    public string EmailUpdatesText => EmailConsent switch
    {
        null => "Unknown (connect to check).",
        { HasEmail: false } => "No email on file, so nothing can be sent.",
        { OptedIn: true } => "On — order updates and receipts by email.",
        _ => "Off — the customer hasn't agreed to emails."
    };

    public string WhatsAppText => WhatsAppConsent switch
    {
        null => "Unknown (connect to check).",
        { OptedIn: true } => "On — the customer agreed to order updates on WhatsApp.",
        _ => "Off — ask the customer before turning it on."
    };

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        FlashMessage = Flash;

        var customer = await _api.GetCustomerAsync(Id, cancellationToken);
        if (!customer.IsSuccess)
        {
            return Fail(customer) ?? Page();
        }

        Customer = customer.Value;

        // Consents and the licence status don't depend on each other: run them together.
        var emailTask = _api.GetEmailConsentAsync(Id, cancellationToken);
        var whatsAppTask = _api.GetWhatsAppConsentAsync(Id, cancellationToken);
        var statusTask = ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        await Task.WhenAll(emailTask, whatsAppTask, statusTask);

        var emailConsent = await emailTask;
        EmailConsent = emailConsent.IsSuccess ? emailConsent.Value : null;
        var whatsAppConsent = await whatsAppTask;
        WhatsAppConsent = whatsAppConsent.IsSuccess ? whatsAppConsent.Value : null;

        CanEdit = WriteAccess.CanWrite(await statusTask);
        Loaded = true;
        return Page();
    }
}
