using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Production;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Production;

/// <summary>
/// Full-screen shop TV board (web-production P6). Anonymous; secret is the query token.
/// </summary>
[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class DisplayModel : PageModel
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly INeedleBaseApi _api;

    public DisplayModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)]
    public string? Token { get; set; }

    public ShopDisplayBoardDto? Board { get; private set; }
    public bool SwitchedOff { get; private set; }
    public string SwitchedOffMessage => ShopDisplayRules.SwitchedOffMessage;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        return await LoadAsync(cancellationToken);
    }

    /// <summary>JSON for the 60s poll (same-origin; proxies the Api board).</summary>
    public async Task<IActionResult> OnGetBoardAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Token))
        {
            return new JsonResult(new { off = true, message = ShopDisplayRules.SwitchedOffMessage }, Json);
        }

        var result = await _api.GetShopDisplayBoardAsync(Token.Trim(), cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return new JsonResult(new { off = true, message = result.Message ?? ShopDisplayRules.SwitchedOffMessage }, Json);
        }

        return new JsonResult(new { off = false, board = result.Value }, Json);
    }

    private async Task<IActionResult> LoadAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Token))
        {
            SwitchedOff = true;
            return Page();
        }

        var result = await _api.GetShopDisplayBoardAsync(Token.Trim(), cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            SwitchedOff = true;
            return Page();
        }

        Board = result.Value;
        return Page();
    }
}
