using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;

namespace NeedleBase.Application.Abstractions;

public interface ICustomerService
{
    Task<CustomerListOutcome> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? sort = null,
        bool owes = false,
        bool activeOrder = false,
        CancellationToken cancellationToken = default);

    Task<CustomerSummaryDto?> GetSummaryAsync(string id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CustomerListItemDto>> FindByPhoneAsync(
        string? phone,
        string? excludeId,
        CancellationToken cancellationToken = default);

    Task<CustomerDetailDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    Task<RecordResult<CustomerDetailDto>> CreateAsync(
        CreateCustomerRequest request,
        CancellationToken cancellationToken = default);

    Task<RecordResult<CustomerDetailDto>> UpdateAsync(
        string id,
        UpdateCustomerRequest request,
        CancellationToken cancellationToken = default);

    Task<CustomerDeleteResult> DeleteAsync(string id, CancellationToken cancellationToken = default);
}

/// <summary>A customer list, or a stable error code (<c>VALIDATION_FAILED</c>, <c>OFFICE_TOOLS_NOT_ALLOWED</c>).</summary>
public sealed record CustomerListOutcome(PaginatedResponse<CustomerListItemDto>? Page, string? ErrorCode)
{
    public static CustomerListOutcome Ok(PaginatedResponse<CustomerListItemDto> page) => new(page, null);

    public static CustomerListOutcome Fail(string code) => new(null, code);
}

public enum CustomerDeleteResult
{
    Deleted = 0,
    NotFound,

    /// <summary>Customer still has orders (FK restrict). API: 409 CUSTOMER_HAS_ORDERS.</summary>
    HasOrders
}
