using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Contracts.Dashboard;

/// <summary>Orders in one status (every status is listed, zero included, in production order).</summary>
public sealed record StatusCountDto(string Status, int Count)
{
    public string StatusDisplay => OrderStatus.DisplayName(Status);
}

/// <summary>
/// Money totals for the owner/manager dashboard (null for tailors). Outstanding = what's left on open orders
/// (not Cancelled), never negative per order; received = non-voided payments by their Accra recorded date.
/// </summary>
public sealed record DashboardMoneyDto(decimal Outstanding, int OrdersWithBalance, decimal ReceivedToday, decimal ReceivedLast7Days)
{
    public string OutstandingDisplay => Money.Format(Outstanding);
    public string ReceivedTodayDisplay => Money.Format(ReceivedToday);
    public string ReceivedLast7DaysDisplay => Money.Format(ReceivedLast7Days);
}

/// <summary>One row on the morning view (web-plan M1). Lists are capped at five.</summary>
public sealed record MorningOrderDto(
    string Id,
    string DisplayRef,
    string CustomerName,
    string Status,
    DateOnly? DueDate,
    string? AssigneeName,
    bool IsOverdue)
{
    public string StatusDisplay => OrderStatus.DisplayName(Status);

    public string DueDateDisplay => DueDate is { } due
        ? due.ToString("dd MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GH"))
        : "No due date";

    public string AssigneeDisplay => string.IsNullOrEmpty(AssigneeName) ? "Unassigned" : AssigneeName;
}

/// <summary>
/// Dashboard counts plus the morning lists (web-plan M1), computed by the server in aggregate queries
/// (never download-all). Each list is at most five rows. <see cref="FittingsToday"/> and
/// <see cref="ReadyNotCollected"/> are null when that block is not on this plan or role.
/// <see cref="TopOwing"/> is null for Tailors.
/// </summary>
public sealed record DashboardSummaryDto(
    int ActiveOrders,
    int Overdue,
    int DueNext7Days,
    int FittingsNext7Days,
    IReadOnlyList<StatusCountDto> ByStatus,
    DashboardMoneyDto? Money,
    DateOnly Today,
    IReadOnlyList<MorningOrderDto> DueToday,
    IReadOnlyList<MorningOrderDto> OverdueList,
    IReadOnlyList<MorningOrderDto>? FittingsToday,
    IReadOnlyList<MorningOrderDto>? ReadyNotCollected,
    IReadOnlyList<TopOwingCustomerDto>? TopOwing,
    bool OfficeTools);
