using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Api.Http;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Owed;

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
}
