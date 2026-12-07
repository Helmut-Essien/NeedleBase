using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Api.Http;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Production;

namespace NeedleBase.Api.Controllers;

/// <summary>
/// Production calendar, workload and job sheets (web-production P3–P5). All reads, so a lapsed shop can
/// still view and print. Shop display is not here.
/// </summary>
[ApiController]
[Authorize(Policy = "RequireStaff")]
[Route("api/production")]
public sealed class ProductionController : ControllerBase
{
    private readonly IProductionService _production;
    private readonly IAuditLog _audit;
    private readonly ICurrentUser _currentUser;

    public ProductionController(IProductionService production, IAuditLog audit, ICurrentUser currentUser)
    {
        _production = production;
        _audit = audit;
        _currentUser = currentUser;
    }

    [HttpGet("calendar")]
    [ProducesResponseType(typeof(ProductionCalendarDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Calendar(
        [FromQuery] string? from,
        [FromQuery] string? to,
        [FromQuery] string? who,
        CancellationToken cancellationToken)
    {
        if (!TryRange(from, to, out var fromDay, out var toDay))
        {
            return RangeInvalid();
        }

        return Map(await _production.CalendarAsync(fromDay, toDay, who, cancellationToken));
    }

    [HttpGet("workload")]
    [ProducesResponseType(typeof(ProductionWorkloadDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Workload(
        [FromQuery] string? from,
        [FromQuery] int days = ProductionRules.DefaultWorkloadDays,
        CancellationToken cancellationToken = default)
    {
        if (!TryDay(from, out var fromDay))
        {
            return RangeInvalid();
        }

        return Map(await _production.WorkloadAsync(fromDay, days, cancellationToken));
    }

    /// <summary>Job sheets for orders due, fitting, or overdue in the range (at most 50).</summary>
    [HttpGet("job-sheets.pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> WeekJobSheets(
        [FromQuery] string? from,
        [FromQuery] string? to,
        CancellationToken cancellationToken)
    {
        if (!TryRange(from, to, out var fromDay, out var toDay))
        {
            return RangeInvalid();
        }

        return await PdfAsync(await _production.WeekJobSheetsPdfAsync(fromDay, toDay, cancellationToken), cancellationToken);
    }

    [HttpGet("/api/orders/{id}/job-sheet")]
    [ProducesResponseType(typeof(JobSheetDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> JobSheet(string id, CancellationToken cancellationToken) =>
        Map(await _production.JobSheetAsync(id, cancellationToken));

    [HttpGet("/api/orders/{id}/job-sheet.pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> JobSheetPdf(string id, CancellationToken cancellationToken) =>
        await PdfAsync(await _production.JobSheetsPdfAsync([id], cancellationToken), cancellationToken);

    /// <summary>One PDF, one page per order. A GET so a read-only shop can still print. At most 50 ids.</summary>
    [HttpGet("/api/orders/job-sheets.pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> JobSheetsPdf([FromQuery] List<string>? id, CancellationToken cancellationToken) =>
        await PdfAsync(await _production.JobSheetsPdfAsync(id, cancellationToken), cancellationToken);

    private async Task<IActionResult> PdfAsync(ProductionCall<ProductionPdf> result, CancellationToken cancellationToken)
    {
        if (!result.IsSuccess || result.Value is null)
        {
            return Problem(result);
        }

        if (result.Truncated)
        {
            Response.Headers[DocumentFiles.TruncatedHeader] = "true";
        }

        await DocumentAudit.LogAsync(_audit, AuditActions.PdfDownloaded, "job sheet", null,
            _currentUser.BusinessId, _currentUser.UserId, cancellationToken);
        return DocumentResponses.Pdf(result.Value.Bytes, result.Value.FileName);
    }

    private IActionResult Map<T>(ProductionCall<T> result) where T : class =>
        result.IsSuccess ? Ok(result.Value) : Problem(result);

    private ObjectResult Problem<T>(ProductionCall<T> result) where T : class
    {
        var role = User.FindFirstValue(ClaimTypes.Role);
        return result.Error switch
        {
            OfficeToolsRules.NotAllowedCode => ApiProblems.OfficeToolsNotAllowed(HttpContext, role),
            ProductionRules.WorkloadForbiddenCode => ApiProblems.Create(
                HttpContext, StatusCodes.Status403Forbidden, ProductionRules.WorkloadForbiddenCode, "Not allowed", result.Message),
            OrderErrorMessages.OrderNotFound => ApiProblems.Create(
                HttpContext, StatusCodes.Status404NotFound, OrderErrorMessages.OrderNotFound, "Not found", result.Message),
            _ => ApiProblems.Create(
                HttpContext, StatusCodes.Status400BadRequest, result.Error ?? OrderErrorMessages.Validation, "Check the dates", result.Message)
        };
    }

    private ObjectResult RangeInvalid() =>
        ApiProblems.Create(HttpContext, StatusCodes.Status400BadRequest, OrderErrorMessages.Validation, "Check the dates", ProductionRules.RangeInvalidMessage);

    private static bool TryRange(string? from, string? to, out DateOnly fromDay, out DateOnly toDay)
    {
        var fromOk = TryDay(from, out fromDay);
        var toOk = TryDay(to, out toDay);
        return fromOk && toOk;
    }

    private static bool TryDay(string? text, out DateOnly day)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            day = BusinessTime.Today(DateTimeOffset.UtcNow);
            return true;
        }

        return DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    }
}
