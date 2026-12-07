using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Domain.Common;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>Edit customer (web-plan WC2). The saved <c>BaseModifiedUtc</c> makes a stale edit a clear conflict,
/// never a silent overwrite; consent choices are sent only when they changed.</summary>
public class EditModel : CustomerFormModel
{
    private readonly INeedleBaseApi _api;

    public EditModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string Id { get; set; } = string.Empty;

    /// <summary>The phone as loaded (format is only re-checked when it changes).</summary>
    [BindProperty] public string? LoadedPhone { get; set; }

    /// <summary>The saved <c>DateModifiedUtc</c> (round-trip "o" format), sent back as the optimistic check.</summary>
    [BindProperty] public string? BaseModified { get; set; }

    [BindProperty] public bool LoadedEmailKnown { get; set; }
    [BindProperty] public bool LoadedEmailOptIn { get; set; }
    [BindProperty] public bool LoadedWhatsAppKnown { get; set; }
    [BindProperty] public bool LoadedWhatsAppOptIn { get; set; }

    [TempData] public string? Flash { get; set; }

    public string BackUrl => DetailsUrl(Id);

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        var customer = await _api.GetCustomerAsync(Id, cancellationToken);
        if (!customer.IsSuccess)
        {
            return Fail(customer) ?? Page();
        }

        var c = customer.Value!;
        Name = c.Name;
        Phone = c.Phone;
        LoadedPhone = c.Phone;
        Email = c.Email;
        Notes = c.Notes;
        BaseModified = c.DateModifiedUtc.ToString("o", CultureInfo.InvariantCulture);

        // Consents and the read-only gate don't depend on each other: run them together.
        var emailTask = _api.GetEmailConsentAsync(Id, cancellationToken);
        var whatsAppTask = _api.GetWhatsAppConsentAsync(Id, cancellationToken);
        var gateTask = GateAsync(_api, cancellationToken);
        await Task.WhenAll(emailTask, whatsAppTask, gateTask);

        var emailConsent = await emailTask;
        if (emailConsent.IsSuccess)
        {
            LoadedEmailKnown = true;
            LoadedEmailOptIn = emailConsent.Value!.OptedIn;
            EmailOptIn = LoadedEmailOptIn;
        }

        var whatsAppConsent = await whatsAppTask;
        if (whatsAppConsent.IsSuccess)
        {
            LoadedWhatsAppKnown = true;
            LoadedWhatsAppOptIn = whatsAppConsent.Value!.OptedIn;
            WhatsAppOptIn = LoadedWhatsAppOptIn;
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!await GateAsync(_api, cancellationToken))
        {
            return Page();
        }

        var phoneChanged = !PhoneNumbers.Same(Phone, LoadedPhone);
        if (!ValidateForm(checkPhoneFormat: phoneChanged))
        {
            return Page();
        }

        if (!SaveAnyway)
        {
            await CheckDuplicatesAsync(_api, excludeId: Id, cancellationToken);
            if (Duplicates.Count > 0)
            {
                return Page();
            }
        }

        var notes = Notes;
        if (!CanNotes)
        {
            // Tailors don't see the notes field: keep what's saved (fresh read; the write is still guarded).
            var fresh = await _api.GetCustomerAsync(Id, cancellationToken);
            if (!fresh.IsSuccess)
            {
                return Fail(fresh) ?? Page();
            }

            notes = fresh.Value!.Notes;
        }

        var result = await _api.UpdateCustomerAsync(Id, new UpdateCustomerRequest
        {
            Name = Name!.Trim(),
            Phone = Phone!.Trim(),
            Email = EmailAddresses.NormalizeOptional(Email),
            Notes = notes?.Trim(),
            BaseModifiedUtc = DateTimeOffset.TryParse(BaseModified, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var baseModified)
                ? baseModified
                : null
        }, cancellationToken);
        if (!result.IsSuccess)
        {
            return FailWrite(result) ?? Page();
        }

        // Send a choice only when it changed — or, when the saved choice couldn't be loaded, when it's ticked on.
        // Tailors never send choices (the Api would refuse them anyway).
        bool? emailChoice = !CanConsents ? null
            : LoadedEmailKnown
                ? EmailOptIn != LoadedEmailOptIn ? EmailOptIn : null
                : EmailOptIn ? true : null;
        bool? whatsAppChoice = !CanConsents ? null
            : LoadedWhatsAppKnown
                ? WhatsAppOptIn != LoadedWhatsAppOptIn ? WhatsAppOptIn : null
                : WhatsAppOptIn ? true : null;
        var consentProblem = await SaveConsentsAsync(_api, Id, emailChoice, whatsAppChoice, cancellationToken);
        Flash = consentProblem is null ? "Customer saved." : $"Customer saved. {consentProblem}";
        return Redirect(DetailsUrl(Id));
    }
}
