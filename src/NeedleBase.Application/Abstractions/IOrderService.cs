using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Orders;

namespace NeedleBase.Application.Abstractions;

public interface IOrderService
{
    Task<PaginatedResponse<OrderListItemDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// As above, plus <paramref name="sort"/> (<see cref="OrderListSort"/>) and an assignee filter
    /// (<c>"me"</c> = the caller, otherwise a user id).
    /// </summary>
    Task<PaginatedResponse<OrderListItemDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        string? sort,
        string? assignedTo,
        CancellationToken cancellationToken = default);

    /// <summary>The full O1 filter set (dates, totals, balance, overdue) for <c>GET api/orders</c>.</summary>
    Task<PaginatedResponse<OrderListItemDto>> ListAsync(
        OrderListQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The same filters as <see cref="ListAsync(OrderListQuery, CancellationToken)"/>, uncapped by page,
    /// for the orders CSV (web-plan O4). Needs Workshop office tools. At most <paramref name="maxRows"/> rows
    /// (the default is <see cref="CsvWriter.DefaultMaxRows"/>);
    /// <see cref="OrderCsvExport.TotalCount"/> is the full match count so the caller can say the file was cut.
    /// Paid and Balance are filled only for Owner/Manager.
    /// </summary>
    Task<RecordResult<OrderCsvExport>> OrdersCsvAsync(
        OrderListQuery query,
        CancellationToken cancellationToken = default,
        int maxRows = CsvWriter.DefaultMaxRows);

    Task<OrderDetailDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    Task<OrderResult> CreateAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<OrderResult> UpdateAsync(
        string id,
        UpdateOrderRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Owner/Manager: change only the assignee (same rules, audit and email as <see cref="UpdateAsync"/>).</summary>
    Task<OrderResult> UpdateAssigneeAsync(
        string id,
        UpdateOrderAssigneeRequest request,
        CancellationToken cancellationToken = default);

    Task<OrderResult> UpdateStatusAsync(
        string id,
        UpdateOrderStatusRequest request,
        CancellationToken cancellationToken = default);

    Task<OrderError> DeleteAsync(
        string id,
        CancellationToken cancellationToken = default);
}
