using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Dashboard;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Contracts.Audit;
using NeedleBase.Application.Contracts.WhatsApp;
using NeedleBase.Application.Contracts.Licensing;

namespace NeedleBase.Web.Services;

/// <summary>Typed Api calls used by the web pages (all data over HTTP; no DbContext in Web).</summary>
public interface INeedleBaseApi
{
    Task<ApiResult<DashboardSummaryDto>> GetDashboardAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<PaginatedResponse<OrderListItemDto>>> ListOrdersAsync(OrderQuery query, CancellationToken cancellationToken = default);

    Task<ApiResult<OrderDetailDto>> GetOrderAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>A customer's measurement sets (newest first), for the order form's profile pick (WC3).</summary>
    Task<ApiResult<PaginatedResponse<NeedleBase.Application.Contracts.Measurements.MeasurementListItemDto>>> ListCustomerMeasurementsAsync(string customerId, CancellationToken cancellationToken = default);

    /// <summary>New order (web create forms, WC1). The request's client id makes a re-post return the saved order.</summary>
    Task<ApiResult<OrderDetailDto>> CreateOrderAsync(CreateOrderRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<OrderDetailDto>> UpdateOrderAsync(string id, UpdateOrderRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<OrderDetailDto>> UpdateOrderAssigneeAsync(string id, UpdateOrderAssigneeRequest request, CancellationToken cancellationToken = default);
    Task<ApiResult<OrderDetailDto>> UpdateOrderStatusAsync(string id, UpdateOrderStatusRequest request, CancellationToken cancellationToken = default);

    /// <summary>Bulk status change (web-plan O3). Owner/Manager and Workshop office tools.</summary>
    Task<ApiResult<BulkOrdersResult>> BulkSetStatusAsync(BulkOrderStatusRequest request, CancellationToken cancellationToken = default);

    /// <summary>Bulk assign or clear (web-plan O3). Blank <c>AssignedToUserId</c> clears the assignee.</summary>
    Task<ApiResult<BulkOrdersResult>> BulkSetAssigneeAsync(BulkOrderAssigneeRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<OrderPaymentsDto>> GetOrderPaymentsAsync(string orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Customer list. <paramref name="sort"/> is <c>name</c>, <c>lastVisit</c>, <c>spend</c> or <c>owes</c>
    /// (blank is name). Spend needs office tools. Owes and the owes filter are for Owner/Manager.
    /// </summary>
    Task<ApiResult<PaginatedResponse<CustomerListItemDto>>> ListCustomersAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default,
        string? sort = null,
        bool owes = false,
        bool activeOrder = false);

    Task<ApiResult<CustomerDetailDto>> GetCustomerAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>History for the customer page (C2): figures, newest orders and payments, latest measurement per garment.</summary>
    Task<ApiResult<CustomerSummaryDto>> GetCustomerSummaryAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Regulars (<paramref name="kind"/> <c>regulars</c>) or not seen lately (<c>lapsed</c>, <paramref name="days"/> 90, 180 or 365).
    /// Owner/Manager and office tools.
    /// </summary>
    Task<ApiResult<PaginatedResponse<CustomerInsightRowDto>>> CustomerInsightsAsync(
        string kind,
        int? days,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>Upload a CSV/XLSX for customer import (C5). Multipart field name is <c>file</c>.</summary>
    Task<ApiResult<ImportPreviewDto>> PreviewCustomerImportAsync(
        Stream content, string fileName, CancellationToken cancellationToken = default);

    Task<ApiResult<ImportValidationDto>> ValidateCustomerImportAsync(
        string importId, ImportMappingRequest mapping, CancellationToken cancellationToken = default);

    Task<ApiResult<ImportCommitDto>> CommitCustomerImportAsync(
        string importId, string? duplicates, CancellationToken cancellationToken = default);

    Task<ApiResult<ImportUndoDto>> UndoCustomerImportAsync(string importId, CancellationToken cancellationToken = default);

    /// <summary>Customers with the same number (any formatting), for the non-blocking duplicate warning (WC2).</summary>
    Task<ApiResult<IReadOnlyList<CustomerListItemDto>>> FindCustomersByPhoneAsync(string phone, string? excludeId = null, CancellationToken cancellationToken = default);

    /// <summary>The customer's current email opt-in state (who/when included), for the edit form (WC2).</summary>
    Task<ApiResult<CustomerEmailConsentDto>> GetEmailConsentAsync(string customerId, CancellationToken cancellationToken = default);

    /// <summary>New customer (web create forms, WC1). The request's client id makes a re-post return the saved customer.</summary>
    Task<ApiResult<CustomerDetailDto>> CreateCustomerAsync(CreateCustomerRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<CustomerDetailDto>> UpdateCustomerAsync(string id, UpdateCustomerRequest request, CancellationToken cancellationToken = default);

    /// <summary>Records the customer's email opt-in/out with who and when (Owner/Manager; allowed while read-only).</summary>
    Task<ApiResult<CustomerEmailConsentDto>> SetEmailConsentAsync(string customerId, bool optedIn, CancellationToken cancellationToken = default);

    /// <summary>Records a payment on an order (Owner/Manager). The request's client id makes a re-post safe.</summary>
    Task<ApiResult<PaymentDto>> RecordPaymentAsync(string orderId, RecordPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Voids a payment; it stays on record and stops counting (Owner/Manager).</summary>
    Task<ApiResult<PaymentDto>> VoidPaymentAsync(string paymentId, VoidPaymentRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<PaginatedResponse<PaymentListItemDto>>> ListPaymentsAsync(int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Who owes me (Owner/Manager; every paid plan). Filters and paging on the query.</summary>
    Task<ApiResult<OwedListResponse>> GetOwedAsync(OwedQuery query, CancellationToken cancellationToken = default);

    /// <summary>Records that a reminder draft was opened (WhatsApp/email; drafts only, nothing is sent).</summary>
    Task<ApiResult<bool>> RecordOwedReminderAsync(string customerId, string channel, CancellationToken cancellationToken = default);

    /// <summary>A customer's statement over a period (Owner/Manager; Workshop office tools). Null bound = all time.</summary>
    Task<ApiResult<CustomerStatementDto>> GetCustomerStatementAsync(string customerId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default);

    /// <summary>The dashboard "Top owing" feed (Owner/Manager; every paid plan).</summary>
    Task<ApiResult<IReadOnlyList<TopOwingCustomerDto>>> GetTopOwingAsync(int take = 5, CancellationToken cancellationToken = default);

    Task<ApiResult<IReadOnlyList<StaffNameDto>>> GetStaffNamesAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<PaginatedResponse<AuditEventDto>>> ListActivityAsync(AuditQuery query, CancellationToken cancellationToken = default);

    Task<ApiResult<StaffOverviewDto>> GetStaffAsync(CancellationToken cancellationToken = default);

    /// <summary>Team overview → Right now (Owner/Manager).</summary>
    Task<ApiResult<StaffNowOverviewDto>> GetStaffOverviewNowAsync(CancellationToken cancellationToken = default);

    /// <summary>Team overview → Finished for Accra from/to (Owner/Manager, Workshop+).</summary>
    Task<ApiResult<StaffFinishedOverviewDto>> GetStaffOverviewFinishedAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Team overview → Who can do what (Owner/Manager).</summary>
    Task<ApiResult<StaffPermissionsDto>> GetStaffPermissionsAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<CreatedInvitationDto>> InviteAsync(CreateInvitationRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<bool>> RevokeInviteAsync(string invitationId, CancellationToken cancellationToken = default);

    Task<ApiResult<StaffMemberDto>> ChangeStaffRoleAsync(string userId, string role, CancellationToken cancellationToken = default);

    Task<ApiResult<StaffMemberDto>> SetStaffActiveAsync(string userId, bool active, CancellationToken cancellationToken = default);

    /// <summary>Owner: move a member's open orders to another active member, or unassign them (toUserId null).</summary>
    Task<ApiResult<ReassignOrdersResultDto>> ReassignOrdersAsync(string userId, string? toUserId, CancellationToken cancellationToken = default);

    /// <summary>New tokens for this browser (every other session is signed out).</summary>
    Task<ApiResult<AuthSessionPayload>> ChangePasswordAsync(NeedleBase.Application.Contracts.Auth.ChangePasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>Delete the signed-in account (staff) or close the shop (owner). 204 on success.</summary>
    Task<ApiResult<bool>> DeleteAccountAsync(NeedleBase.Application.Contracts.Auth.DeleteAccountRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<WhatsAppSettingsDto>> GetWhatsAppSettingsAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<WhatsAppSettingsDto>> UpdateWhatsAppSettingsAsync(UpdateWhatsAppSettingsRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<WhatsAppConsentDto>> GetWhatsAppConsentAsync(string customerId, CancellationToken cancellationToken = default);

    Task<ApiResult<WhatsAppConsentDto>> SetWhatsAppConsentAsync(string customerId, bool optedIn, CancellationToken cancellationToken = default);

    Task<ApiResult<WhatsAppMessagePageDto>> ListWhatsAppMessagesAsync(string? orderId, int page, CancellationToken cancellationToken = default);

    /// <summary>Tap-to-send audit ("opened", not "sent"); best effort.</summary>
    Task<ApiResult<bool>> RecordWhatsAppOpenedAsync(string orderId, string? status, CancellationToken cancellationToken = default);

    /// <summary>The shop's license status (banner + Owner license page). Never includes the key.</summary>
    Task<ApiResult<SubscriptionStatusDto>> GetSubscriptionAsync(CancellationToken cancellationToken = default);

    /// <summary>Owner: attach a license key (shops created before licensing, or a replacement key).</summary>
    Task<ApiResult<SubscriptionStatusDto>> AttachLicenseAsync(string licenseKey, CancellationToken cancellationToken = default);

    /// <summary>Owner: download a JSON export of the shop's Business Data (works while read-only).</summary>
    Task<ApiResult<(byte[] Bytes, string FileName)>> DownloadExportAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads a document the Api builds (CSV or PDF; web-plan D1). <paramref name="apiPath"/> is a relative
    /// <c>api/...</c> path with its query string; the page streams the bytes on with <c>File(...)</c>.
    /// </summary>
    Task<ApiResult<DownloadedDocument>> DownloadDocumentAsync(string apiPath, string fallbackFileName, CancellationToken cancellationToken = default);

    /// <summary>Owner/Manager on Workshop+: one month's money and orders (<c>yyyy-MM</c>, blank = this month).</summary>
    Task<ApiResult<MonthlyReportDto>> GetMonthlyReportAsync(string? month, CancellationToken cancellationToken = default);

    /// <summary>Owner/Manager on Workshop+: money, orders and garments for an Accra date range (<c>yyyy-MM-dd</c>).</summary>
    Task<ApiResult<RangeReportDto>> GetRangeReportAsync(string from, string to, CancellationToken cancellationToken = default);

    /// <summary>Workshop+: calendar days of due dates, fittings and overdue (Accra, at most 62 days).</summary>
    Task<ApiResult<NeedleBase.Application.Contracts.Production.ProductionCalendarDto>> GetProductionCalendarAsync(
        string from, string to, string? who, CancellationToken cancellationToken = default);

    /// <summary>Owner/Manager on Workshop+: staff rows for the next few days.</summary>
    Task<ApiResult<NeedleBase.Application.Contracts.Production.ProductionWorkloadDto>> GetProductionWorkloadAsync(
        string from, int days, CancellationToken cancellationToken = default);

    /// <summary>Workshop+: one order's job sheet. No phone and no money.</summary>
    Task<ApiResult<NeedleBase.Application.Contracts.Production.JobSheetDto>> GetJobSheetAsync(
        string orderId, CancellationToken cancellationToken = default);

    /// <summary>Owner/Manager + Production: active shop-display links (no secrets).</summary>
    Task<ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Production.DisplayTokenDto>>> ListDisplayTokensAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Create a display link; plaintext token returned once.</summary>
    Task<ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenCreatedDto>> CreateDisplayTokenAsync(
        NeedleBase.Application.Contracts.Production.CreateDisplayTokenRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenDto>> RevokeDisplayTokenAsync(
        string id, CancellationToken cancellationToken = default);

    /// <summary>Anonymous TV board by plaintext token (works without a signed-in cookie).</summary>
    Task<ApiResult<NeedleBase.Application.Contracts.Production.ShopDisplayBoardDto>> GetShopDisplayBoardAsync(
        string token, CancellationToken cancellationToken = default);

    /// <summary>Expenses (Owner/Manager on a plan with reports): a page plus totals over the whole filter.</summary>
    Task<ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseListResponse>> GetExpensesAsync(
        NeedleBase.Application.Contracts.Expenses.ExpenseListQuery query, CancellationToken cancellationToken = default);

    Task<ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> GetExpenseAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Records an expense; the same client id twice returns the saved one (double submit is safe).</summary>
    Task<ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> RecordExpenseAsync(
        NeedleBase.Application.Contracts.Expenses.RecordExpenseRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> VoidExpenseAsync(
        string id, NeedleBase.Application.Contracts.Expenses.VoidExpenseRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Order list filters (server-side paging/filtering; O1/O2 date and money filters as query text).</summary>
public sealed record OrderQuery(
    int Page = 1,
    int PageSize = PaginationDefaults.DefaultPageSize,
    string? Search = null,
    string? Status = null,
    string? Sort = null,
    string? AssignedTo = null,
    string? DueFrom = null,
    string? DueTo = null,
    string? CreatedFrom = null,
    string? CreatedTo = null,
    decimal? MinTotal = null,
    decimal? MaxTotal = null,
    bool HasBalance = false,
    bool Overdue = false,
    string? FittingFrom = null,
    string? FittingTo = null,
    bool IncludePieces = false);
