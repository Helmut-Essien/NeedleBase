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

    /// <summary>Regulars or not seen lately, one page. Owner/Manager and office tools.</summary>
    Task<CustomerInsightsOutcome> InsightsAsync(
        string? kind,
        int? days,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>The same list for a CSV: at most <paramref name="maxRows"/> rows, with the real total.</summary>
    Task<CustomerInsightsOutcome> InsightsExportAsync(
        string? kind,
        int? days,
        int maxRows,
        CancellationToken cancellationToken = default);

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

/// <summary>
/// An insights page or CSV, or a stable error code
/// (<c>INSIGHTS_FORBIDDEN</c>, <c>OFFICE_TOOLS_NOT_ALLOWED</c>, <c>VALIDATION_FAILED</c>).
/// </summary>
public sealed record CustomerInsightsOutcome(
    PaginatedResponse<CustomerInsightRowDto>? Page,
    IReadOnlyList<CustomerInsightRowDto>? Rows,
    int TotalCount,
    string? ErrorCode,
    string? Kind,
    int? Days)
{
    public static CustomerInsightsOutcome Ok(PaginatedResponse<CustomerInsightRowDto> page, string kind, int? days) =>
        new(page, page.Data, page.TotalCount, null, kind, days);

    public static CustomerInsightsOutcome Export(IReadOnlyList<CustomerInsightRowDto> rows, int total, string kind, int? days) =>
        new(null, rows, total, null, kind, days);

    public static CustomerInsightsOutcome Fail(string code) => new(null, null, 0, code, null, null);
}

public enum CustomerDeleteResult
{
    Deleted = 0,
    NotFound,

    /// <summary>Customer still has orders (FK restrict). API: 409 CUSTOMER_HAS_ORDERS.</summary>
    HasOrders
}
