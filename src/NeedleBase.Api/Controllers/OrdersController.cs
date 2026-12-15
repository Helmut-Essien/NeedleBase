using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Api.Http;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Orders;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Api.Controllers;

[ApiController]
[Authorize(Policy = "RequireStaff")]
[Route("api/orders")]
public sealed class OrdersController : ControllerBase
{
    /// <summary>
    /// How many data rows one orders CSV may contain. Left at <see cref="CsvWriter.DefaultMaxRows"/> in production;
    /// a test may lower it so the truncated-file header can be checked without writing thousands of orders.
    /// </summary>
    public static int CsvMaxRows { get; set; } = CsvWriter.DefaultMaxRows;

    private readonly IOrderService _orders;
    private readonly IBulkOrderService _bulk;
    private readonly IAuditLog _audit;
    private readonly ICurrentUser _currentUser;

    public OrdersController(IOrderService orders, IBulkOrderService bulk, IAuditLog audit, ICurrentUser currentUser)
    {
        _orders = orders;
        _bulk = bulk;
        _audit = audit;
        _currentUser = currentUser;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PaginatedResponse<OrderListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PaginatedResponse<OrderListItemDto>>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PaginationDefaults.DefaultPageSize,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery, StringLength(16)] string? sort = null,
        [FromQuery, StringLength(64)] string? assignedTo = null,
        [FromQuery, StringLength(10)] string? dueFrom = null,
        [FromQuery, StringLength(10)] string? dueTo = null,
        [FromQuery, StringLength(10)] string? createdFrom = null,
        [FromQuery, StringLength(10)] string? createdTo = null,
        [FromQuery, StringLength(10)] string? fittingFrom = null,
        [FromQuery, StringLength(10)] string? fittingTo = null,
        [FromQuery] decimal? minTotal = null,
        [FromQuery] decimal? maxTotal = null,
        [FromQuery] bool? hasBalance = null,
        [FromQuery] bool? overdue = null,
        [FromQuery] string? includeLines = null,
        CancellationToken cancellationToken = default)
    {
        var includePieces = false;
        if (!string.IsNullOrWhiteSpace(includeLines))
        {
            if (!includeLines.Trim().Equals("pieces", StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(nameof(includeLines), "includeLines must be pieces.");
            }
            else
            {
                includePieces = true;
            }
        }

        if (BindListQuery(page, pageSize, search, status, sort, assignedTo, dueFrom, dueTo, createdFrom, createdTo,
                fittingFrom, fittingTo, minTotal, maxTotal, hasBalance, overdue, includePieces) is not { } query)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await _orders.ListAsync(query, cancellationToken));
    }

    /// <summary>
    /// Orders as a CSV file (web-plan O4): the same filters as the list, not one page. Workshop office tools.
    /// A lapsed shop can still download (this is a GET). Paid and Balance columns are Owner/Manager only.
    /// </summary>
    [HttpGet("/api/orders.csv")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Csv(
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery, StringLength(16)] string? sort = null,
        [FromQuery, StringLength(64)] string? assignedTo = null,
        [FromQuery, StringLength(10)] string? dueFrom = null,
        [FromQuery, StringLength(10)] string? dueTo = null,
        [FromQuery, StringLength(10)] string? createdFrom = null,
        [FromQuery, StringLength(10)] string? createdTo = null,
        [FromQuery, StringLength(10)] string? fittingFrom = null,
        [FromQuery, StringLength(10)] string? fittingTo = null,
        [FromQuery] decimal? minTotal = null,
        [FromQuery] decimal? maxTotal = null,
        [FromQuery] bool? hasBalance = null,
        [FromQuery] bool? overdue = null,
        CancellationToken cancellationToken = default)
    {
        if (BindListQuery(1, PaginationDefaults.DefaultPageSize, search, status, sort, assignedTo, dueFrom, dueTo,
                createdFrom, createdTo, fittingFrom, fittingTo, minTotal, maxTotal, hasBalance, overdue) is not { } query)
        {
            return ValidationProblem(ModelState);
        }

        var maxRows = CsvMaxRows;
        var result = await _orders.OrdersCsvAsync(query, cancellationToken, maxRows);
        if (!result.IsSuccess)
        {
            return ApiProblems.OfficeToolsNotAllowed(HttpContext, User.FindFirstValue(ClaimTypes.Role));
        }

        var export = result.Value!;
        await DocumentAudit.LogAsync(_audit, AuditActions.CsvDownloaded, "orders",
            FilterSummary(query), _currentUser.BusinessId, _currentUser.UserId, cancellationToken);
        var fileName = DocumentFiles.FileName("orders", BusinessTime.Today(DateTimeOffset.UtcNow), "csv");
        var headers = export.IncludeMoney
            ? new[] { "Order", "Customer", "Phone", "Status", "Created", "Due", "Total", "Paid", "Balance", "Assigned to" }
            : new[] { "Order", "Customer", "Phone", "Status", "Created", "Due", "Total", "Assigned to" };
        await DocumentResponses.WriteCsvAsync(Response, fileName, headers, async (writer, ct) =>
        {
            foreach (var r in export.Rows)
            {
                var cells = new List<CsvCell>
                {
                    CsvCell.Text(r.DisplayRef),
                    CsvCell.Text(r.CustomerName),
                    CsvCell.Text(r.PhoneDisplay),
                    CsvCell.Text(OrderStatus.DisplayName(r.Status)),
                    CsvCell.Date(r.CreatedAtUtc),
                    CsvCell.Date(r.DueDate),
                    CsvCell.Amount(r.TotalAmount)
                };
                if (export.IncludeMoney)
                {
                    cells.Add(CsvCell.Amount(r.PaidAmount));
                    cells.Add(CsvCell.Amount(r.Balance));
                }

                cells.Add(CsvCell.Text(r.AssignedTo));
                if (!await writer.WriteRowAsync(cells, ct).ConfigureAwait(false))
                {
                    break;
                }
            }
        }, totalRows: export.TotalCount, maxRows: maxRows, cancellationToken: cancellationToken);
        return new EmptyResult();
    }

    /// <summary>Shared O1 filter binding for the list and the CSV. Null when <see cref="ControllerBase.ModelState"/> is invalid.</summary>
    private OrderListQuery? BindListQuery(
        int page,
        int pageSize,
        string? search,
        string? status,
        string? sort,
        string? assignedTo,
        string? dueFrom,
        string? dueTo,
        string? createdFrom,
        string? createdTo,
        string? fittingFrom,
        string? fittingTo,
        decimal? minTotal,
        decimal? maxTotal,
        bool? hasBalance,
        bool? overdue,
        bool includePieces = false)
    {
        var dueFromDay = ParseFilterDate(nameof(dueFrom), dueFrom);
        var dueToDay = ParseFilterDate(nameof(dueTo), dueTo);
        var createdFromDay = ParseFilterDate(nameof(createdFrom), createdFrom);
        var createdToDay = ParseFilterDate(nameof(createdTo), createdTo);
        var fittingFromDay = ParseFilterDate(nameof(fittingFrom), fittingFrom);
        var fittingToDay = ParseFilterDate(nameof(fittingTo), fittingTo);
        if (dueFromDay is { } df && dueToDay is { } dt && df > dt)
        {
            ModelState.AddModelError(nameof(dueFrom), "The due-from date must be on or before the due-to date.");
        }

        if (createdFromDay is { } cf && createdToDay is { } ct && cf > ct)
        {
            ModelState.AddModelError(nameof(createdFrom), "The created-from date must be on or before the created-to date.");
        }

        if (fittingFromDay is { } ff && fittingToDay is { } ft && ff > ft)
        {
            ModelState.AddModelError(nameof(fittingFrom), "The fitting-from date must be on or before the fitting-to date.");
        }

        if (minTotal is < 0)
        {
            ModelState.AddModelError(nameof(minTotal), "The lowest total can't be less than zero.");
        }

        if (maxTotal is < 0)
        {
            ModelState.AddModelError(nameof(maxTotal), "The highest total can't be less than zero.");
        }

        if (minTotal is { } low && maxTotal is { } high && low > high)
        {
            ModelState.AddModelError(nameof(minTotal), "The lowest total must be on or below the highest total.");
        }

        if (!ModelState.IsValid)
        {
            return null;
        }

        return new OrderListQuery
        {
            Page = page,
            PageSize = pageSize,
            Search = search,
            Status = status,
            Sort = sort,
            AssignedTo = assignedTo,
            DueFrom = dueFromDay,
            DueTo = dueToDay,
            CreatedFrom = createdFromDay,
            CreatedTo = createdToDay,
            FittingFrom = fittingFromDay,
            FittingTo = fittingToDay,
            MinTotal = minTotal,
            MaxTotal = maxTotal,
            HasBalance = hasBalance ?? false,
            Overdue = overdue ?? false,
            IncludePieces = includePieces
        };
    }

    private static string? FilterSummary(OrderListQuery query)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            parts.Add("search " + query.Search.Trim());
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            parts.Add("status " + query.Status.Trim());
        }

        if (!string.IsNullOrWhiteSpace(query.AssignedTo))
        {
            parts.Add(query.AssignedTo.Trim().Equals("me", StringComparison.OrdinalIgnoreCase)
                ? "assigned to me"
                : "assigned to one person");
        }

        if (query.DueFrom is { } dueFrom)
        {
            parts.Add("due from " + dueFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.DueTo is { } dueTo)
        {
            parts.Add("due to " + dueTo.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.CreatedFrom is { } createdFrom)
        {
            parts.Add("created from " + createdFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.CreatedTo is { } createdTo)
        {
            parts.Add("created to " + createdTo.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.FittingFrom is { } fittingFrom)
        {
            parts.Add("fitting from " + fittingFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.FittingTo is { } fittingTo)
        {
            parts.Add("fitting to " + fittingTo.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.MinTotal is { } min)
        {
            parts.Add($"total at least {min:0.00}");
        }

        if (query.MaxTotal is { } max)
        {
            parts.Add($"total at most {max:0.00}");
        }

        if (query.HasBalance)
        {
            parts.Add("has a balance");
        }

        if (query.Overdue)
        {
            parts.Add("overdue");
        }

        if (!string.IsNullOrWhiteSpace(query.Sort))
        {
            parts.Add("sort " + query.Sort.Trim());
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>Blank → no filter; anything else must be a real <c>yyyy-MM-dd</c> day (FilterDates range rules).</summary>
    private DateOnly? ParseFilterDate(string name, string? value)
    {
        var day = FilterDates.TryParse(value);
        if (!string.IsNullOrWhiteSpace(value) && day is null)
        {
            ModelState.AddModelError(name, "Use a date like 2026-12-03.");
        }

        return day;
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderDetailDto>> Get(string id, CancellationToken cancellationToken)
    {
        var order = await _orders.GetByIdAsync(id, cancellationToken);
        return order is null ? ApiProblems.OrderNotFound(HttpContext) : Ok(order);
    }

    [HttpPost]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderDetailDto>> Create(
        [FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orders.CreateAsync(request, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Order!.Id }, result.Order)
            : ApiProblems.ForOrder(HttpContext, result.Error);
    }

    [HttpPut("{id}")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderDetailDto>> Update(
        string id,
        [FromBody] UpdateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orders.UpdateAsync(id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Order) : ApiProblems.ForOrder(HttpContext, result.Error);
    }

    /// <summary>Owner/Manager: assign to an active team member, or unassign with a null/blank id (code-gaps G14).</summary>
    [HttpPatch("{id}/assignee")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderDetailDto>> UpdateAssignee(
        string id,
        [FromBody] UpdateOrderAssigneeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orders.UpdateAssigneeAsync(id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Order) : ApiProblems.ForOrder(HttpContext, result.Error);
    }

    [HttpPatch("{id}/status")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderDetailDto>> UpdateStatus(
        string id,
        [FromBody] UpdateOrderStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _orders.UpdateStatusAsync(id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Order) : ApiProblems.ForOrder(HttpContext, result.Error);
    }

    /// <summary>
    /// Owner/Manager, Workshop office tools: set the status of up to 100 orders.
    /// Each changed order follows the single-order rules (including customer email). Collected, cancelled,
    /// and already-at-that-status orders are skipped. Unknown ids (including another shop's) are not found.
    /// </summary>
    [HttpPost("bulk/status")]
    [ProducesResponseType(typeof(BulkOrdersResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BulkOrdersResult>> BulkStatus(
        [FromBody] BulkOrderStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _bulk.SetStatusAsync(request, cancellationToken);
        return MapBulk(result);
    }

    /// <summary>
    /// Owner/Manager, Workshop office tools: assign or clear the assignee on up to 100 orders.
    /// Same per-order rules as a single assign, including the assignment email when the person changes.
    /// </summary>
    [HttpPost("bulk/assignee")]
    [ProducesResponseType(typeof(BulkOrdersResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BulkOrdersResult>> BulkAssignee(
        [FromBody] BulkOrderAssigneeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _bulk.SetAssigneeAsync(request, cancellationToken);
        return MapBulk(result);
    }

    private ActionResult<BulkOrdersResult> MapBulk(BulkOrderCall result)
    {
        if (result.IsSuccess)
        {
            return Ok(result.Result);
        }

        var role = User.FindFirstValue(ClaimTypes.Role);
        return result.Error switch
        {
            BulkOrderError.Forbidden => ApiProblems.OrderBulkForbidden(HttpContext),
            BulkOrderError.OfficeToolsNotAllowed => ApiProblems.OfficeToolsNotAllowed(HttpContext, role),
            BulkOrderError.StatusInvalid => ApiProblems.ForOrder(HttpContext, OrderError.StatusInvalid),
            BulkOrderError.AssigneeInvalid => ApiProblems.ForOrder(HttpContext, OrderError.AssigneeInvalid),
            BulkOrderError.TooMany => ApiProblems.BulkSelectionInvalid(HttpContext, BulkOrderRules.TooManyMessage),
            _ => ApiProblems.BulkSelectionInvalid(HttpContext, BulkOrderRules.EmptyMessage)
        };
    }

    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        var error = await _orders.DeleteAsync(id, cancellationToken);
        return error == OrderError.None ? NoContent() : ApiProblems.ForOrder(HttpContext, error);
    }
}
