namespace NeedleBase.Application.Contracts.Staff;

/// <summary>One person (or Unassigned) on Team overview → Right now.</summary>
public sealed record StaffNowPersonDto(
    string? UserId,
    string Name,
    string Role,
    int ActiveOrders,
    int Pieces,
    int Overdue,
    int DueThisWeek,
    DateOnly? NextDue,
    /// <summary>True when pieces are above 1.5× the shop average (S4; web shows only with OfficeTools).</summary>
    bool IsBusy = false);

/// <summary>
/// Right now workload. <see cref="JustYou"/> means only the signed-in person is on the team and there is
/// nothing unassigned — the page shows the empty invite line instead of cards.
/// <see cref="AveragePieces"/> is the mean of <see cref="StaffNowPersonDto.Pieces"/> across <see cref="People"/> (0 when empty).
/// </summary>
public sealed record StaffNowOverviewDto(
    IReadOnlyList<StaffNowPersonDto> People,
    bool JustYou,
    double AveragePieces = 0);

/// <summary>One row of Who can do what (Yes/No per role, from the role rules).</summary>
public sealed record StaffPermissionRowDto(string Action, bool Owner, bool Manager, bool Tailor);

/// <summary>Static permissions table for Team overview.</summary>
public sealed record StaffPermissionsDto(IReadOnlyList<StaffPermissionRowDto> Rows);

/// <summary>
/// One person on Team overview → Finished for a period. <see cref="OnTimeEligible"/> is Ready orders
/// that had a due date; <see cref="OnTimeCount"/> were Ready on or before that date.
/// </summary>
public sealed record StaffFinishedPersonDto(
    string? UserId,
    string Name,
    string Role,
    bool IsFormer,
    int Ready,
    int Collected,
    int Pieces,
    int OnTimeCount,
    int OnTimeEligible,
    double? AverageDays);

/// <summary>
/// Finished figures for Accra dates <see cref="From"/>–<see cref="To"/> inclusive.
/// <see cref="FiguresStartDate"/> is the earliest Ready on record (null when none yet).
/// </summary>
public sealed record StaffFinishedOverviewDto(
    IReadOnlyList<StaffFinishedPersonDto> People,
    DateOnly From,
    DateOnly To,
    DateOnly? FiguresStartDate);
