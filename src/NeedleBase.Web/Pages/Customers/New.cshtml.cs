using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Domain.Common;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>New customer (web-plan WC2). The hidden client id makes a double submit save one customer.</summary>
public class NewModel : CustomerFormModel
{
    private readonly INeedleBaseApi _api;

    public NewModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty] public string? ClientId { get; set; }

    [TempData] public string? Flash { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        ClientId = ClientIds.New();
        await GateAsync(_api, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ClientId = ClientIds.KeepOrNew(ClientId);
        if (!await GateAsync(_api, cancellationToken))
        {
            return Page();
        }

        if (!ValidateForm(checkPhoneFormat: true))
        {
            return Page();
        }

        if (!SaveAnyway)
        {
            await CheckDuplicatesAsync(_api, excludeId: null, cancellationToken);
            if (Duplicates.Count > 0)
            {
                return Page();
            }
        }

        var result = await _api.CreateCustomerAsync(new CreateCustomerRequest
        {
            Id = ClientId,
            Name = Name!.Trim(),
            Phone = Phone!.Trim(),
            Email = EmailAddresses.NormalizeOptional(Email),
            Notes = CanNotes ? Notes?.Trim() : null
        }, cancellationToken);
        if (!result.IsSuccess)
        {
            return FailWrite(result) ?? Page();
        }

        var customerId = result.Value!.Id;
        var consentProblem = await SaveConsentsAsync(
            _api, customerId,
            CanConsents && EmailOptIn ? true : null,
            CanConsents && WhatsAppOptIn ? true : null,
            cancellationToken);
        Flash = consentProblem is null ? "Customer saved." : $"Customer saved. {consentProblem}";
        return Redirect(DetailsUrl(customerId));
    }
}
