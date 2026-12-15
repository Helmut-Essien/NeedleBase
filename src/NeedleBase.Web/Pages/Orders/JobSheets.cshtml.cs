using Microsoft.AspNetCore.Mvc;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Orders;

/// <summary>Downloads one PDF for the orders ticked on the list (web-production P5). A GET, so a read-only shop can still print.</summary>
public class JobSheetsModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public JobSheetsModel(INeedleBaseApi api)
    {
        _api = api;
    }

    public async Task<IActionResult> OnGetAsync(string[]? id, CancellationToken cancellationToken)
    {
        var ids = (id ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Take(50).ToList();
        if (ids.Count == 0)
        {
            return RedirectToPage("/Orders/Index");
        }

        var query = string.Join("&", ids.Select(value => "id=" + Uri.EscapeDataString(value.Trim())));
        var result = await _api.DownloadDocumentAsync("api/orders/job-sheets.pdf?" + query, "job-sheets.pdf", cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return RedirectToPage("/Orders/Index");
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }
}
