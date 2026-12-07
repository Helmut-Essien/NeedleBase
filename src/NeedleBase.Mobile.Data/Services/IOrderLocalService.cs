using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;

namespace NeedleBase.Mobile.Data.Services;

public interface IOrderLocalService
{
    Task<IReadOnlyList<OrderListItemDto>> SearchAsync(
        string businessId,
        string? search,
        string? status,
        int take = 50,
        CancellationToken cancellationToken = default);

    Task<OrderDetailDto?> GetByIdAsync(
        string businessId,
        string id,
        CancellationToken cancellationToken = default);

    Task<OrderCountsDto> GetCountsAsync(
        string businessId,
        CancellationToken cancellationToken = default);

    /// <summary>Overdue or Ready orders for Home "Needs attention" (newest first).</summary>
    Task<IReadOnlyList<OrderListItemDto>> ListAttentionAsync(
        string businessId,
        int take = 5,
        CancellationToken cancellationToken = default);

    Task<RecordResult<OrderDetailDto>> SaveAsync(
        string businessId,
        CreateOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<RecordResult<OrderDetailDto>> UpdateStatusAsync(
        string businessId,
        string id,
        string status,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// What this customer still owes on this device (OW7): non-cancelled orders only, each balance =
    /// total − non-voided payments, positive balances summed (an overpaid order never nets against another).
    /// </summary>
    // Default: nothing owed (keeps test doubles compiling); OrderLocalService implements it for real.
    Task<CustomerOwedDto> GetOwedForCustomerAsync(
        string businessId,
        string customerId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new CustomerOwedDto(0m, 0));

    /// <summary>Owner/Manager edit of due date, notes and lines (see <c>OrderEditor</c>); queued for sync.</summary>
    Task<RecordResult<OrderDetailDto>> UpdateAsync(
        string businessId,
        string id,
        UpdateOrderRequest request,
        string? role,
        CancellationToken cancellationToken = default);
}

/// <summary>Home KPI + stage counts from local orders.</summary>
public sealed record OrderCountsDto(
    int ActiveCount,
    int ReadyToCollectCount,
    IReadOnlyDictionary<string, int> ByStatus);

/// <summary>Money still owed by one customer on this device (OW7 phone line on Customer detail).</summary>
public sealed record CustomerOwedDto(decimal TotalOwed, int OrderCount);
