using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Common;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>
/// Shared fields and rules for the New/Edit customer forms (web-plan WC2, on the WC1 form pattern). The same
/// checks run here as on the phone and in the Api (strict entry), so the wording can't drift; the Api's answer
/// is still mapped field-by-field as a backstop.
/// </summary>
public abstract class CustomerFormModel : AppPageModel
{
    public const string ConflictMessage =
        "This customer was changed on another device. Reload to see the latest, then try again.";

    public const string OfflineFormMessage =
        "Couldn't reach NeedleBase. Nothing was saved. Check your connection and try again.";

    [BindProperty, MaxLength(FieldLimits.CustomerName)] public string? Name { get; set; }
    [BindProperty, MaxLength(FieldLimits.Phone)] public string? Phone { get; set; }
    [BindProperty, MaxLength(FieldLimits.Email)] public string? Email { get; set; }
    [BindProperty] public string? Notes { get; set; }

    /// <summary>"Agreed to emails" tick (records who and when, like the phone).</summary>
    [BindProperty] public bool EmailOptIn { get; set; }

    /// <summary>WhatsApp opt-in tick (no record = not agreed).</summary>
    [BindProperty] public bool WhatsAppOptIn { get; set; }

    /// <summary>Posted only by the "Save anyway" button on the duplicate-phone warning.</summary>
    [BindProperty] public bool SaveAnyway { get; set; }

    public string? NameError { get; protected set; }
    public string? PhoneError { get; protected set; }
    public string? EmailError { get; protected set; }
    public string? NotesError { get; protected set; }
    public string? FormError { get; protected set; }

    /// <summary>Set when the Api says the record changed elsewhere (409); the form stays for a reload.</summary>
    public string? ConflictError { get; protected set; }

    /// <summary>Why the form isn't offered (read-only shop); null shows the form.</summary>
    public string? BlockedMessage { get; protected set; }

    /// <summary>Existing customers with the same number (duplicate warning; non-blocking).</summary>
    public IReadOnlyList<CustomerListItemDto> Duplicates { get; protected set; } = [];

    public bool ShowForm => Loaded && BlockedMessage is null;

    /// <summary>Notes are an Owner/Manager field; Tailors keep the saved notes untouched.</summary>
    public bool CanNotes => User.Role() is "Owner" or "Manager";

    /// <summary>Consent choices are recorded by Owner/Manager only (both consent endpoints refuse Tailors),
    /// so Tailors don't see the ticks — same rule as the phone's consent gate.</summary>
    public bool CanConsents => User.Role() is "Owner" or "Manager";

    protected static string DetailsUrl(string customerId) => $"/Customers/Details/{Uri.EscapeDataString(customerId)}";

    /// <summary>Read-only gate (cached licence status, shared with the banner). True when the form may be used.</summary>
    protected async Task<bool> GateAsync(INeedleBaseApi api, CancellationToken cancellationToken)
    {
        var status = await ExpenseWeb.StatusAsync(HttpContext, api, cancellationToken);
        BlockedMessage = WriteAccess.BlockedMessage(status, User);
        Loaded = true;
        return BlockedMessage is null;
    }

    /// <summary>Same entry rules as the Api. Phone format is checked only for a new or changed number, so an
    /// old customer's details stay editable (the phone does the same).</summary>
    protected bool ValidateForm(bool checkPhoneFormat)
    {
        NameError = string.IsNullOrWhiteSpace(Name)
            ? "Name is required."
            : Name.Trim().Length > FieldLimits.CustomerName ? "Name is too long." : null;
        PhoneError = string.IsNullOrWhiteSpace(Phone)
            ? "Phone is required."
            : Phone.Trim().Length > FieldLimits.Phone ? "Phone is too long."
            : checkPhoneFormat ? PhoneNumbers.Check(Phone) : null;
        EmailError = EmailAddresses.CheckOptional(Email);
        NotesError = CanNotes && (Notes ?? string.Empty).Length > FieldLimits.Notes
            ? $"Notes must be at most {FieldLimits.Notes:N0} characters."
            : null;

        var bad = new List<string>();
        if (NameError is not null) bad.Add("name");
        if (PhoneError is not null) bad.Add("phone");
        if (EmailError is not null) bad.Add("email");
        if (NotesError is not null) bad.Add("notes");
        FormError = bad.Count == 0 ? null : $"Check the {string.Join(", ", bad)}.";
        return bad.Count == 0;
    }

    /// <summary>Fills <see cref="Duplicates"/> when another customer already has this number. Best effort: a
    /// failed check never blocks saving (the endpoint exists only for the warning).</summary>
    protected async Task CheckDuplicatesAsync(INeedleBaseApi api, string? excludeId, CancellationToken cancellationToken)
    {
        Duplicates = [];
        if (string.IsNullOrWhiteSpace(Phone))
        {
            return;
        }

        var matches = await api.FindCustomersByPhoneAsync(Phone.Trim(), excludeId, cancellationToken);
        if (matches.IsSuccess && matches.Value is not null)
        {
            Duplicates = matches.Value;
        }
    }

    /// <summary>
    /// Maps a failed create/update onto the form. Returns a redirect for 401 (via <see cref="AppPageModel.Fail{T}"/>),
    /// otherwise null with the messages set.
    /// </summary>
    protected IActionResult? FailWrite<T>(ApiResult<T> result)
    {
        if (result.Status == System.Net.HttpStatusCode.Unauthorized)
        {
            return Fail(result);
        }

        if (result.Unreachable)
        {
            FormError = OfflineFormMessage;
            return null;
        }

        if (result.Code == LicenseErrors.ReadOnly)
        {
            FormError = LicenseErrors.ReadOnlyMessageFor(User.Role());
            return null;
        }

        if (result.Code == NeedleBase.Application.Common.StaleUpdate.Code)
        {
            ConflictError = ConflictMessage;
            FormError = ConflictMessage;
            return null;
        }

        if (result.Problem is { } problem)
        {
            NameError ??= problem.FieldError("Name");
            PhoneError ??= problem.FieldError("Phone");
            EmailError ??= problem.FieldError("Email");
            NotesError ??= problem.FieldError("Notes");
        }

        FormError ??= result.Message;
        return null;
    }

    /// <summary>
    /// Records the consent choices after the customer saves (null = leave as-is). Returns a sentence to add to
    /// the success message when a choice couldn't be recorded, otherwise null.
    /// </summary>
    protected async Task<string?> SaveConsentsAsync(
        INeedleBaseApi api, string customerId, bool? email, bool? whatsApp, CancellationToken cancellationToken)
    {
        var failed = false;
        if (email is { } e)
        {
            var r = await api.SetEmailConsentAsync(customerId, e, cancellationToken);
            failed |= !r.IsSuccess && r.Status != System.Net.HttpStatusCode.Unauthorized;
        }

        if (whatsApp is { } w)
        {
            var r = await api.SetWhatsAppConsentAsync(customerId, w, cancellationToken);
            failed |= !r.IsSuccess && r.Status != System.Net.HttpStatusCode.Unauthorized;
        }

        return failed ? "The email or WhatsApp choice couldn't be recorded — set it from the customer's page." : null;
    }
}
