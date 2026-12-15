using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Production;
using NeedleBase.Domain.Entities;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Settings;

/// <summary>
/// Create and revoke shop-display TV links (web-production P6). Owner/Manager; Production <c>ShopDisplay</c>.
/// </summary>
public class ShopDisplayModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public ShopDisplayModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty]
    public string? Name { get; set; }

    [TempData] public string? Flash { get; set; }
    [TempData] public string? CreatedToken { get; set; }
    [TempData] public string? CreatedName { get; set; }
    [TempData] public string? CreatedPath { get; set; }

    public string? FlashMessage { get; private set; }
    public string? ActionError { get; private set; }
    public bool NeedsUpgrade { get; private set; }
    public bool IsReadOnly { get; private set; }
    public IReadOnlyList<DisplayTokenDto> Tokens { get; private set; } = [];
    public string? OneTimeUrl { get; private set; }
    public string? OneTimeName { get; private set; }
    public bool AtCap => Tokens.Count >= DisplayToken.MaxActivePerShop;
    public bool CanCreate => Loaded && !NeedsUpgrade && !IsReadOnly && !AtCap;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        FlashMessage = Flash;
        RememberOneTime();
        return await LoadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        if (!ShopDisplayRules.CanManage(User.Role()))
        {
            PageError = ShopDisplayRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        var status = await StatusAsync(cancellationToken);
        if (status is not { CanShopDisplay: true })
        {
            NeedsUpgrade = true;
            return Page();
        }

        if (status.IsReadOnly)
        {
            ActionError = NeedleBase.Application.Licensing.LicenseErrors.ReadOnlyMessageFor(User.Role());
            return await LoadAsync(cancellationToken);
        }

        var result = await _api.CreateDisplayTokenAsync(
            new CreateDisplayTokenRequest { Name = Name }, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            ActionError = result.Message ?? "Couldn't create the display link.";
            return await LoadAsync(cancellationToken);
        }

        Flash = "Display link created.";
        CreatedToken = result.Value.Token;
        CreatedName = result.Value.Name;
        CreatedPath = result.Value.UrlPath;
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRevokeAsync(string id, CancellationToken cancellationToken)
    {
        if (!ShopDisplayRules.CanManage(User.Role()))
        {
            PageError = ShopDisplayRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        var result = await _api.RevokeDisplayTokenAsync(id, cancellationToken);
        if (!result.IsSuccess)
        {
            ActionError = result.Message ?? "Couldn't switch off that display.";
            return await LoadAsync(cancellationToken);
        }

        Flash = "Display switched off.";
        return RedirectToPage();
    }

    private async Task<IActionResult> LoadAsync(CancellationToken cancellationToken)
    {
        if (!ShopDisplayRules.CanManage(User.Role()))
        {
            PageError = ShopDisplayRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        var status = await StatusAsync(cancellationToken);
        IsReadOnly = status?.IsReadOnly == true;
        if (status is not { CanShopDisplay: true })
        {
            NeedsUpgrade = true;
            Loaded = true;
            return Page();
        }

        var list = await _api.ListDisplayTokensAsync(cancellationToken);
        if (!list.IsSuccess)
        {
            return Fail(list) ?? Page();
        }

        Tokens = list.Value ?? [];
        Loaded = true;
        return Page();
    }

    private void RememberOneTime()
    {
        if (string.IsNullOrEmpty(CreatedToken) || string.IsNullOrEmpty(CreatedPath))
        {
            return;
        }

        OneTimeName = CreatedName;
        var path = CreatedPath!;
        OneTimeUrl = $"{Request.Scheme}://{Request.Host}{path}";
    }

    private Task<SubscriptionStatusDto?> StatusAsync(CancellationToken cancellationToken) =>
        ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
}
