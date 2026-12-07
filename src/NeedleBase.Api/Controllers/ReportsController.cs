using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Api.Http;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Reports;
using NeedleBase.Application.Documents;
using NeedleBase.Infrastructure.Reports;

namespace NeedleBase.Api.Controllers;

/// <summary>
/// Profit and monthly reports (plan step 7b). Owner/Manager only (tailor → 403 REPORTS_FORBIDDEN); Workshop,
/// Production, complimentary and keyless shops (Starter / trial / unknown plan → 403 REPORTS_NOT_ALLOWED).
/// GET only, so it keeps working while a shop is read-only.
/// </summary>
[ApiController]
[Authorize(Policy = "RequireStaff")]
[Route("api/reports")]
public sealed class ReportsController : ControllerBase
{
    private readonly MonthlyReportService _reports;
    private readonly RangeReportService _range;
    private readonly ICurrentUser _user;
    private readonly IAuditLog _audit;

    public ReportsController(MonthlyReportService reports, RangeReportService range, ICurrentUser user, IAuditLog audit)
    {
        _reports = reports;
        _range = range;
        _user = user;
        _audit = audit;
    }

    /// <param name="month">Accra calendar month as <c>yyyy-MM</c>; blank = this month.</param>
    /// <param name="cancellationToken">Request aborted.</param>
    [HttpGet("monthly")]
    [ProducesResponseType(typeof(MonthlyReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Monthly([FromQuery] string? month, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_user.BusinessId))
        {
            return ApiProblems.SessionInvalid(HttpContext);
        }

        var (report, error) = await _reports.GetAsync(_user.BusinessId, _user.Role, month, cancellationToken);
        if (report is not null)
        {
            // Money view: same throttled activity row as the payments list (one per person per hour).
            await _audit.WriteAsync(new AuditEntry(AuditActions.PaymentsViewed, "Viewed the monthly report"),
                throttleKey: $"{AuditActions.PaymentsViewed}:{_user.BusinessId}:{_user.UserId}", window: TimeSpan.FromHours(1),
                cancellationToken: cancellationToken);
            return Ok(report);
        }

        return error switch
        {
            ReportRules.ForbiddenCode => ApiProblems.Create(HttpContext, StatusCodes.Status403Forbidden,
                ReportRules.ForbiddenCode, "No access to reports", ReportRules.ForbiddenMessage),
            ReportRules.NotAllowedCode => ApiProblems.Create(HttpContext, StatusCodes.Status403Forbidden,
                ReportRules.NotAllowedCode, "Reports aren't on this plan", ReportRules.NotAllowedMessage),
            ReportRules.MonthInvalidCode => ApiProblems.Create(HttpContext, StatusCodes.Status400BadRequest,
                ReportRules.MonthInvalidCode, "Month not available", ReportRules.MonthInvalidMessage),
            _ => ApiProblems.BusinessNotFound(HttpContext)
        };
    }

    /// <param name="from">Accra start date <c>yyyy-MM-dd</c>.</param>
    /// <param name="to">Accra end date <c>yyyy-MM-dd</c>.</param>
    /// <param name="cancellationToken">Request aborted.</param>
    [HttpGet("range")]
    [ProducesResponseType(typeof(RangeReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Range([FromQuery] string? from, [FromQuery] string? to, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_user.BusinessId))
        {
            return ApiProblems.SessionInvalid(HttpContext);
        }

        var (report, error) = await _range.GetAsync(_user.BusinessId, _user.Role, from, to, cancellationToken);
        if (report is null)
        {
            return RangeProblem(error);
        }

        await _audit.WriteAsync(new AuditEntry(AuditActions.PaymentsViewed, "Viewed a report for " + report.Label),
            throttleKey: $"{AuditActions.PaymentsViewed}:{_user.BusinessId}:{_user.UserId}", window: TimeSpan.FromHours(1),
            cancellationToken: cancellationToken);
        return Ok(report);
    }

    /// <summary>A4 PDF of the same range the JSON report uses.</summary>
    [HttpGet("range.pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RangePdf([FromQuery] string? from, [FromQuery] string? to, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_user.BusinessId))
        {
            return ApiProblems.SessionInvalid(HttpContext);
        }

        var (bytes, name, error) = await _range.PdfAsync(_user.BusinessId, _user.Role, from, to, cancellationToken);
        if (bytes is null || name is null)
        {
            return RangeProblem(error);
        }

        await LogDownloadAsync("PDF", from, to, cancellationToken);
        return DocumentResponses.Pdf(bytes, name);
    }

    /// <summary>ZIP: summary PDF plus payments, expenses, orders and months CSVs. The owner sends it herself.</summary>
    [HttpGet("accountant-pack")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> AccountantPack([FromQuery] string? from, [FromQuery] string? to, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_user.BusinessId))
        {
            return ApiProblems.SessionInvalid(HttpContext);
        }

        var (bytes, name, truncated, error) = await _range.PackAsync(_user.BusinessId, _user.Role, from, to, cancellationToken);
        if (bytes is null || name is null)
        {
            return RangeProblem(error);
        }

        if (truncated)
        {
            Response.Headers[DocumentFiles.TruncatedHeader] = "true";
        }

        await LogDownloadAsync("accountant pack", from, to, cancellationToken);
        return DocumentResponses.Zip(bytes, name);
    }

    private IActionResult RangeProblem(string? error) => error switch
    {
        ReportRules.ForbiddenCode => ApiProblems.Create(HttpContext, StatusCodes.Status403Forbidden,
            ReportRules.ForbiddenCode, "No access to reports", ReportRules.ForbiddenMessage),
        ReportRules.NotAllowedCode => ApiProblems.Create(HttpContext, StatusCodes.Status403Forbidden,
            ReportRules.NotAllowedCode, "Reports aren't on this plan", ReportRules.NotAllowedMessage),
        ReportRules.RangeInvalidCode => ApiProblems.Create(HttpContext, StatusCodes.Status400BadRequest,
            ReportRules.RangeInvalidCode, "Dates not available", ReportRules.RangeInvalidMessage),
        _ => ApiProblems.BusinessNotFound(HttpContext)
    };

    private Task LogDownloadAsync(string kind, string? from, string? to, CancellationToken cancellationToken) =>
        _audit.WriteAsync(
            new AuditEntry(AuditActions.ReportDownloaded, $"Downloaded a report ({kind}) · {from} to {to}"),
            throttleKey: $"{AuditActions.ReportDownloaded}:{kind}:{_user.BusinessId}:{_user.UserId}",
            window: TimeSpan.FromHours(1),
            cancellationToken: cancellationToken);
}
