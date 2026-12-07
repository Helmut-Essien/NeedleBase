using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Production;

/// <summary>
/// Production board (web-production P2). One column per active status, earliest due first.
/// Each column shows <see cref="ColumnSize"/> cards; "Show more" loads <see cref="ShowMoreSize"/>, then "See all".
/// Tailors start on "Assigned to me". Pieces and fitting badges are on every plan that can open the board.
/// </summary>
public class IndexModel : AppPageModel
{
    public const int ColumnSize = 25;
    public const int ShowMoreSize = 50;

    public static readonly IReadOnlyList<string> Columns =
        [OrderStatus.New, OrderStatus.Cutting, OrderStatus.Sewing, OrderStatus.Fitting, OrderStatus.Ready];

    private readonly INeedleBaseApi _api;

    public IndexModel(INeedleBaseApi api)
    {
        _api = api;
    }

    /// <summary>"me" = only my cards; "all" = everyone's. Default: tailors see theirs, others see all.</summary>
    [BindProperty(SupportsGet = true)] public string? Show { get; set; }

    /// <summary>A staff user id, <c>unassigned</c>, or blank (the Everyone / Assigned to me choice).</summary>
    [BindProperty(SupportsGet = true)] public string? Who { get; set; }

    /// <summary>Comma-separated statuses that load <see cref="ShowMoreSize"/> cards instead of <see cref="ColumnSize"/>.</summary>
    [BindProperty(SupportsGet = true)] public string? More { get; set; }

    public bool MineOnly { get; private set; }
    public IReadOnlyList<BoardColumn> Board { get; private set; } = [];
    public IReadOnlyList<StaffNameDto> Staff { get; private set; } = [];

    public string? ListAssignee =>
        string.Equals(Who?.Trim(), OrderListQuery.UnassignedAssignee, StringComparison.OrdinalIgnoreCase) ? OrderListQuery.UnassignedAssignee
        : Who is { Length: > 0 } who && !who.Equals("all", StringComparison.OrdinalIgnoreCase) && !who.Equals("me", StringComparison.OrdinalIgnoreCase) ? who.Trim()
        : MineOnly ? "me" : null;

    public bool EveryoneCurrent => ListAssignee is null;
    public bool MineCurrent => ListAssignee == "me";

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        MineOnly = Show switch
        {
            "me" => true,
            "all" => false,
            _ => User.Role() == BusinessRole.Tailor
        };

        var expanded = MoreStatuses();
        var assigned = ListAssignee;
        var columnTasks = Columns.Select(status => _api.ListOrdersAsync(
            new OrderQuery(
                1,
                expanded.Contains(status) ? ShowMoreSize : ColumnSize,
                Status: status,
                Sort: OrderListSort.Due,
                AssignedTo: assigned,
                IncludePieces: true),
            cancellationToken)).ToList();
        var staffTask = _api.GetStaffNamesAsync(cancellationToken);
        await Task.WhenAll(columnTasks.Cast<Task>().Append(staffTask));

        var failed = columnTasks.Select(t => t.Result).FirstOrDefault(r => !r.IsSuccess);
        if (failed is not null)
        {
            return Fail(failed) ?? Page();
        }

        var staff = staffTask.Result;
        Staff = staff.IsSuccess ? staff.Value! : [];
        var names = staff.IsSuccess ? staff.Value!.ToDictionary(s => s.UserId, s => s.Name) : new Dictionary<string, string>();
        Board = Columns.Select((status, i) =>
        {
            var page = columnTasks[i].Result.Value!;
            return new BoardColumn(status, page.TotalCount, page.Data.Select(o => new BoardCard(o,
                o.AssignedToUserId is { Length: > 0 } id ? names.GetValueOrDefault(id, staff.IsSuccess ? "Former team member" : "Assigned") : null)).ToList(),
                expanded.Contains(status));
        }).ToList();
        Loaded = true;
        return Page();
    }

    public string MoreFor(string status)
    {
        var statuses = MoreStatuses();
        statuses.Add(status);
        return string.Join(',', statuses);
    }

    private HashSet<string> MoreStatuses() =>
        new((More ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);

    public sealed record BoardColumn(string Status, int Total, IReadOnlyList<BoardCard> Cards, bool Expanded)
    {
        public string Title => OrderStatus.DisplayName(Status);
        public int Hidden => Math.Max(0, Total - Cards.Count);
    }

    public sealed record BoardCard(OrderListItemDto Order, string? AssigneeName);
}
