using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Licensing;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Orders;

/// <summary>
/// Printable job sheet (web-production P5). The screen matches the print layout. The Api's
/// <see cref="JobSheetDto"/> has no phone and no money, so this page cannot show them.
/// </summary>
public class JobSheetModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public JobSheetModel(INeedleBaseApi api)
    {
        _api = api;
    }

    public bool NeedsUpgrade { get; private set; }
    public JobSheetDto? Sheet { get; private set; }

    public async Task<IActionResult> OnGetAsync(string id, CancellationToken cancellationToken)
    {
        var result = await _api.GetJobSheetAsync(id, cancellationToken);
        if (!result.IsSuccess)
        {
            if (result.Code == OfficeToolsRules.NotAllowedCode)
            {
                NeedsUpgrade = true;
                return Page();
            }

            if (result.Code == OrderErrorMessages.OrderNotFound)
            {
                PageError = result.Message;
                CanRetry = false;
                return Page();
            }

            return Fail(result) ?? Page();
        }

        Sheet = result.Value;
        Loaded = true;
        return Page();
    }

    public async Task<IActionResult> OnGetPdfAsync(string id, CancellationToken cancellationToken)
    {
        var path = $"api/orders/{Uri.EscapeDataString(id)}/job-sheet.pdf";
        if (!DownloadedDocument.IsSafeApiPath(path))
        {
            return RedirectToPage("/Orders/Index");
        }

        var result = await _api.DownloadDocumentAsync(path, "job-sheet.pdf", cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return RedirectToPage(new { id });
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }
}
