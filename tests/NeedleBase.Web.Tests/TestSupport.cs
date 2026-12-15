using NeedleBase.Application.Contracts.Audit;
using System.Collections.Concurrent;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Dashboard;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Contracts.WhatsApp;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>In-memory INeedleBaseApi: records every call; each method answers from a settable delegate.</summary>
public sealed class FakeApi : INeedleBaseApi
{
    public ConcurrentQueue<string> Calls { get; } = new();
    public ConcurrentQueue<OrderQuery> OrderQueries { get; } = new();

    public Func<ApiResult<DashboardSummaryDto>> Dashboard { get; set; } = () => ApiResult<DashboardSummaryDto>.Ok(Data.Summary(withMoney: true));
    public Func<OrderQuery, ApiResult<PaginatedResponse<OrderListItemDto>>> Orders { get; set; } = q => ApiResult<PaginatedResponse<OrderListItemDto>>.Ok(Data.Page<OrderListItemDto>([]));
    public Func<string, ApiResult<OrderDetailDto>> Order { get; set; } = id => ApiResult<OrderDetailDto>.Ok(Data.Detail(id));
    public Func<string, UpdateOrderStatusRequest, ApiResult<OrderDetailDto>> UpdateStatus { get; set; } = (id, r) => ApiResult<OrderDetailDto>.Ok(Data.Detail(id, r.Status));
    public Func<ApiResult<OrderPaymentsDto>> OrderPayments { get; set; } = () => ApiResult<OrderPaymentsDto>.Ok(new OrderPaymentsDto("o1", "New", 100m, 40m, []));
    public Func<ApiResult<PaginatedResponse<PaymentListItemDto>>> Payments { get; set; } = () => ApiResult<PaginatedResponse<PaymentListItemDto>>.Ok(Data.Page<PaymentListItemDto>([]));
    public ConcurrentQueue<NeedleBase.Application.Contracts.Owed.OwedQuery> OwedQueries { get; } = new();
    public Func<NeedleBase.Application.Contracts.Owed.OwedQuery, ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>> Owed { get; set; } =
        q => ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>.Ok(Data.OwedEmpty());
    public Func<ApiResult<PaginatedResponse<CustomerListItemDto>>> Customers { get; set; } = () => ApiResult<PaginatedResponse<CustomerListItemDto>>.Ok(Data.Page<CustomerListItemDto>([]));
    public Func<AuditQuery, ApiResult<PaginatedResponse<AuditEventDto>>> Activity { get; set; } = q => ApiResult<PaginatedResponse<AuditEventDto>>.Ok(Data.Page<AuditEventDto>([]));
    public Func<ApiResult<IReadOnlyList<StaffNameDto>>> Staff { get; set; } = () => ApiResult<IReadOnlyList<StaffNameDto>>.Ok([]);
    public UpdateOrderStatusRequest? LastUpdate { get; private set; }
    public Func<string, UpdateOrderAssigneeRequest, ApiResult<OrderDetailDto>> UpdateAssignee { get; set; } = (id, r) => ApiResult<OrderDetailDto>.Ok(Data.Detail(id, assignee: r.AssignedToUserId));
    public UpdateOrderAssigneeRequest? LastAssign { get; private set; }

    public Func<ApiResult<StaffOverviewDto>> StaffOverview { get; set; } = () => ApiResult<StaffOverviewDto>.Ok(new StaffOverviewDto([], [], true));
    public Func<CreateInvitationRequest, ApiResult<CreatedInvitationDto>>? Invite { get; set; }
    public Func<NeedleBase.Application.Contracts.Auth.ChangePasswordRequest, ApiResult<AuthSessionPayload>>? ChangePassword { get; set; }
    public Task<ApiResult<StaffOverviewDto>> GetStaffAsync(CancellationToken c = default) { Calls.Enqueue("staff"); return Task.FromResult(StaffOverview()); }
    public Func<ApiResult<StaffNowOverviewDto>> StaffNow { get; set; } = () =>
        ApiResult<StaffNowOverviewDto>.Ok(new StaffNowOverviewDto([], JustYou: true));
    public Func<DateOnly, DateOnly, ApiResult<StaffFinishedOverviewDto>> StaffFinished { get; set; } =
        (from, to) => ApiResult<StaffFinishedOverviewDto>.Ok(new StaffFinishedOverviewDto([], from, to, null));
    public Func<ApiResult<StaffPermissionsDto>> StaffPermissions { get; set; } = () =>
        ApiResult<StaffPermissionsDto>.Ok(NeedleBase.Application.Staff.StaffTeamRules.Permissions());
    public Task<ApiResult<StaffNowOverviewDto>> GetStaffOverviewNowAsync(CancellationToken c = default)
    {
        Calls.Enqueue("staff-now");
        return Task.FromResult(StaffNow());
    }
    public Task<ApiResult<StaffFinishedOverviewDto>> GetStaffOverviewFinishedAsync(
        DateOnly from, DateOnly to, CancellationToken c = default)
    {
        Calls.Enqueue($"staff-finished:{from:yyyy-MM-dd}:{to:yyyy-MM-dd}");
        return Task.FromResult(StaffFinished(from, to));
    }
    public Task<ApiResult<StaffPermissionsDto>> GetStaffPermissionsAsync(CancellationToken c = default)
    {
        Calls.Enqueue("staff-permissions");
        return Task.FromResult(StaffPermissions());
    }
    public Task<ApiResult<CreatedInvitationDto>> InviteAsync(CreateInvitationRequest r, CancellationToken c = default) { Calls.Enqueue("invite"); return Task.FromResult(Invite?.Invoke(r) ?? throw new InvalidOperationException("Invite not stubbed")); }
    public Task<ApiResult<bool>> RevokeInviteAsync(string id, CancellationToken c = default) { Calls.Enqueue("revoke:" + id); return Task.FromResult(ApiResult<bool>.Ok(true)); }
    public Task<ApiResult<StaffMemberDto>> ChangeStaffRoleAsync(string userId, string role, CancellationToken c = default) { Calls.Enqueue($"role:{userId}:{role}"); throw new InvalidOperationException("Role not stubbed"); }
    public Task<ApiResult<StaffMemberDto>> SetStaffActiveAsync(string userId, bool active, CancellationToken c = default) { Calls.Enqueue($"active:{userId}:{active}"); throw new InvalidOperationException("Active not stubbed"); }
    public Func<string, string?, ApiResult<ReassignOrdersResultDto>>? Reassign { get; set; }
    public Task<ApiResult<ReassignOrdersResultDto>> ReassignOrdersAsync(string userId, string? toUserId, CancellationToken c = default) { Calls.Enqueue($"reassign:{userId}:{toUserId}"); return Task.FromResult(Reassign?.Invoke(userId, toUserId) ?? throw new InvalidOperationException("Reassign not stubbed")); }
    public Func<ApiResult<WhatsAppSettingsDto>> WhatsAppSettings { get; set; } = () => ApiResult<WhatsAppSettingsDto>.Ok(new WhatsAppSettingsDto(false, false, [], [], 2, null));
    public Func<UpdateWhatsAppSettingsRequest, ApiResult<WhatsAppSettingsDto>>? UpdateWhatsApp { get; set; }
    public Func<string, ApiResult<WhatsAppConsentDto>> Consent { get; set; } = id => ApiResult<WhatsAppConsentDto>.Ok(new WhatsAppConsentDto(id, false, null, null));
    public Func<ApiResult<WhatsAppMessagePageDto>> WhatsAppMessages { get; set; } = () => ApiResult<WhatsAppMessagePageDto>.Ok(new WhatsAppMessagePageDto([], 1, 50, false));
    public ConcurrentQueue<(string OrderId, string? Status)> Opened { get; } = new();
    public ConcurrentQueue<(string CustomerId, bool OptedIn)> ConsentChanges { get; } = new();
    public Task<ApiResult<WhatsAppSettingsDto>> GetWhatsAppSettingsAsync(CancellationToken c = default) { Calls.Enqueue("wa-settings"); return Task.FromResult(WhatsAppSettings()); }
    public Task<ApiResult<WhatsAppSettingsDto>> UpdateWhatsAppSettingsAsync(UpdateWhatsAppSettingsRequest r, CancellationToken c = default) { Calls.Enqueue("wa-settings-put"); return Task.FromResult(UpdateWhatsApp?.Invoke(r) ?? throw new InvalidOperationException("UpdateWhatsApp not stubbed")); }
    public Task<ApiResult<WhatsAppConsentDto>> GetWhatsAppConsentAsync(string id, CancellationToken c = default) { Calls.Enqueue("wa-consent"); return Task.FromResult(Consent(id)); }
    public Task<ApiResult<WhatsAppConsentDto>> SetWhatsAppConsentAsync(string id, bool optedIn, CancellationToken c = default) { Calls.Enqueue("wa-consent-put"); ConsentChanges.Enqueue((id, optedIn)); return Task.FromResult(ApiResult<WhatsAppConsentDto>.Ok(new WhatsAppConsentDto(id, optedIn, "staff", DateTimeOffset.UtcNow))); }
    public Task<ApiResult<WhatsAppMessagePageDto>> ListWhatsAppMessagesAsync(string? orderId, int page, CancellationToken c = default) { Calls.Enqueue("wa-messages"); return Task.FromResult(WhatsAppMessages()); }
    public Task<ApiResult<bool>> RecordWhatsAppOpenedAsync(string orderId, string? status, CancellationToken c = default) { Calls.Enqueue("wa-opened"); Opened.Enqueue((orderId, status)); return Task.FromResult(ApiResult<bool>.Ok(true)); }
    public Task<ApiResult<AuthSessionPayload>> ChangePasswordAsync(NeedleBase.Application.Contracts.Auth.ChangePasswordRequest r, CancellationToken c = default) { Calls.Enqueue("change-password"); return Task.FromResult(ChangePassword?.Invoke(r) ?? throw new InvalidOperationException("ChangePassword not stubbed")); }
    public Func<NeedleBase.Application.Contracts.Auth.DeleteAccountRequest, ApiResult<bool>>? DeleteAccount { get; set; }
    public Task<ApiResult<bool>> DeleteAccountAsync(NeedleBase.Application.Contracts.Auth.DeleteAccountRequest r, CancellationToken c = default) { Calls.Enqueue("delete-account"); return Task.FromResult(DeleteAccount?.Invoke(r) ?? throw new InvalidOperationException("DeleteAccount not stubbed")); }
    public Task<ApiResult<DashboardSummaryDto>> GetDashboardAsync(CancellationToken c = default) { Calls.Enqueue("dashboard"); return Task.FromResult(Dashboard()); }
    public Task<ApiResult<PaginatedResponse<OrderListItemDto>>> ListOrdersAsync(OrderQuery q, CancellationToken c = default) { Calls.Enqueue("orders"); OrderQueries.Enqueue(q); return Task.FromResult(Orders(q)); }
    public Task<ApiResult<OrderDetailDto>> GetOrderAsync(string id, CancellationToken c = default) { Calls.Enqueue("order"); return Task.FromResult(Order(id)); }
    public UpdateOrderRequest? LastEdit { get; private set; }
    public Func<string, UpdateOrderRequest, ApiResult<OrderDetailDto>>? UpdateOrder { get; set; }
    public Task<ApiResult<OrderDetailDto>> UpdateOrderAsync(string id, UpdateOrderRequest r, CancellationToken c = default) { Calls.Enqueue("edit"); LastEdit = r; return Task.FromResult(UpdateOrder?.Invoke(id, r) ?? ApiResult<OrderDetailDto>.Offline()); }
    public Task<ApiResult<OrderDetailDto>> UpdateOrderAssigneeAsync(string id, UpdateOrderAssigneeRequest r, CancellationToken c = default) { Calls.Enqueue("assign"); LastAssign = r; return Task.FromResult(UpdateAssignee(id, r)); }
    public Task<ApiResult<OrderDetailDto>> UpdateOrderStatusAsync(string id, UpdateOrderStatusRequest r, CancellationToken c = default) { Calls.Enqueue("status"); LastUpdate = r; return Task.FromResult(UpdateStatus(id, r)); }
    public BulkOrderStatusRequest? LastBulkStatus { get; private set; }
    public BulkOrderAssigneeRequest? LastBulkAssignee { get; private set; }
    public Func<BulkOrderStatusRequest, ApiResult<BulkOrdersResult>>? BulkStatus { get; set; }
    public Func<BulkOrderAssigneeRequest, ApiResult<BulkOrdersResult>>? BulkAssignee { get; set; }
    public Task<ApiResult<BulkOrdersResult>> BulkSetStatusAsync(BulkOrderStatusRequest r, CancellationToken c = default)
    {
        Calls.Enqueue("bulk-status");
        LastBulkStatus = r;
        return Task.FromResult(BulkStatus?.Invoke(r) ?? throw new InvalidOperationException("BulkStatus not stubbed"));
    }
    public Task<ApiResult<BulkOrdersResult>> BulkSetAssigneeAsync(BulkOrderAssigneeRequest r, CancellationToken c = default)
    {
        Calls.Enqueue("bulk-assignee");
        LastBulkAssignee = r;
        return Task.FromResult(BulkAssignee?.Invoke(r) ?? throw new InvalidOperationException("BulkAssignee not stubbed"));
    }
    public Task<ApiResult<OrderPaymentsDto>> GetOrderPaymentsAsync(string id, CancellationToken c = default) { Calls.Enqueue("orderPayments"); return Task.FromResult(OrderPayments()); }
    public (string? Search, string? Sort, bool Owes, bool ActiveOrder)? LastCustomerList { get; private set; }
    public Task<ApiResult<PaginatedResponse<CustomerListItemDto>>> ListCustomersAsync(
        string? s, int p, int ps, CancellationToken c = default, string? sort = null, bool owes = false, bool activeOrder = false)
    { Calls.Enqueue("customers"); LastCustomerList = (s, sort, owes, activeOrder); return Task.FromResult(Customers()); }
    public Task<ApiResult<PaginatedResponse<PaymentListItemDto>>> ListPaymentsAsync(int p, int ps, CancellationToken c = default) { Calls.Enqueue("payments"); return Task.FromResult(Payments()); }
    public Task<ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>> GetOwedAsync(NeedleBase.Application.Contracts.Owed.OwedQuery q, CancellationToken c = default)
    { Calls.Enqueue("owed"); OwedQueries.Enqueue(q); return Task.FromResult(Owed(q)); }
    public ConcurrentQueue<(string CustomerId, string Channel)> Reminders { get; } = new();
    public Func<string, string, ApiResult<bool>>? RecordReminder { get; set; }
    public Task<ApiResult<bool>> RecordOwedReminderAsync(string customerId, string channel, CancellationToken c = default)
    { Calls.Enqueue("reminder"); Reminders.Enqueue((customerId, channel)); return Task.FromResult(RecordReminder?.Invoke(customerId, channel) ?? ApiResult<bool>.Ok(true)); }
    public Func<string, ApiResult<NeedleBase.Application.Contracts.Owed.CustomerStatementDto>> Statement { get; set; } =
        id => ApiResult<NeedleBase.Application.Contracts.Owed.CustomerStatementDto>.Ok(Data.Statement());
    public (string CustomerId, DateOnly? From, DateOnly? To)? LastStatement { get; private set; }
    public Task<ApiResult<NeedleBase.Application.Contracts.Owed.CustomerStatementDto>> GetCustomerStatementAsync(string customerId, DateOnly? from, DateOnly? to, CancellationToken c = default)
    { Calls.Enqueue("statement"); LastStatement = (customerId, from, to); return Task.FromResult(Statement(customerId)); }
    public Func<ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Owed.TopOwingCustomerDto>>> TopOwing { get; set; } =
        () => ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Owed.TopOwingCustomerDto>>.Ok(Data.TopOwing());
    public Task<ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Owed.TopOwingCustomerDto>>> GetTopOwingAsync(int take = 5, CancellationToken c = default)
    { Calls.Enqueue("top-owing:" + take); return Task.FromResult(TopOwing()); }
    public Task<ApiResult<IReadOnlyList<StaffNameDto>>> GetStaffNamesAsync(CancellationToken c = default) { Calls.Enqueue("staff"); return Task.FromResult(Staff()); }
    public Func<ApiResult<SubscriptionStatusDto>> Subscription { get; set; } = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked);
    public Func<string, ApiResult<SubscriptionStatusDto>>? Attach { get; set; }
    public Task<ApiResult<SubscriptionStatusDto>> GetSubscriptionAsync(CancellationToken c = default) { Calls.Enqueue("subscription"); return Task.FromResult(Subscription()); }
    public Task<ApiResult<SubscriptionStatusDto>> AttachLicenseAsync(string key, CancellationToken c = default) { Calls.Enqueue("attach:" + key); return Task.FromResult(Attach?.Invoke(key) ?? throw new InvalidOperationException("Attach not stubbed")); }
    public Func<ApiResult<(byte[] Bytes, string FileName)>>? Export { get; set; }
    public Task<ApiResult<(byte[] Bytes, string FileName)>> DownloadExportAsync(CancellationToken c = default)
    {
        Calls.Enqueue("export");
        return Task.FromResult(Export?.Invoke()
            ?? ApiResult<(byte[] Bytes, string FileName)>.Ok((System.Text.Encoding.UTF8.GetBytes("{}"), "export.json")));
    }
    public Func<string, ApiResult<DownloadedDocument>>? Document { get; set; }
    public Task<ApiResult<DownloadedDocument>> DownloadDocumentAsync(string apiPath, string fallbackFileName, CancellationToken c = default)
    {
        Calls.Enqueue("document:" + apiPath);
        return Task.FromResult(Document?.Invoke(apiPath)
            ?? ApiResult<DownloadedDocument>.Ok(new DownloadedDocument([], fallbackFileName, "text/csv; charset=utf-8", false)));
    }
    public Func<string?, ApiResult<NeedleBase.Application.Contracts.Reports.MonthlyReportDto>> MonthlyReport { get; set; } =
        _ => ApiResult<NeedleBase.Application.Contracts.Reports.MonthlyReportDto>.Ok(Data.Report());
    public ConcurrentQueue<NeedleBase.Application.Contracts.Expenses.ExpenseListQuery> ExpenseQueries { get; } = new();
    public ConcurrentQueue<NeedleBase.Application.Contracts.Expenses.RecordExpenseRequest> RecordedExpenses { get; } = new();
    public Func<NeedleBase.Application.Contracts.Expenses.ExpenseListQuery, ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseListResponse>> Expenses { get; set; } =
        q => ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseListResponse>.Ok(Data.ExpenseList([]));
    public Func<string, ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> Expense { get; set; } =
        id => ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>.Ok(Data.Expense(id));
    public Func<NeedleBase.Application.Contracts.Expenses.RecordExpenseRequest, ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> RecordExpense { get; set; } =
        r => ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>.Ok(Data.Expense(r.Id ?? "e-new", r.Amount, r.Category));
    public Func<string, NeedleBase.Application.Contracts.Expenses.VoidExpenseRequest, ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> VoidExpense { get; set; } =
        (id, r) => ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>.Ok(Data.Expense(id) with { IsVoided = true, VoidReason = r.Reason });
    public Task<ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseListResponse>> GetExpensesAsync(NeedleBase.Application.Contracts.Expenses.ExpenseListQuery q, CancellationToken c = default)
    { Calls.Enqueue("expenses:" + (q.OrderId ?? q.Month)); ExpenseQueries.Enqueue(q); return Task.FromResult(Expenses(q)); }
    public Task<ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> GetExpenseAsync(string id, CancellationToken c = default) { Calls.Enqueue("expense:" + id); return Task.FromResult(Expense(id)); }
    public Task<ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> RecordExpenseAsync(NeedleBase.Application.Contracts.Expenses.RecordExpenseRequest r, CancellationToken c = default)
    { Calls.Enqueue("record-expense"); RecordedExpenses.Enqueue(r); return Task.FromResult(RecordExpense(r)); }
    public Task<ApiResult<NeedleBase.Application.Contracts.Expenses.ExpenseDto>> VoidExpenseAsync(string id, NeedleBase.Application.Contracts.Expenses.VoidExpenseRequest r, CancellationToken c = default)
    { Calls.Enqueue("void-expense:" + id); return Task.FromResult(VoidExpense(id, r)); }
    public Task<ApiResult<NeedleBase.Application.Contracts.Reports.MonthlyReportDto>> GetMonthlyReportAsync(string? month, CancellationToken c = default) { Calls.Enqueue("report:" + month); return Task.FromResult(MonthlyReport(month)); }
    public Func<string, string, ApiResult<NeedleBase.Application.Contracts.Reports.RangeReportDto>> RangeReport { get; set; } =
        (from, to) => ApiResult<NeedleBase.Application.Contracts.Reports.RangeReportDto>.Ok(Data.Range(from, to));
    public Task<ApiResult<NeedleBase.Application.Contracts.Reports.RangeReportDto>> GetRangeReportAsync(string from, string to, CancellationToken c = default)
    { Calls.Enqueue("range:" + from + ":" + to); return Task.FromResult(RangeReport(from, to)); }
    // Web create forms (WC1): write calls, captured for assertions.
    public ConcurrentQueue<CreateCustomerRequest> CreatedCustomers { get; } = new();
    public ConcurrentQueue<CreateOrderRequest> CreatedOrders { get; } = new();
    public ConcurrentQueue<RecordPaymentRequest> RecordedPayments { get; } = new();
    public Func<CreateCustomerRequest, ApiResult<CustomerDetailDto>> CreateCustomer { get; set; } =
        r => ApiResult<CustomerDetailDto>.Ok(Data.Customer(r.Id ?? "c-new", r.Name));
    public Func<string, UpdateCustomerRequest, ApiResult<CustomerDetailDto>> UpdateCustomer { get; set; } =
        (id, r) => ApiResult<CustomerDetailDto>.Ok(Data.Customer(id, r.Name));
    public Func<CreateOrderRequest, ApiResult<OrderDetailDto>> CreateOrder { get; set; } =
        r => ApiResult<OrderDetailDto>.Ok(Data.Detail(r.Id ?? "o-new"));
    public Func<string, RecordPaymentRequest, ApiResult<PaymentDto>> RecordPayment { get; set; } =
        (orderId, r) => ApiResult<PaymentDto>.Ok(Data.Payment(r.Id ?? "p-new", orderId, r.Amount, r.Method));
    public Func<string, VoidPaymentRequest, ApiResult<PaymentDto>> VoidPayment { get; set; } =
        (id, r) => ApiResult<PaymentDto>.Ok(Data.Payment(id, "o1", 100m, "Cash") with { IsVoided = true, VoidReason = r.Reason });
    public Func<string, bool, ApiResult<CustomerEmailConsentDto>> EmailConsent { get; set; } =
        (id, on) => ApiResult<CustomerEmailConsentDto>.Ok(new CustomerEmailConsentDto(id, on, "staff", Data.Modified, true));
    public Func<string, ApiResult<CustomerDetailDto>> Customer { get; set; } = id => ApiResult<CustomerDetailDto>.Ok(Data.Customer(id));
    public Func<string, string?, ApiResult<IReadOnlyList<CustomerListItemDto>>> PhoneMatches { get; set; } =
        (phone, excludeId) => ApiResult<IReadOnlyList<CustomerListItemDto>>.Ok([]);
    public Func<string, ApiResult<CustomerEmailConsentDto>> EmailConsentState { get; set; } =
        id => ApiResult<CustomerEmailConsentDto>.Ok(new CustomerEmailConsentDto(id, false, null, null, true));
    public ConcurrentQueue<(string CustomerId, bool OptedIn)> EmailConsentChanges { get; } = new();
    public UpdateCustomerRequest? LastUpdateCustomer { get; private set; }
    public Task<ApiResult<CustomerDetailDto>> GetCustomerAsync(string id, CancellationToken c = default)
    { Calls.Enqueue("customer:" + id); return Task.FromResult(Customer(id)); }
    public Func<string, ApiResult<CustomerSummaryDto>> CustomerSummary { get; set; } = id => ApiResult<CustomerSummaryDto>.Ok(Data.CustomerSummary(id));
    public Task<ApiResult<CustomerSummaryDto>> GetCustomerSummaryAsync(string id, CancellationToken c = default)
    { Calls.Enqueue("summary:" + id); return Task.FromResult(CustomerSummary(id)); }
    public (string Kind, int? Days, int Page)? LastInsights { get; private set; }
    public Func<string, int?, int, ApiResult<PaginatedResponse<CustomerInsightRowDto>>> Insights { get; set; } =
        (_, _, _) => ApiResult<PaginatedResponse<CustomerInsightRowDto>>.Ok(Data.Page<CustomerInsightRowDto>([]));
    public Task<ApiResult<PaginatedResponse<CustomerInsightRowDto>>> CustomerInsightsAsync(
        string kind, int? days, int page, int pageSize, CancellationToken c = default)
    {
        Calls.Enqueue("insights:" + kind + ":" + days + ":" + page);
        LastInsights = (kind, days, page);
        return Task.FromResult(Insights(kind, days, page));
    }
    public string? LastImportFileName { get; private set; }
    public ImportMappingRequest? LastImportMapping { get; private set; }
    public string? LastImportDuplicates { get; private set; }
    public Func<string?, ApiResult<ImportPreviewDto>> PreviewImport { get; set; } =
        name => ApiResult<ImportPreviewDto>.Ok(new ImportPreviewDto(
            "imp1",
            name ?? "customers.csv",
            ["Name", "Phone", "Email", "Notes"],
            new ImportMappingDto(0, 1, 2, 3),
            [],
            new ImportStatsDto(2, 4)));
    public Func<string, ImportMappingRequest, ApiResult<ImportValidationDto>> ValidateImport { get; set; } =
        (id, _) => ApiResult<ImportValidationDto>.Ok(new ImportValidationDto(id, 2, 0, 0, []));
    public Func<string, string?, ApiResult<ImportCommitDto>> CommitImport { get; set; } =
        (id, _) => ApiResult<ImportCommitDto>.Ok(new ImportCommitDto(id, 2, 0, 0, 0, "2 customers added. 0 skipped (already in NeedleBase). 0 not added (problems)."));
    public Func<string, ApiResult<ImportUndoDto>> UndoImport { get; set; } =
        id => ApiResult<ImportUndoDto>.Ok(new ImportUndoDto(id, 2, 0, "2 customers removed. 0 kept because they already have orders or measurements."));
    public Task<ApiResult<ImportPreviewDto>> PreviewCustomerImportAsync(Stream content, string fileName, CancellationToken c = default)
    {
        Calls.Enqueue("import-preview");
        LastImportFileName = fileName;
        _ = content;
        return Task.FromResult(PreviewImport(fileName));
    }
    public Task<ApiResult<ImportValidationDto>> ValidateCustomerImportAsync(string importId, ImportMappingRequest mapping, CancellationToken c = default)
    {
        Calls.Enqueue("import-validate:" + importId);
        LastImportMapping = mapping;
        return Task.FromResult(ValidateImport(importId, mapping));
    }
    public Task<ApiResult<ImportCommitDto>> CommitCustomerImportAsync(string importId, string? duplicates, CancellationToken c = default)
    {
        Calls.Enqueue("import-commit:" + importId);
        LastImportDuplicates = duplicates;
        return Task.FromResult(CommitImport(importId, duplicates));
    }
    public Task<ApiResult<ImportUndoDto>> UndoCustomerImportAsync(string importId, CancellationToken c = default)
    {
        Calls.Enqueue("import-undo:" + importId);
        return Task.FromResult(UndoImport(importId));
    }
    public Task<ApiResult<IReadOnlyList<CustomerListItemDto>>> FindCustomersByPhoneAsync(string phone, string? excludeId = null, CancellationToken c = default)
    { Calls.Enqueue("phone-matches"); return Task.FromResult(PhoneMatches(phone, excludeId)); }
    public Task<ApiResult<CustomerEmailConsentDto>> GetEmailConsentAsync(string customerId, CancellationToken c = default)
    { Calls.Enqueue("email-consent-get:" + customerId); return Task.FromResult(EmailConsentState(customerId)); }
    public Task<ApiResult<CustomerDetailDto>> CreateCustomerAsync(CreateCustomerRequest r, CancellationToken c = default)
    { Calls.Enqueue("create-customer"); CreatedCustomers.Enqueue(r); return Task.FromResult(CreateCustomer(r)); }
    public Task<ApiResult<CustomerDetailDto>> UpdateCustomerAsync(string id, UpdateCustomerRequest r, CancellationToken c = default)
    { Calls.Enqueue("update-customer:" + id); LastUpdateCustomer = r; return Task.FromResult(UpdateCustomer(id, r)); }
    public Task<ApiResult<CustomerEmailConsentDto>> SetEmailConsentAsync(string customerId, bool optedIn, CancellationToken c = default)
    { Calls.Enqueue("email-consent:" + customerId); EmailConsentChanges.Enqueue((customerId, optedIn)); return Task.FromResult(EmailConsent(customerId, optedIn)); }
    public Task<ApiResult<OrderDetailDto>> CreateOrderAsync(CreateOrderRequest r, CancellationToken c = default)
    { Calls.Enqueue("create-order"); CreatedOrders.Enqueue(r); return Task.FromResult(CreateOrder(r)); }
    public Func<string, ApiResult<PaginatedResponse<NeedleBase.Application.Contracts.Measurements.MeasurementListItemDto>>> Measurements { get; set; } =
        id => ApiResult<PaginatedResponse<NeedleBase.Application.Contracts.Measurements.MeasurementListItemDto>>.Ok(Data.Page<NeedleBase.Application.Contracts.Measurements.MeasurementListItemDto>([]));
    public Task<ApiResult<PaginatedResponse<NeedleBase.Application.Contracts.Measurements.MeasurementListItemDto>>> ListCustomerMeasurementsAsync(string customerId, CancellationToken c = default)
    { Calls.Enqueue("measurements:" + customerId); return Task.FromResult(Measurements(customerId)); }
    public Task<ApiResult<PaymentDto>> RecordPaymentAsync(string orderId, RecordPaymentRequest r, CancellationToken c = default)
    { Calls.Enqueue("record-payment:" + orderId); RecordedPayments.Enqueue(r); return Task.FromResult(RecordPayment(orderId, r)); }
    public Task<ApiResult<PaymentDto>> VoidPaymentAsync(string paymentId, VoidPaymentRequest r, CancellationToken c = default)
    { Calls.Enqueue("void-payment:" + paymentId); return Task.FromResult(VoidPayment(paymentId, r)); }
    public AuditQuery? LastActivityQuery { get; private set; }
    public Task<ApiResult<PaginatedResponse<AuditEventDto>>> ListActivityAsync(AuditQuery q, CancellationToken c = default) { Calls.Enqueue("activity"); LastActivityQuery = q; return Task.FromResult(Activity(q)); }

    public Func<string, string, string?, ApiResult<NeedleBase.Application.Contracts.Production.ProductionCalendarDto>> Calendar { get; set; } =
        (from, to, _) =>
        {
            var start = DateOnly.ParseExact(from, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var end = DateOnly.ParseExact(to, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var days = new List<NeedleBase.Application.Contracts.Production.ProductionCalendarDayDto>();
            for (var day = start; day <= end; day = day.AddDays(1))
            {
                days.Add(new(day, []));
            }

            return ApiResult<NeedleBase.Application.Contracts.Production.ProductionCalendarDto>.Ok(new(start, end, start, days));
        };

    public Func<string, int, ApiResult<NeedleBase.Application.Contracts.Production.ProductionWorkloadDto>> Workload { get; set; } =
        (from, days) =>
        {
            var start = DateOnly.ParseExact(from, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var cells = Enumerable.Range(0, days).Select(i => new NeedleBase.Application.Contracts.Production.ProductionWorkloadCellDto(start.AddDays(i), 0, 0, false)).ToList();
            return ApiResult<NeedleBase.Application.Contracts.Production.ProductionWorkloadDto>.Ok(
                new(start, days, 5, [new(null, "Unassigned", cells, 0, 0)]));
        };

    public Func<string, ApiResult<NeedleBase.Application.Contracts.Production.JobSheetDto>> JobSheet { get; set; } =
        id => ApiResult<NeedleBase.Application.Contracts.Production.JobSheetDto>.Ok(
            new(id, "ABCD1234", "Efua", "Due 07 Dec 2026", "Fitting 08 Dec 2026", null,
                [new("Dress", 1, "cm", null, ["Bust: 92 cm"])]));

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.ProductionCalendarDto>> GetProductionCalendarAsync(string from, string to, string? who, CancellationToken c = default)
    { Calls.Enqueue("calendar"); return Task.FromResult(Calendar(from, to, who)); }

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.ProductionWorkloadDto>> GetProductionWorkloadAsync(string from, int days, CancellationToken c = default)
    { Calls.Enqueue("workload"); return Task.FromResult(Workload(from, days)); }

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.JobSheetDto>> GetJobSheetAsync(string orderId, CancellationToken c = default)
    { Calls.Enqueue("job-sheet"); return Task.FromResult(JobSheet(orderId)); }

    public Func<ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Production.DisplayTokenDto>>> DisplayTokens { get; set; } =
        () => ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Production.DisplayTokenDto>>.Ok([]);

    public Func<NeedleBase.Application.Contracts.Production.CreateDisplayTokenRequest, ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenCreatedDto>> CreateDisplayToken { get; set; } =
        r => ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenCreatedDto>.Ok(
            new("d1", string.IsNullOrWhiteSpace(r.Name) ? "Shop TV" : r.Name!.Trim(), "deadbeef", "/Production/Display?token=deadbeef", Data.Modified));

    public Func<string, ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenDto>> RevokeDisplayToken { get; set; } =
        id => ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenDto>.Ok(new(id, "Shop TV", Data.Modified, null));

    public Func<string, ApiResult<NeedleBase.Application.Contracts.Production.ShopDisplayBoardDto>> ShopDisplayBoard { get; set; } =
        _ => ApiResult<NeedleBase.Application.Contracts.Production.ShopDisplayBoardDto>.Ok(
            new("Ama Stitches", new DateOnly(2026, 12, 8), Data.Modified, [], 0, false, [], 0, false, [], 0, false));

    public Task<ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Production.DisplayTokenDto>>> ListDisplayTokensAsync(CancellationToken c = default)
    { Calls.Enqueue("display-tokens"); return Task.FromResult(DisplayTokens()); }

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenCreatedDto>> CreateDisplayTokenAsync(
        NeedleBase.Application.Contracts.Production.CreateDisplayTokenRequest request, CancellationToken c = default)
    { Calls.Enqueue("display-create"); return Task.FromResult(CreateDisplayToken(request)); }

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenDto>> RevokeDisplayTokenAsync(string id, CancellationToken c = default)
    { Calls.Enqueue("display-revoke:" + id); return Task.FromResult(RevokeDisplayToken(id)); }

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.ShopDisplayBoardDto>> GetShopDisplayBoardAsync(string token, CancellationToken c = default)
    { Calls.Enqueue("display-board:" + token); return Task.FromResult(ShopDisplayBoard(token)); }
}

public static class Data
{
    public static readonly DateTimeOffset Modified = new(2026, 10, 20, 9, 30, 0, TimeSpan.Zero);

    public static DashboardSummaryDto Summary(bool withMoney) =>
        new(3, 1, 2, [new StatusCountDto("New", 3)],
            withMoney ? new DashboardMoneyDto(250m, 2, 0m, 50m) : null,
            new DateOnly(2026, 10, 22),
            [], [],
            withMoney ? [] : null,
            withMoney ? TopOwing() : null,
            true);

    public static PaginatedResponse<T> Page<T>(IReadOnlyList<T> items, int total = -1, int page = 1, int size = 20) =>
        PaginatedResponse<T>.Create(items, total < 0 ? items.Count : total, page, size);

    public static OrderListItemDto Item(string id, string status = "New", string? assignee = null) =>
        new(id, "ORD-" + id, "c1", "Ama Mensah", status, new DateOnly(2026, 10, 25), 100m, Modified, false, assignee);

    public static OrderDetailDto Detail(string id, string status = "New", string? assignee = null) =>
        new(id, "b1", "ORD-1", "c1", "Ama Mensah", "+233245550123", status, null, null, assignee, 100m, null, Modified, Modified, false, []);

    /// <summary>November 2026 (so far, today 26 Nov): 2 orders taken (one part-paid), 1 cancelled, MoMo + cash payments.</summary>
    public static NeedleBase.Application.Contracts.Reports.MonthlyReportDto Report() =>
        NeedleBase.Application.Reports.MonthlyReportCalculator.Build(
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 26),
            [
                new("New", 300m, new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero), 100m),
                new("Ready", 200m, new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero), 200m),
                new("Cancelled", 999m, new DateTimeOffset(2026, 11, 11, 9, 0, 0, TimeSpan.Zero), 0m),
                new("Collected", 150m, new DateTimeOffset(2026, 10, 5, 9, 0, 0, TimeSpan.Zero), 150m)
            ],
            [
                new(100m, "MoMo", new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero)),
                new(200m, "Cash", new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero)),
                new(150m, "Cash", new DateTimeOffset(2026, 10, 5, 10, 0, 0, TimeSpan.Zero))
            ]);

    /// <summary>A range with one order, one payment, one expense and a Slit &amp; kaba line, dated on <paramref name="from"/>.</summary>
    public static NeedleBase.Application.Contracts.Reports.RangeReportDto Range(string from, string to)
    {
        var start = DateOnly.ParseExact(from, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var end = DateOnly.ParseExact(to, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var at = new DateTimeOffset(start.Year, start.Month, start.Day, 9, 0, 0, TimeSpan.Zero);
        return NeedleBase.Application.Reports.RangeReportCalculator.Build(
            start,
            end,
            [new("New", 300m, at, 100m, "o1")],
            [new(100m, "Cash", at, false, "o1")],
            [new(40m, "Materials", start, false)],
            [new("slit_and_kaba", 2, 150m, at, "New")]);
    }

    public static NeedleBase.Application.Contracts.Expenses.ExpenseDto Expense(string id, decimal amount = 120m, string category = "Materials",
        string? orderId = null, string? orderRef = null) =>
        new(id, amount, category, new DateOnly(2026, 11, 20), "Lining and zips\nfrom Makola", orderId, orderRef, orderRef is null ? null : "Ama Mensah",
            "u1", false, null, null, null, Modified, Modified);

    public static NeedleBase.Application.Contracts.Expenses.ExpenseListResponse ExpenseList(
        IReadOnlyList<NeedleBase.Application.Contracts.Expenses.ExpenseDto> items, string? month = "2026-11") =>
        new(Page(items), items.Where(e => !e.IsVoided).Sum(e => e.Amount), items.Count(e => !e.IsVoided),
            items.Where(e => !e.IsVoided).GroupBy(e => e.Category)
                .Select(g => new NeedleBase.Application.Contracts.Expenses.CategoryTotalDto(g.Key, g.Sum(e => e.Amount), g.Count()))
                .OrderByDescending(c => c.Total).ToList(),
            month);

    public static NeedleBase.Application.Contracts.Owed.OwedListResponse OwedEmpty() =>
        new(Page<NeedleBase.Application.Contracts.Owed.OwedCustomerDto>([]), 0m, 0, 0,
            NeedleBase.Application.Owed.OwedAge.All.Select(b => new NeedleBase.Application.Contracts.Owed.AgeBucketDto(b, 0, 0m)).ToList(),
            []);

    public static NeedleBase.Application.Contracts.Owed.OwedCustomerDto OwedCustomer(
        string id = "c1", string name = "Efua Mensah", decimal owed = 200m, bool collected = false,
        string? email = "efua@example.test", bool? whatsAppOptedIn = null, DateTimeOffset? lastReminderAt = null)
    {
        var reminderText = $"Hello Efua, this is Ama Stitches. A friendly reminder that GH₵ {owed:0.00} is still to be paid for order #ORD1, due 20 Nov 2026. You can pay by cash or MoMo when you come in. Thank you.";
        return new(id, name, "+233245550123", "+233 24 555 0123", email, false, whatsAppOptedIn, owed, 1, 10,
            NeedleBase.Application.Owed.OwedAge.Days1To30, collected, null,
            [
                new("o1", "ORD1", collected ? "Collected" : "New", new DateOnly(2026, 11, 20), Modified, 500m, 300m, owed, 10,
                    NeedleBase.Application.Owed.OwedAge.Days1To30, collected)
            ],
            lastReminderAt,
            lastReminderAt is null ? "Not reminded yet" : "Reminded today",
            reminderText,
            "Ama Stitches: payment reminder for order #ORD1",
            reminderText + " If you have already paid, please ignore this message.");
    }

    public static NeedleBase.Application.Contracts.Owed.OwedListResponse OwedList(
        IReadOnlyList<NeedleBase.Application.Contracts.Owed.OwedCustomerDto> items) =>
        new(Page(items), items.Sum(c => c.TotalOwed), items.Count, items.Sum(c => c.OrderCount),
            NeedleBase.Application.Owed.OwedAge.All.Select(b =>
            {
                var inB = items.Where(c => c.AgeBucket == b).ToList();
                return new NeedleBase.Application.Contracts.Owed.AgeBucketDto(b, inB.Count, inB.Sum(c => c.TotalOwed));
            }).ToList(),
            []);

    /// <summary>
    /// Hand-worked statement (web-owes OW4): order #ORD1 GH₵ 300 taken, GH₵ 100 MoMo paid, a GH₵ 50 cash
    /// payment voided (shown, not counted), order #ORD2 GH₵ 200 taken then cancelled → GH₵ 200 still owed.
    /// </summary>
    public static NeedleBase.Application.Contracts.Owed.CustomerStatementDto Statement()
    {
        var at = new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);
        var built = NeedleBase.Application.Owed.CustomerStatement.Build(
            [
                new("o1", "ORD1", "New", 300m, at, at),
                new("o2", "ORD2", "Cancelled", 200m, at.AddDays(1), at.AddDays(5))
            ],
            [
                new("p1", "o1", 100m, "MoMo", at.AddDays(2), false),
                new("p2", "o1", 50m, "Cash", at.AddDays(3), true)
            ],
            null, null);
        return new("c1", "Efua Mensah", "+233 24 555 0123", "efua@example.test", "Ama Stitches",
            "+233 24 555 9999", null, null, "All time",
            built.OpeningBalance, built.Lines, built.ClosingBalance, built.Orders);
    }

    public static CustomerDetailDto Customer(string id, string name = "Efua Mensah", string? notes = null) =>
        new(id, "b1", name, "+233245550123", notes, null, Modified, Modified, 0, "efua@example.test");

    /// <summary>One owing order, one payment and one measurement, for the customer page (C2).</summary>
    public static CustomerSummaryDto CustomerSummary(string id, decimal balance = 150m) =>
        new(id,
            new DateOnly(2026, 1, 15), "15 Jan 2026",
            new DateOnly(2026, 12, 1), "01 Dec 2026",
            1, 300m, "Spent with you GH₵ 300.00", balance, balance == 0 ? "Owes nothing" : $"Owes {Money.Format(balance)}",
            [new CustomerSummaryOrderDto("o1", "ABCD1234", "Sewing", "Sewing", new DateOnly(2026, 12, 18), 450m, balance)],
            1,
            [new CustomerSummaryPaymentDto("p1", "o1", "Cash", "Cash", 300m, "GH₵ 300.00", Modified, "20 Oct 2026", false)],
            1,
            [new CustomerSummaryMeasureDto("kaba", "Kaba and slit", "cm", new DateOnly(2026, 11, 1), "01 Nov 2026")]);

    public static CustomerListItemDto CustomerItem(string id, string name = "Efua Mensah") =>
        new(id, name, "+233245550123", Modified);

    public static PaymentDto Payment(string id, string orderId = "o1", decimal amount = 100m, string method = "Cash") =>
        new(id, orderId, "c1", amount, method, null, Modified, false, null, null, Modified, Modified);

    public static IReadOnlyList<NeedleBase.Application.Contracts.Owed.TopOwingCustomerDto> TopOwing() =>
    [
        new("c1", "Efua Mensah", 200m, 1, 45, NeedleBase.Application.Owed.OwedAge.Days31To60, true),
        new("c2", "Ama Darko", 150m, 2, 10, NeedleBase.Application.Owed.OwedAge.Days1To30, false)
    ];

    public static ApiResult<T> Problem<T>(HttpStatusCode status, string? code = null, string? detail = null) =>
        ApiResult<T>.Fail(new ApiProblem((int)status, code, null, detail, new Dictionary<string, string[]>()));
}

internal static class Pages
{
    public static T With<T>(T page, string? role, string path = "/x", string query = "") where T : PageModel
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "u1"), new(ClaimTypes.Name, "a@b.test") };
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Cookies")) };
        http.Request.Path = path;
        http.Request.QueryString = new QueryString(query);
        http.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new TestSessionFeature());
        page.PageContext = new PageContext(new Microsoft.AspNetCore.Mvc.ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.RazorPages.CompiledPageActionDescriptor()));
        page.TempData = new TempDataDictionary(http, new NullTempDataProvider());
        return page;
    }

    private sealed class NullTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    /// <summary>In-memory session for page-model tests (import wizard bags; Cookie TempData is too small for a check result).</summary>
    private sealed class TestSessionFeature : Microsoft.AspNetCore.Http.Features.ISessionFeature
    {
        public ISession Session { get; set; } = new MemorySession();
    }

    private sealed class MemorySession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new(StringComparer.Ordinal);

        public string Id { get; } = "test-session";
        public bool IsAvailable => true;
        public IEnumerable<string> Keys => _store.Keys;
        public void Clear() => _store.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
    }
}
