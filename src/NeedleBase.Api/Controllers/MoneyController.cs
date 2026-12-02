using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Api.Http;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Owed;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Api.Controllers;

/// <summary>
/// Who owes me (web-owes OW1). Owner/Manager only (Tailor → 403 MONEY_FORBIDDEN). No plan gate on the list.
/// Other shops' data is invisible via the tenant filter. Read-only shops may still GET.
/// </summary>
[ApiController]
[Authorize(Policy = "RequireStaff")]
public sealed class MoneyController : ControllerBase
{
    private readonly IOwedService _owed;
    private readonly IAuditLog _audit;
    private readonly ICurrentUser _currentUser;

    public MoneyController(IOwedService owed, IAuditLog audit, ICurrentUser currentUser)
    {
        _owed = owed;
        _audit = audit;
        _currentUser = currentUser;
    }

    [HttpGet("api/money/owed")]
    [ProducesResponseType(typeof(OwedListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Owed(
        [FromQuery] string? age,
        [FromQuery] decimal? minAmount,
        [FromQuery] decimal? maxAmount,
        [FromQuery] string? customer,
        [FromQuery] string? status,
        [FromQuery] bool collectedOnly = false,
        [FromQuery] string? sort = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PaginationDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await _owed.ListAsync(new OwedQuery
        {
            Age = age,
            MinAmount = minAmount,
            MaxAmount = maxAmount,
            Customer = customer,
            Status = status,
            CollectedOnly = collectedOnly,
            Sort = sort,
            Page = page,
            PageSize = pageSize
        }, cancellationToken);
        if (!result.IsSuccess)
        {
            return ApiProblems.ForMoney(HttpContext, result.Error, result.Message);
        }

        await _audit.WriteAsync(new AuditEntry(AuditActions.OwedViewed, "Viewed who owes me"),
            throttleKey: $"{AuditActions.OwedViewed}:{_currentUser.BusinessId}:{_currentUser.UserId}",
            window: TimeSpan.FromHours(1),
            cancellationToken: cancellationToken);
        return Ok(result.Value);
    }

    /// <summary>
    /// A reminder draft was opened (web-owes OW3). Drafts only — WhatsApp/email open on the owner's own device
    /// and NeedleBase sends nothing — so this only records "reminded" for the list. Best effort audit, throttled
    /// like the WhatsApp "opened" ping; a failed audit never blocks the reminder.
    /// </summary>
    [HttpPost("api/money/reminders")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reminder([FromBody] RecordReminderRequest? request, CancellationToken cancellationToken = default)
    {
        var result = await _owed.RecordReminderAsync(request?.CustomerId, request?.Channel, cancellationToken);
        if (!result.IsSuccess)
        {
            return ApiProblems.ForMoney(HttpContext, result.Error, result.Message);
        }

        var channel = OwedReminder.NormalizeChannel(request!.Channel)!;
        var customerId = request.CustomerId!.Trim();
        await _audit.WriteAsync(new AuditEntry(
                AuditActions.ReminderOpened,
                channel == OwedReminder.WhatsAppChannel ? "Opened a WhatsApp payment reminder" : "Opened an email payment reminder",
                _currentUser.BusinessId, _currentUser.UserId, _currentUser.Role, "customer", customerId,
                CustomerId: customerId),
            throttleKey: $"{AuditActions.ReminderOpened}:{_currentUser.BusinessId}:{_currentUser.UserId}:{customerId}:{channel}",
            window: TimeSpan.FromSeconds(30),
            cancellationToken: cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// A customer's statement (web-owes OW4). Owner/Manager only; needs the Workshop office tools
    /// (Starter → 403 OFFICE_TOOLS_NOT_ALLOWED). Other shops' customers → 404. Read-only shops may still GET.
    /// No <c>from</c>/<c>to</c> means all time; dates are Accra calendar days (yyyy-MM-dd).
    /// </summary>
    [HttpGet("api/customers/{customerId}/statement")]
    [ProducesResponseType(typeof(CustomerStatementDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Statement(
        string customerId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var result = await _owed.StatementAsync(customerId, from, to, cancellationToken);
        return result.IsSuccess
            ? Ok(result.Value)
            : ApiProblems.ForMoney(HttpContext, result.Error, result.Message);
    }

    /// <summary>
    /// The statement as an A4 PDF (web-owes OW5, D1 documents). Same gates as the statement itself
    /// (Owner/Manager, Workshop office tools); the download is audit-logged, throttled to one entry an hour.
    /// </summary>
    [HttpGet("api/customers/{customerId}/statement.pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> StatementPdf(
        string customerId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var result = await _owed.StatementPdfAsync(customerId, from, to, cancellationToken);
        if (!result.IsSuccess)
        {
            return ApiProblems.ForMoney(HttpContext, result.Error, result.Message);
        }

        await DocumentAudit.LogAsync(_audit, AuditActions.PdfDownloaded, "customer statement", null,
            _currentUser.BusinessId, _currentUser.UserId, cancellationToken);
        return DocumentResponses.Pdf(result.Value!.Bytes, result.Value.FileName);
    }

    /// <summary>
    /// The dashboard "Top owing" feed (web-owes OW6): the owed list's first customers, oldest first.
    /// Owner/Manager only; no plan gate (it is the list, shortened).
    /// </summary>
    [HttpGet("api/money/owed/top")]
    [ProducesResponseType(typeof(IReadOnlyList<TopOwingCustomerDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> TopOwing([FromQuery] int take = 5, CancellationToken cancellationToken = default)
    {
        var result = await _owed.TopOwingAsync(take, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess
            ? Ok(result.Value)
            : ApiProblems.ForMoney(HttpContext, result.Error, result.Message);
    }

    /// <summary>
    /// Who owes me as a CSV file (web-owes OW5, D1 documents): one row per owing order, same filters as the
    /// list. Owner/Manager only; needs the Workshop office tools. Capped by the CSV writer (10,000 rows).
    /// </summary>
    [HttpGet("api/money/owed.csv")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> OwedCsv(
        [FromQuery] string? age,
        [FromQuery] decimal? minAmount,
        [FromQuery] decimal? maxAmount,
        [FromQuery] string? customer,
        [FromQuery] string? status,
        [FromQuery] bool collectedOnly = false,
        [FromQuery] string? sort = null,
        CancellationToken cancellationToken = default)
    {
        var query = new OwedQuery
        {
            Age = age,
            MinAmount = minAmount,
            MaxAmount = maxAmount,
            Customer = customer,
            Status = status,
            CollectedOnly = collectedOnly,
            Sort = sort
        };
        var result = await _owed.OwedCsvAsync(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return ApiProblems.ForMoney(HttpContext, result.Error, result.Message);
        }

        var rows = result.Value!.Rows;
        await DocumentAudit.LogAsync(_audit, AuditActions.CsvDownloaded, "money owed",
            FilterSummary(query), _currentUser.BusinessId, _currentUser.UserId, cancellationToken);
        var fileName = DocumentFiles.FileName("money-owed",
            NeedleBase.Application.Common.BusinessTime.Today(DateTimeOffset.UtcNow), "csv");
        await DocumentResponses.WriteCsvAsync(Response, fileName,
            ["Customer", "Phone", "Order", "Status", "Created", "Due", "Total", "Paid", "Balance", "Days", "Collected"],
            async (writer, ct) =>
            {
                foreach (var r in rows)
                {
                    if (!await writer.WriteRowAsync(
                    [
                        CsvCell.Text(r.CustomerName), CsvCell.Text(r.PhoneDisplay), CsvCell.Text(r.DisplayRef),
                        CsvCell.Text(OrderStatus.DisplayName(r.Status)), CsvCell.Date(r.CreatedAtUtc),
                        CsvCell.Date(r.DueDate), CsvCell.Amount(r.TotalAmount), CsvCell.Amount(r.PaidAmount),
                        CsvCell.Amount(r.Balance), CsvCell.Number(r.AgeDays),
                        CsvCell.Text(r.IsCollected ? "Yes" : "No")
                    ], ct).ConfigureAwait(false))
                    {
                        break;
                    }
                }
            },
            totalRows: rows.Count,
            cancellationToken: cancellationToken);
        return new EmptyResult();
    }

    private static string? FilterSummary(OwedQuery query)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(query.Age))
        {
            parts.Add("age " + OwedAge.Display(query.Age.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(query.Status) && query.Status.Trim() is { } s && s != OwedRules.StatusAny)
        {
            parts.Add("status " + s);
        }

        if (!string.IsNullOrWhiteSpace(query.Customer))
        {
            parts.Add("customer " + query.Customer.Trim());
        }

        if (query.CollectedOnly)
        {
            parts.Add("collected, not paid only");
        }

        if (query.MinAmount is { } min)
        {
            parts.Add($"at least {min:0.00}");
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }
}
