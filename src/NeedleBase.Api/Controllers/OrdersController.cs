using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Api.Http;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Orders;

namespace NeedleBase.Api.Controllers;

[ApiController]
[Authorize(Policy = "RequireStaff")]
[Route("api/orders")]
public sealed class OrdersController : ControllerBase
{
    private readonly IOrderService _orders;
    private readonly IBulkOrderService _bulk;

    public OrdersController(IOrderService orders, IBulkOrderService bulk)
    {
        _orders = orders;
        _bulk = bulk;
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
        [FromQuery] decimal? minTotal = null,
        [FromQuery] decimal? maxTotal = null,
        [FromQuery] bool? hasBalance = null,
        [FromQuery] bool? overdue = null,
        CancellationToken cancellationToken = default)
    {
        var dueFromDay = ParseFilterDate(nameof(dueFrom), dueFrom);
        var dueToDay = ParseFilterDate(nameof(dueTo), dueTo);
        var createdFromDay = ParseFilterDate(nameof(createdFrom), createdFrom);
        var createdToDay = ParseFilterDate(nameof(createdTo), createdTo);
        if (dueFromDay is { } df && dueToDay is { } dt && df > dt)
        {
            ModelState.AddModelError(nameof(dueFrom), "The due-from date must be on or before the due-to date.");
        }

        if (createdFromDay is { } cf && createdToDay is { } ct && cf > ct)
        {
            ModelState.AddModelError(nameof(createdFrom), "The created-from date must be on or before the created-to date.");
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
            return ValidationProblem(ModelState);
        }

        var result = await _orders.ListAsync(new OrderListQuery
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
            MinTotal = minTotal,
            MaxTotal = maxTotal,
            HasBalance = hasBalance ?? false,
            Overdue = overdue ?? false
        }, cancellationToken);
        return Ok(result);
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
