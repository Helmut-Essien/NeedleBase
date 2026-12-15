using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NeedleBase.Api.Http;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Staff;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Controllers;

/// <summary>
/// Staff directory (names for assignees, any member) and the Staff screen: Owner/Manager can view; only the Owner
/// invites, changes roles and turns access off/on. Team overview (Right now / Finished / permissions) is Owner/Manager.
/// </summary>
[ApiController]
[Authorize(Policy = "RequireStaff")]
[Route("api/staff")]
[AllowWhenReadOnly]
public sealed class StaffController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IStaffService _staff;
    private readonly IStaffTeamOverviewService _team;
    private readonly IAuditLog _audit;

    public StaffController(
        ApplicationDbContext db,
        ICurrentUser currentUser,
        IStaffService staff,
        IStaffTeamOverviewService team,
        IAuditLog audit)
    {
        _db = db;
        _currentUser = currentUser;
        _staff = staff;
        _team = team;
        _audit = audit;
    }

    [HttpGet("names")]
    [ProducesResponseType(typeof(IReadOnlyList<StaffNameDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Names(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            return ApiProblems.SessionInvalid(HttpContext);
        }

        // StaffMemberships is tenant-filtered: only this business's members.
        var rows = await (
                from m in _db.StaffMemberships.AsNoTracking().Where(m => m.IsActive)
                join u in _db.Users.AsNoTracking() on m.UserId equals u.Id
                orderby u.FirstName, u.Surname
                select new { m.UserId, u.FirstName, u.Surname, m.Role })
            .Take(500)
            .ToListAsync(cancellationToken);
        return Ok(rows.Select(r => new StaffNameDto(r.UserId, StaffNameDto.Compose(r.FirstName, r.Surname), r.Role)).ToList());
    }

    /// <summary>Members (with open assigned work) and recent invites.</summary>
    [HttpGet]
    [Authorize(Policy = "RequireManagerOrOwner")]
    [ProducesResponseType(typeof(StaffOverviewDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Overview(CancellationToken cancellationToken) =>
        string.IsNullOrEmpty(_currentUser.BusinessId)
            ? ApiProblems.SessionInvalid(HttpContext)
            : Ok(await _staff.GetOverviewAsync(cancellationToken));

    /// <summary>Team overview → Right now (active orders per person + Unassigned). Owner/Manager; every paid plan.</summary>
    [HttpGet("overview/now")]
    [Authorize(Policy = "RequireManagerOrOwner")]
    [ProducesResponseType(typeof(StaffNowOverviewDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> OverviewNow(CancellationToken cancellationToken) =>
        string.IsNullOrEmpty(_currentUser.BusinessId)
            ? ApiProblems.SessionInvalid(HttpContext)
            : Ok(await _team.GetNowAsync(cancellationToken));

    /// <summary>Team overview → Who can do what (static from role rules). Owner/Manager; every paid plan.</summary>
    [HttpGet("permissions")]
    [Authorize(Policy = "RequireManagerOrOwner")]
    [ProducesResponseType(typeof(StaffPermissionsDto), StatusCodes.Status200OK)]
    public IActionResult Permissions() =>
        string.IsNullOrEmpty(_currentUser.BusinessId)
            ? ApiProblems.SessionInvalid(HttpContext)
            : Ok(_team.GetPermissions());

    /// <summary>
    /// Team overview → Finished for Accra from/to (inclusive). Workshop+ office tools. Owner/Manager.
    /// </summary>
    [HttpGet("overview/finished")]
    [Authorize(Policy = "RequireManagerOrOwner")]
    [ProducesResponseType(typeof(StaffFinishedOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> OverviewFinished(
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            return ApiProblems.SessionInvalid(HttpContext);
        }

        if (!TryParseFinishedDates(from, to, out var fromDate, out var toDate))
        {
            return FinishedRangeInvalid();
        }

        var call = await _team.GetFinishedAsync(fromDate, toDate, cancellationToken);
        return FinishedResult(call) ?? Ok(call.Overview);
    }

    /// <summary>Same Finished table as a CSV (Workshop+). A lapsed shop may still download (GET).</summary>
    [HttpGet("/api/staff/overview/finished.csv")]
    [Authorize(Policy = "RequireManagerOrOwner")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> OverviewFinishedCsv(
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            return ApiProblems.SessionInvalid(HttpContext);
        }

        if (!TryParseFinishedDates(from, to, out var fromDate, out var toDate))
        {
            return FinishedRangeInvalid();
        }

        var call = await _team.GetFinishedAsync(fromDate, toDate, cancellationToken);
        if (FinishedResult(call) is { } problem)
        {
            return problem;
        }

        var overview = call.Overview!;
        var summary = $"{FilterDates.Format(overview.From)} to {FilterDates.Format(overview.To)}";
        await DocumentAudit.LogAsync(
            _audit,
            AuditActions.CsvDownloaded,
            "staff finished",
            summary,
            _currentUser.BusinessId,
            _currentUser.UserId,
            cancellationToken);
        var fileName = DocumentFiles.FileName("staff-finished", BusinessTime.Today(DateTimeOffset.UtcNow), "csv");
        await DocumentResponses.WriteCsvAsync(Response, fileName, StaffTeamRules.FinishedCsvHeaders, async (writer, ct) =>
        {
            foreach (var row in overview.People)
            {
                var wrote = await writer.WriteRowAsync(
                [
                    CsvCell.Text(StaffTeamRules.PersonLabel(row)),
                    CsvCell.Number(row.Ready),
                    CsvCell.Number(row.Collected),
                    CsvCell.Number(row.Pieces),
                    CsvCell.Text(StaffTeamRules.OnTimeDisplay(row)),
                    CsvCell.Text(StaffTeamRules.AverageDaysDisplay(row))
                ], ct).ConfigureAwait(false);
                if (!wrote)
                {
                    break;
                }
            }
        }, totalRows: overview.People.Count, cancellationToken: cancellationToken);
        return new EmptyResult();
    }

    /// <summary>
    /// Blank from and to → nulls (service defaults to this Accra month). A non-blank value that is not
    /// <c>yyyy-MM-dd</c> is invalid (do not silently fall through to this month).
    /// </summary>
    private static bool TryParseFinishedDates(string? from, string? to, out DateOnly? fromDate, out DateOnly? toDate)
    {
        fromDate = null;
        toDate = null;
        if (!string.IsNullOrWhiteSpace(from))
        {
            fromDate = FilterDates.TryParse(from);
            if (fromDate is null)
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(to))
        {
            toDate = FilterDates.TryParse(to);
            if (toDate is null)
            {
                return false;
            }
        }

        return true;
    }

    private IActionResult FinishedRangeInvalid() =>
        ApiProblems.Create(
            HttpContext,
            StatusCodes.Status400BadRequest,
            StaffTeamRules.RangeInvalidCode,
            "Dates not available",
            StaffTeamRules.RangeInvalidMessage);

    private IActionResult? FinishedResult(StaffFinishedCall call)
    {
        if (call.ErrorCode == OfficeToolsRules.NotAllowedCode)
        {
            return ApiProblems.OfficeToolsNotAllowed(HttpContext, User.FindFirstValue(ClaimTypes.Role));
        }

        if (call.ErrorCode == StaffTeamRules.RangeInvalidCode)
        {
            return FinishedRangeInvalid();
        }

        return call.ErrorCode is null ? null : ApiProblems.SessionInvalid(HttpContext);
    }

    /// <summary>Creates an invite; the response carries the one-time code to share (it is not stored).</summary>
    [HttpPost("invitations")]
    [Authorize(Policy = "RequireOwner")]
    [ProducesResponseType(typeof(CreatedInvitationDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Invite([FromBody] CreateInvitationRequest request, CancellationToken cancellationToken)
    {
        var result = await _staff.InviteAsync(request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ApiProblems.ForStaff(HttpContext, result.ErrorCode);
    }

    [HttpDelete("invitations/{id}")]
    [Authorize(Policy = "RequireOwner")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke(string id, CancellationToken cancellationToken)
    {
        var result = await _staff.RevokeInvitationAsync(id, cancellationToken);
        return result.Succeeded ? NoContent() : ApiProblems.ForStaff(HttpContext, result.ErrorCode);
    }

    [HttpPut("{userId}/role")]
    [Authorize(Policy = "RequireOwner")]
    [ProducesResponseType(typeof(StaffMemberDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeRole(string userId, [FromBody] ChangeStaffRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await _staff.ChangeRoleAsync(userId, request.Role, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ApiProblems.ForStaff(HttpContext, result.ErrorCode);
    }

    [HttpPost("{userId}/deactivate")]
    [Authorize(Policy = "RequireOwner")]
    [ProducesResponseType(typeof(StaffMemberDto), StatusCodes.Status200OK)]
    public Task<IActionResult> Deactivate(string userId, CancellationToken cancellationToken) => SetActive(userId, false, cancellationToken);

    [HttpPost("{userId}/reactivate")]
    [Authorize(Policy = "RequireOwner")]
    [ProducesResponseType(typeof(StaffMemberDto), StatusCodes.Status200OK)]
    public Task<IActionResult> Reactivate(string userId, CancellationToken cancellationToken) => SetActive(userId, true, cancellationToken);

    /// <summary>Owner: move this member's open orders to another active member, or unassign them (no toUserId).</summary>
    [HttpPost("{userId}/reassign-orders")]
    [Authorize(Policy = "RequireOwner")]
    [ProducesResponseType(typeof(ReassignOrdersResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ReassignOrders(string userId, [FromBody] ReassignOrdersRequest? request, CancellationToken cancellationToken)
    {
        var result = await _staff.ReassignOpenOrdersAsync(userId, request?.ToUserId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ApiProblems.ForStaff(HttpContext, result.ErrorCode);
    }

    private async Task<IActionResult> SetActive(string userId, bool active, CancellationToken cancellationToken)
    {
        var result = await _staff.SetActiveAsync(userId, active, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ApiProblems.ForStaff(HttpContext, result.ErrorCode);
    }
}
