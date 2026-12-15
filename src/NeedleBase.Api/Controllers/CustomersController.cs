using System.Security.Claims;
using NeedleBase.Api.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Customers;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Licensing;

namespace NeedleBase.Api.Controllers;

[ApiController]
[Authorize(Policy = "RequireStaff")]
[Route("api/customers")]
public sealed class CustomersController : ControllerBase
{
    /// <summary>CSV row cap. Tests lower it; production stays on <see cref="CsvWriter.DefaultMaxRows"/>.</summary>
    public static int CsvMaxRows { get; set; } = CsvWriter.DefaultMaxRows;

    private readonly ICustomerService _customers;
    private readonly IAuditLog _audit;
    private readonly ICurrentUser _currentUser;

    public CustomersController(ICustomerService customers, IAuditLog audit, ICurrentUser currentUser)
    {
        _customers = customers;
        _audit = audit;
        _currentUser = currentUser;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PaginatedResponse<CustomerListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PaginatedResponse<CustomerListItemDto>>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PaginationDefaults.DefaultPageSize,
        [FromQuery] string? search = null,
        [FromQuery] string? sort = null,
        [FromQuery] bool owes = false,
        [FromQuery] bool activeOrder = false,
        CancellationToken cancellationToken = default)
    {
        var result = await _customers.ListAsync(page, pageSize, search, sort, owes, activeOrder, cancellationToken);
        if (result.ErrorCode == OfficeToolsRules.NotAllowedCode)
        {
            return ApiProblems.OfficeToolsNotAllowed(HttpContext, User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value);
        }

        if (result.ErrorCode is not null)
        {
            return ApiProblems.Create(
                HttpContext,
                StatusCodes.Status400BadRequest,
                RecordErrorMessages.Validation,
                "Check the sort",
                "Choose name, last visit, amount spent or amount owed.");
        }

        return Ok(result.Page);
    }

    /// <summary>Regulars, or customers not seen lately (C3). Owner/Manager and Workshop office tools.</summary>
    [HttpGet("insights")]
    [ProducesResponseType(typeof(PaginatedResponse<CustomerInsightRowDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PaginatedResponse<CustomerInsightRowDto>>> Insights(
        [FromQuery] string? kind = null,
        [FromQuery] int? days = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PaginationDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await _customers.InsightsAsync(kind, days, page, pageSize, cancellationToken);
        if (InsightsError(result) is { } problem)
        {
            return problem;
        }

        return Ok(result.Page);
    }

    /// <summary>
    /// The same list as a CSV (C3): the whole list, not one page. A lapsed shop can still download (this is a GET).
    /// </summary>
    [HttpGet("/api/customers/insights.csv")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> InsightsCsv(
        [FromQuery] string? kind = null,
        [FromQuery] int? days = null,
        CancellationToken cancellationToken = default)
    {
        var maxRows = CsvMaxRows;
        var result = await _customers.InsightsExportAsync(kind, days, maxRows, cancellationToken);
        if (InsightsError(result) is { } problem)
        {
            return problem;
        }

        var exportKind = result.Kind ?? CustomerInsightRules.Regulars;
        var summary = exportKind == CustomerInsightRules.Lapsed ? $"{result.Days} days" : "regulars";
        await DocumentAudit.LogAsync(
            _audit,
            AuditActions.CsvDownloaded,
            exportKind == CustomerInsightRules.Lapsed ? "customers not seen lately" : "customer regulars",
            summary,
            _currentUser.BusinessId,
            _currentUser.UserId,
            cancellationToken);
        var fileName = DocumentFiles.FileName(CustomerInsightRules.FileSlug(exportKind), BusinessTime.Today(DateTimeOffset.UtcNow), "csv");
        await DocumentResponses.WriteCsvAsync(Response, fileName, CustomerInsightRules.CsvHeaders, async (writer, ct) =>
        {
            foreach (var row in result.Rows ?? [])
            {
                var wrote = await writer.WriteRowAsync(
                [
                    CsvCell.Text(row.Name),
                    CsvCell.Text(NeedleBase.Application.Common.CustomerSearchKeys.FormatPhone(row.Phone)),
                    CsvCell.Number(row.OrderCount),
                    CsvCell.Amount(row.Spend),
                    CsvCell.Date(row.LastVisitDate)
                ], ct).ConfigureAwait(false);
                if (!wrote)
                {
                    break;
                }
            }
        }, totalRows: result.TotalCount, maxRows: maxRows, cancellationToken: cancellationToken);
        return new EmptyResult();
    }

    private ActionResult? InsightsError(CustomerInsightsOutcome result)
    {
        if (result.ErrorCode == CustomerInsightRules.ForbiddenCode)
        {
            return ApiProblems.InsightsForbidden(HttpContext);
        }

        if (result.ErrorCode == OfficeToolsRules.NotAllowedCode)
        {
            return ApiProblems.OfficeToolsNotAllowed(HttpContext, User.FindFirstValue(ClaimTypes.Role));
        }

        if (result.ErrorCode is not null)
        {
            return ApiProblems.Create(
                HttpContext,
                StatusCodes.Status400BadRequest,
                RecordErrorMessages.Validation,
                "Check the list",
                "Choose regulars or not seen lately, and 90, 180 or 365 days.");
        }

        return null;
    }

    /// <summary>Customers with the same number (any formatting), for a non-blocking duplicate warning.</summary>
    [HttpGet("phone-matches")]
    [ProducesResponseType(typeof(IReadOnlyList<CustomerListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerListItemDto>>> PhoneMatches(
        [FromQuery] string? phone,
        [FromQuery] string? excludeId,
        CancellationToken cancellationToken)
    {
        return Ok(await _customers.FindByPhoneAsync(phone, excludeId, cancellationToken));
    }

    [HttpGet("{id}/summary")]
    [ProducesResponseType(typeof(CustomerSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerSummaryDto>> Summary(string id, CancellationToken cancellationToken)
    {
        var summary = await _customers.GetSummaryAsync(id, cancellationToken);
        return summary is null ? ApiProblems.CustomerNotFound(HttpContext) : Ok(summary);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(CustomerDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerDetailDto>> Get(string id, CancellationToken cancellationToken)
    {
        var customer = await _customers.GetByIdAsync(id, cancellationToken);
        return customer is null ? ApiProblems.CustomerNotFound(HttpContext) : Ok(customer);
    }

    [HttpPost]
    [ProducesResponseType(typeof(CustomerDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerDetailDto>> Create(
        [FromBody] CreateCustomerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _customers.CreateAsync(request, cancellationToken);
        if (!result.IsSuccess)
        {
            return ApiProblems.ForRecord(HttpContext, result.Error, "CUSTOMER_SAVE_FAILED", "customer");
        }

        var customer = result.Value!;

        return CreatedAtAction(nameof(Get), new { id = customer.Id }, customer);
    }

    [HttpPut("{id}")]
    [ProducesResponseType(typeof(CustomerDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerDetailDto>> Update(
        string id,
        [FromBody] UpdateCustomerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _customers.UpdateAsync(id, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return ApiProblems.ForRecord(HttpContext, result.Error, "CUSTOMER_SAVE_FAILED", "customer");
        }

        var customer = result.Value!;

        return Ok(customer);
    }

    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        return await _customers.DeleteAsync(id, cancellationToken) switch
        {
            CustomerDeleteResult.Deleted => NoContent(),
            CustomerDeleteResult.HasOrders => ApiProblems.CustomerHasOrders(HttpContext),
            _ => ApiProblems.CustomerNotFound(HttpContext)
        };
    }
}
