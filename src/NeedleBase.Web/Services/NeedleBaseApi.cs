using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Dashboard;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Expenses;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Contracts.WhatsApp;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Audit;

namespace NeedleBase.Web.Services;

public sealed class NeedleBaseApi : INeedleBaseApi
{
    public const string ClientName = "NeedleBaseApi";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly IHttpClientFactory _factory;
    private readonly ILogger<NeedleBaseApi> _logger;

    public NeedleBaseApi(IHttpClientFactory factory, ILogger<NeedleBaseApi> logger)
    {
        _factory = factory;
        _logger = logger;
    }

    public Task<ApiResult<DashboardSummaryDto>> GetDashboardAsync(CancellationToken cancellationToken = default) =>
        SendAsync<DashboardSummaryDto>(HttpMethod.Get, "api/dashboard/summary", null, cancellationToken);

    public Task<ApiResult<PaginatedResponse<OrderListItemDto>>> ListOrdersAsync(OrderQuery query, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/orders?page=").Append(Math.Max(1, query.Page))
            .Append("&pageSize=").Append(Math.Clamp(query.PageSize, 1, PaginationDefaults.MaxPageSize));
        Append(url, "search", query.Search);
        Append(url, "status", query.Status);
        Append(url, "sort", query.Sort);
        Append(url, "assignedTo", query.AssignedTo);
        Append(url, "dueFrom", query.DueFrom);
        Append(url, "dueTo", query.DueTo);
        Append(url, "createdFrom", query.CreatedFrom);
        Append(url, "createdTo", query.CreatedTo);
        Append(url, "fittingFrom", query.FittingFrom);
        Append(url, "fittingTo", query.FittingTo);
        if (query.MinTotal is { } minTotal)
        {
            Append(url, "minTotal", minTotal.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.MaxTotal is { } maxTotal)
        {
            Append(url, "maxTotal", maxTotal.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.HasBalance)
        {
            Append(url, "hasBalance", "true");
        }

        if (query.Overdue)
        {
            Append(url, "overdue", "true");
        }

        if (query.IncludePieces)
        {
            Append(url, "includeLines", "pieces");
        }

        return SendAsync<PaginatedResponse<OrderListItemDto>>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<OrderDetailDto>> GetOrderAsync(string id, CancellationToken cancellationToken = default) =>
        SendAsync<OrderDetailDto>(HttpMethod.Get, $"api/orders/{Uri.EscapeDataString(id)}", null, cancellationToken);

    public Task<ApiResult<PaginatedResponse<NeedleBase.Application.Contracts.Measurements.MeasurementListItemDto>>> ListCustomerMeasurementsAsync(string customerId, CancellationToken cancellationToken = default) =>
        SendAsync<PaginatedResponse<NeedleBase.Application.Contracts.Measurements.MeasurementListItemDto>>(HttpMethod.Get,
            $"api/customers/{Uri.EscapeDataString(customerId)}/measurements?page=1&pageSize={PaginationDefaults.MaxPageSize}", null, cancellationToken);

    public Task<ApiResult<OrderDetailDto>> CreateOrderAsync(CreateOrderRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<OrderDetailDto>(HttpMethod.Post, "api/orders", request, cancellationToken);

    public Task<ApiResult<OrderDetailDto>> UpdateOrderAsync(string id, UpdateOrderRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<OrderDetailDto>(HttpMethod.Put, $"api/orders/{Uri.EscapeDataString(id)}", request, cancellationToken);

    public Task<ApiResult<OrderDetailDto>> UpdateOrderAssigneeAsync(string id, UpdateOrderAssigneeRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<OrderDetailDto>(HttpMethod.Patch, $"api/orders/{Uri.EscapeDataString(id)}/assignee", request, cancellationToken);

    public Task<ApiResult<OrderDetailDto>> UpdateOrderStatusAsync(string id, UpdateOrderStatusRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<OrderDetailDto>(HttpMethod.Patch, $"api/orders/{Uri.EscapeDataString(id)}/status", request, cancellationToken);

    public Task<ApiResult<BulkOrdersResult>> BulkSetStatusAsync(BulkOrderStatusRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<BulkOrdersResult>(HttpMethod.Post, "api/orders/bulk/status", request, cancellationToken);

    public Task<ApiResult<BulkOrdersResult>> BulkSetAssigneeAsync(BulkOrderAssigneeRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<BulkOrdersResult>(HttpMethod.Post, "api/orders/bulk/assignee", request, cancellationToken);

    public Task<ApiResult<OrderPaymentsDto>> GetOrderPaymentsAsync(string orderId, CancellationToken cancellationToken = default) =>
        SendAsync<OrderPaymentsDto>(HttpMethod.Get, $"api/orders/{Uri.EscapeDataString(orderId)}/payments", null, cancellationToken);

    public Task<ApiResult<PaginatedResponse<CustomerListItemDto>>> ListCustomersAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default,
        string? sort = null,
        bool owes = false,
        bool activeOrder = false)
    {
        var url = new StringBuilder("api/customers?page=").Append(Math.Max(1, page))
            .Append("&pageSize=").Append(Math.Clamp(pageSize, 1, PaginationDefaults.MaxPageSize));
        Append(url, "search", search);
        Append(url, "sort", string.IsNullOrWhiteSpace(sort) || sort.Trim().Equals("name", StringComparison.OrdinalIgnoreCase) ? null : sort);
        if (owes)
        {
            url.Append("&owes=true");
        }

        if (activeOrder)
        {
            url.Append("&activeOrder=true");
        }

        return SendAsync<PaginatedResponse<CustomerListItemDto>>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<CustomerDetailDto>> GetCustomerAsync(string id, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerDetailDto>(HttpMethod.Get, $"api/customers/{Uri.EscapeDataString(id)}", null, cancellationToken);

    public Task<ApiResult<CustomerSummaryDto>> GetCustomerSummaryAsync(string id, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerSummaryDto>(HttpMethod.Get, $"api/customers/{Uri.EscapeDataString(id)}/summary", null, cancellationToken);

    public Task<ApiResult<PaginatedResponse<CustomerInsightRowDto>>> CustomerInsightsAsync(
        string kind,
        int? days,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/customers/insights?page=").Append(Math.Max(1, page))
            .Append("&pageSize=").Append(Math.Clamp(pageSize, 1, PaginationDefaults.MaxPageSize));
        Append(url, "kind", string.IsNullOrWhiteSpace(kind) ? null : kind.Trim());
        if (days is { } chosen)
        {
            url.Append("&days=").Append(chosen.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return SendAsync<PaginatedResponse<CustomerInsightRowDto>>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public async Task<ApiResult<ImportPreviewDto>> PreviewCustomerImportAsync(
        Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = _factory.CreateClient(ClientName);
            using var form = new MultipartFormDataContent();
            var streamContent = new StreamContent(content);
            form.Add(streamContent, "file", string.IsNullOrWhiteSpace(fileName) ? "customers.csv" : Path.GetFileName(fileName));
            using var response = await client.PostAsync("api/customers/imports", form, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var problem = await ApiProblem.ReadAsync(response, cancellationToken).ConfigureAwait(false);
                return IsUnreachable(problem)
                    ? ApiResult<ImportPreviewDto>.Offline()
                    : ApiResult<ImportPreviewDto>.Fail(problem);
            }

            var value = await response.Content.ReadFromJsonAsync<ImportPreviewDto>(Json, cancellationToken).ConfigureAwait(false);
            return value is null
                ? ApiResult<ImportPreviewDto>.Fail(new ApiProblem((int)response.StatusCode, null, null, null, new Dictionary<string, string[]>()))
                : ApiResult<ImportPreviewDto>.Ok(value);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug("Api call POST api/customers/imports cancelled: the browser closed the request");
            return ApiResult<ImportPreviewDto>.Offline();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Api call POST api/customers/imports failed");
            return ApiResult<ImportPreviewDto>.Offline();
        }
    }

    public Task<ApiResult<ImportValidationDto>> ValidateCustomerImportAsync(
        string importId, ImportMappingRequest mapping, CancellationToken cancellationToken = default) =>
        SendAsync<ImportValidationDto>(
            HttpMethod.Post,
            $"api/customers/imports/{Uri.EscapeDataString(importId)}/validate",
            mapping,
            cancellationToken);

    public Task<ApiResult<ImportCommitDto>> CommitCustomerImportAsync(
        string importId, string? duplicates, CancellationToken cancellationToken = default) =>
        SendAsync<ImportCommitDto>(
            HttpMethod.Post,
            $"api/customers/imports/{Uri.EscapeDataString(importId)}/commit",
            new ImportCommitRequest { Duplicates = duplicates },
            cancellationToken);

    public Task<ApiResult<ImportUndoDto>> UndoCustomerImportAsync(string importId, CancellationToken cancellationToken = default) =>
        SendAsync<ImportUndoDto>(
            HttpMethod.Post,
            $"api/customers/imports/{Uri.EscapeDataString(importId)}/undo",
            null,
            cancellationToken);

    public Task<ApiResult<IReadOnlyList<CustomerListItemDto>>> FindCustomersByPhoneAsync(string phone, string? excludeId = null, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/customers/phone-matches?phone=").Append(Uri.EscapeDataString(phone.Trim()));
        Append(url, "excludeId", excludeId);
        return SendAsync<IReadOnlyList<CustomerListItemDto>>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<CustomerEmailConsentDto>> GetEmailConsentAsync(string customerId, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerEmailConsentDto>(HttpMethod.Get, $"api/customers/{Uri.EscapeDataString(customerId)}/email-consent", null, cancellationToken);

    public Task<ApiResult<CustomerDetailDto>> CreateCustomerAsync(CreateCustomerRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerDetailDto>(HttpMethod.Post, "api/customers", request, cancellationToken);

    public Task<ApiResult<CustomerDetailDto>> UpdateCustomerAsync(string id, UpdateCustomerRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerDetailDto>(HttpMethod.Put, $"api/customers/{Uri.EscapeDataString(id)}", request, cancellationToken);

    public Task<ApiResult<CustomerEmailConsentDto>> SetEmailConsentAsync(string customerId, bool optedIn, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerEmailConsentDto>(HttpMethod.Put, $"api/customers/{Uri.EscapeDataString(customerId)}/email-consent",
            new SetCustomerEmailConsentRequest { OptedIn = optedIn }, cancellationToken);

    public Task<ApiResult<PaymentDto>> RecordPaymentAsync(string orderId, RecordPaymentRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<PaymentDto>(HttpMethod.Post, $"api/orders/{Uri.EscapeDataString(orderId)}/payments", request, cancellationToken);

    public Task<ApiResult<PaymentDto>> VoidPaymentAsync(string paymentId, VoidPaymentRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<PaymentDto>(HttpMethod.Post, $"api/payments/{Uri.EscapeDataString(paymentId)}/void", request, cancellationToken);

    public Task<ApiResult<PaginatedResponse<PaymentListItemDto>>> ListPaymentsAsync(int page, int pageSize, CancellationToken cancellationToken = default) =>
        SendAsync<PaginatedResponse<PaymentListItemDto>>(HttpMethod.Get,
            $"api/payments?page={Math.Max(1, page)}&pageSize={Math.Clamp(pageSize, 1, PaginationDefaults.MaxPageSize)}", null, cancellationToken);

    public Task<ApiResult<OwedListResponse>> GetOwedAsync(OwedQuery query, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/money/owed?page=").Append(Math.Max(1, query.Page))
            .Append("&pageSize=").Append(Math.Clamp(query.PageSize, 1, PaginationDefaults.MaxPageSize));
        if (query.CollectedOnly)
        {
            url.Append("&collectedOnly=true");
        }

        Append(url, "age", query.Age);
        Append(url, "customer", query.Customer);
        Append(url, "status", query.Status is null or "any" ? null : query.Status);
        Append(url, "sort", query.Sort is null or "oldest" ? null : query.Sort);
        if (query.MinAmount is { } min)
        {
            url.Append("&minAmount=").Append(min.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (query.MaxAmount is { } max)
        {
            url.Append("&maxAmount=").Append(max.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return SendAsync<OwedListResponse>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<bool>> RecordOwedReminderAsync(string customerId, string channel, CancellationToken cancellationToken = default) =>
        SendAsync<bool>(HttpMethod.Post, "api/money/reminders", new RecordReminderRequest { CustomerId = customerId, Channel = channel }, cancellationToken);

    public Task<ApiResult<CustomerStatementDto>> GetCustomerStatementAsync(string customerId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/customers/").Append(Uri.EscapeDataString(customerId)).Append("/statement");
        var separator = '?';
        if (from is { } f)
        {
            url.Append(separator).Append("from=").Append(f.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            separator = '&';
        }

        if (to is { } t)
        {
            url.Append(separator).Append("to=").Append(t.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        return SendAsync<CustomerStatementDto>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<IReadOnlyList<TopOwingCustomerDto>>> GetTopOwingAsync(int take = 5, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<TopOwingCustomerDto>>(HttpMethod.Get, $"api/money/owed/top?take={Math.Clamp(take, 1, 20)}", null, cancellationToken);

    public Task<ApiResult<IReadOnlyList<StaffNameDto>>> GetStaffNamesAsync(CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<StaffNameDto>>(HttpMethod.Get, "api/staff/names", null, cancellationToken);

    public Task<ApiResult<PaginatedResponse<AuditEventDto>>> ListActivityAsync(AuditQuery query, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/audit?page=").Append(Math.Max(1, query.Page))
            .Append("&pageSize=").Append(Math.Clamp(query.PageSize, 1, PaginationDefaults.MaxPageSize));
        Append(url, "userId", query.UserId);
        Append(url, "action", query.Action);
        Append(url, "entityType", query.EntityType);
        Append(url, "entityId", query.EntityId);
        Append(url, "orderId", query.OrderId);
        Append(url, "customerId", query.CustomerId);
        Append(url, "source", query.Source);
        Append(url, "from", query.From?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        Append(url, "to", query.To?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        Append(url, "search", query.Search);
        return SendAsync<PaginatedResponse<AuditEventDto>>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<StaffOverviewDto>> GetStaffAsync(CancellationToken cancellationToken = default) =>
        SendAsync<StaffOverviewDto>(HttpMethod.Get, "api/staff", null, cancellationToken);

    public Task<ApiResult<StaffNowOverviewDto>> GetStaffOverviewNowAsync(CancellationToken cancellationToken = default) =>
        SendAsync<StaffNowOverviewDto>(HttpMethod.Get, "api/staff/overview/now", null, cancellationToken);

    public Task<ApiResult<StaffFinishedOverviewDto>> GetStaffOverviewFinishedAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var path = "api/staff/overview/finished?from="
            + from.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
            + "&to="
            + to.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return SendAsync<StaffFinishedOverviewDto>(HttpMethod.Get, path, null, cancellationToken);
    }

    public Task<ApiResult<StaffPermissionsDto>> GetStaffPermissionsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<StaffPermissionsDto>(HttpMethod.Get, "api/staff/permissions", null, cancellationToken);

    public Task<ApiResult<CreatedInvitationDto>> InviteAsync(CreateInvitationRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<CreatedInvitationDto>(HttpMethod.Post, "api/staff/invitations", request, cancellationToken);

    public Task<ApiResult<bool>> RevokeInviteAsync(string invitationId, CancellationToken cancellationToken = default) =>
        SendAsync<bool>(HttpMethod.Delete, $"api/staff/invitations/{Uri.EscapeDataString(invitationId)}", null, cancellationToken);

    public Task<ApiResult<StaffMemberDto>> ChangeStaffRoleAsync(string userId, string role, CancellationToken cancellationToken = default) =>
        SendAsync<StaffMemberDto>(HttpMethod.Put, $"api/staff/{Uri.EscapeDataString(userId)}/role", new ChangeStaffRoleRequest { Role = role }, cancellationToken);

    public Task<ApiResult<StaffMemberDto>> SetStaffActiveAsync(string userId, bool active, CancellationToken cancellationToken = default) =>
        SendAsync<StaffMemberDto>(HttpMethod.Post, $"api/staff/{Uri.EscapeDataString(userId)}/{(active ? "reactivate" : "deactivate")}", null, cancellationToken);

    public Task<ApiResult<ReassignOrdersResultDto>> ReassignOrdersAsync(string userId, string? toUserId, CancellationToken cancellationToken = default) =>
        SendAsync<ReassignOrdersResultDto>(HttpMethod.Post, $"api/staff/{Uri.EscapeDataString(userId)}/reassign-orders",
            new ReassignOrdersRequest { ToUserId = string.IsNullOrWhiteSpace(toUserId) ? null : toUserId }, cancellationToken);

    public Task<ApiResult<AuthSessionPayload>> ChangePasswordAsync(NeedleBase.Application.Contracts.Auth.ChangePasswordRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<AuthSessionPayload>(HttpMethod.Post, "api/auth/change-password", request, cancellationToken);

    public Task<ApiResult<bool>> DeleteAccountAsync(NeedleBase.Application.Contracts.Auth.DeleteAccountRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<bool>(HttpMethod.Post, "api/me/delete-account", request, cancellationToken);

    public Task<ApiResult<WhatsAppSettingsDto>> GetWhatsAppSettingsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<WhatsAppSettingsDto>(HttpMethod.Get, "api/whatsapp/settings", null, cancellationToken);

    public Task<ApiResult<WhatsAppSettingsDto>> UpdateWhatsAppSettingsAsync(UpdateWhatsAppSettingsRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<WhatsAppSettingsDto>(HttpMethod.Put, "api/whatsapp/settings", request, cancellationToken);

    public Task<ApiResult<WhatsAppConsentDto>> GetWhatsAppConsentAsync(string customerId, CancellationToken cancellationToken = default) =>
        SendAsync<WhatsAppConsentDto>(HttpMethod.Get, $"api/whatsapp/customers/{Uri.EscapeDataString(customerId)}/consent", null, cancellationToken);

    public Task<ApiResult<WhatsAppConsentDto>> SetWhatsAppConsentAsync(string customerId, bool optedIn, CancellationToken cancellationToken = default) =>
        SendAsync<WhatsAppConsentDto>(HttpMethod.Put, $"api/whatsapp/customers/{Uri.EscapeDataString(customerId)}/consent",
            new SetWhatsAppConsentRequest { OptedIn = optedIn }, cancellationToken);

    public Task<ApiResult<WhatsAppMessagePageDto>> ListWhatsAppMessagesAsync(string? orderId, int page, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/whatsapp/messages?page=").Append(Math.Max(1, page));
        Append(url, "orderId", orderId);
        return SendAsync<WhatsAppMessagePageDto>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<bool>> RecordWhatsAppOpenedAsync(string orderId, string? status, CancellationToken cancellationToken = default) =>
        SendAsync<bool>(HttpMethod.Post, $"api/whatsapp/orders/{Uri.EscapeDataString(orderId)}/opened", new WhatsAppOpenedRequest { Status = status }, cancellationToken);

    public Task<ApiResult<SubscriptionStatusDto>> GetSubscriptionAsync(CancellationToken cancellationToken = default) =>
        SendAsync<SubscriptionStatusDto>(HttpMethod.Get, "api/subscription", null, cancellationToken);

    public Task<ApiResult<SubscriptionStatusDto>> AttachLicenseAsync(string licenseKey, CancellationToken cancellationToken = default) =>
        SendAsync<SubscriptionStatusDto>(HttpMethod.Post, "api/subscription/license", new AttachLicenseRequest { LicenseKey = licenseKey }, cancellationToken);

    public async Task<ApiResult<(byte[] Bytes, string FileName)>> DownloadExportAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var client = _factory.CreateClient(ClientName);
            using var response = await client.GetAsync("api/export", cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var problem = await ApiProblem.ReadAsync(response, cancellationToken).ConfigureAwait(false);
                return IsUnreachable(problem)
                    ? ApiResult<(byte[] Bytes, string FileName)>.Offline()
                    : ApiResult<(byte[] Bytes, string FileName)>.Fail(problem);
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var raw = response.Content.Headers.ContentDisposition?.FileNameStar
                ?? response.Content.Headers.ContentDisposition?.FileName;
            var name = SafeExportFileName(raw) ?? "needlebase-export.json";

            return ApiResult<(byte[] Bytes, string FileName)>.Ok((bytes, name));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Export download failed");
            return ApiResult<(byte[] Bytes, string FileName)>.Offline();
        }
    }

    public async Task<ApiResult<DownloadedDocument>> DownloadDocumentAsync(string apiPath, string fallbackFileName, CancellationToken cancellationToken = default)
    {
        if (!DownloadedDocument.IsSafeApiPath(apiPath))
        {
            throw new ArgumentException("Use a relative api/... path.", nameof(apiPath));
        }

        try
        {
            var client = _factory.CreateClient(ClientName);
            using var response = await client.GetAsync(apiPath, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var problem = await ApiProblem.ReadAsync(response, cancellationToken).ConfigureAwait(false);
                return IsUnreachable(problem)
                    ? ApiResult<DownloadedDocument>.Offline()
                    : ApiResult<DownloadedDocument>.Fail(problem);
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var raw = response.Content.Headers.ContentDisposition?.FileNameStar
                ?? response.Content.Headers.ContentDisposition?.FileName;
            var name = SafeExportFileName(raw) ?? SafeExportFileName(fallbackFileName) ?? "needlebase-download";
            var type = response.Content.Headers.ContentType?.ToString();
            var truncated = response.Headers.TryGetValues(NeedleBase.Application.Documents.DocumentFiles.TruncatedHeader, out var values)
                && values.Any(v => string.Equals(v, "true", StringComparison.OrdinalIgnoreCase));
            return ApiResult<DownloadedDocument>.Ok(new DownloadedDocument(bytes, name, DownloadedDocument.SafeContentType(type), truncated));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Document download failed");
            return ApiResult<DownloadedDocument>.Offline();
        }
    }

    public Task<ApiResult<MonthlyReportDto>> GetMonthlyReportAsync(string? month, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/reports/monthly");
        if (!string.IsNullOrWhiteSpace(month))
        {
            url.Append("?month=").Append(Uri.EscapeDataString(month.Trim()));
        }

        return SendAsync<MonthlyReportDto>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.ProductionCalendarDto>> GetProductionCalendarAsync(
        string from, string to, string? who, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/production/calendar?from=").Append(Uri.EscapeDataString(from))
            .Append("&to=").Append(Uri.EscapeDataString(to));
        Append(url, "who", who);
        return SendAsync<NeedleBase.Application.Contracts.Production.ProductionCalendarDto>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.ProductionWorkloadDto>> GetProductionWorkloadAsync(
        string from, int days, CancellationToken cancellationToken = default) =>
        SendAsync<NeedleBase.Application.Contracts.Production.ProductionWorkloadDto>(
            HttpMethod.Get, $"api/production/workload?from={Uri.EscapeDataString(from)}&days={days}", null, cancellationToken);

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.JobSheetDto>> GetJobSheetAsync(
        string orderId, CancellationToken cancellationToken = default) =>
        SendAsync<NeedleBase.Application.Contracts.Production.JobSheetDto>(
            HttpMethod.Get, $"api/orders/{Uri.EscapeDataString(orderId)}/job-sheet", null, cancellationToken);

    public Task<ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Production.DisplayTokenDto>>> ListDisplayTokensAsync(
        CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<NeedleBase.Application.Contracts.Production.DisplayTokenDto>>(
            HttpMethod.Get, "api/production/display-tokens", null, cancellationToken);

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenCreatedDto>> CreateDisplayTokenAsync(
        NeedleBase.Application.Contracts.Production.CreateDisplayTokenRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<NeedleBase.Application.Contracts.Production.DisplayTokenCreatedDto>(
            HttpMethod.Post, "api/production/display-tokens", request, cancellationToken);

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.DisplayTokenDto>> RevokeDisplayTokenAsync(
        string id, CancellationToken cancellationToken = default) =>
        SendAsync<NeedleBase.Application.Contracts.Production.DisplayTokenDto>(
            HttpMethod.Post, $"api/production/display-tokens/{Uri.EscapeDataString(id)}/revoke", null, cancellationToken);

    public Task<ApiResult<NeedleBase.Application.Contracts.Production.ShopDisplayBoardDto>> GetShopDisplayBoardAsync(
        string token, CancellationToken cancellationToken = default) =>
        SendAsync<NeedleBase.Application.Contracts.Production.ShopDisplayBoardDto>(
            HttpMethod.Get, "api/production/display?token=" + Uri.EscapeDataString(token), null, cancellationToken);

    public Task<ApiResult<RangeReportDto>> GetRangeReportAsync(string from, string to, CancellationToken cancellationToken = default)
    {
        var url = "api/reports/range?from=" + Uri.EscapeDataString(from) + "&to=" + Uri.EscapeDataString(to);
        return SendAsync<RangeReportDto>(HttpMethod.Get, url, null, cancellationToken);
    }

    public Task<ApiResult<ExpenseListResponse>> GetExpensesAsync(ExpenseListQuery query, CancellationToken cancellationToken = default)
    {
        var url = new StringBuilder("api/expenses?page=").Append(Math.Max(1, query.Page))
            .Append("&pageSize=").Append(Math.Clamp(query.PageSize, 1, PaginationDefaults.MaxPageSize))
            .Append("&includeVoided=").Append(query.IncludeVoided ? "true" : "false");
        Append(url, "month", query.Month);
        Append(url, "from", query.From is { } f ? FilterDates.Format(f) : null);
        Append(url, "to", query.To is { } t ? FilterDates.Format(t) : null);
        Append(url, "category", query.Category);
        Append(url, "orderId", query.OrderId);
        return SendAsync<ExpenseListResponse>(HttpMethod.Get, url.ToString(), null, cancellationToken);
    }

    public Task<ApiResult<ExpenseDto>> GetExpenseAsync(string id, CancellationToken cancellationToken = default) =>
        SendAsync<ExpenseDto>(HttpMethod.Get, $"api/expenses/{Uri.EscapeDataString(id)}", null, cancellationToken);

    public Task<ApiResult<ExpenseDto>> RecordExpenseAsync(RecordExpenseRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ExpenseDto>(HttpMethod.Post, "api/expenses", request, cancellationToken);

    public Task<ApiResult<ExpenseDto>> VoidExpenseAsync(string id, VoidExpenseRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ExpenseDto>(HttpMethod.Post, $"api/expenses/{Uri.EscapeDataString(id)}/void", request, cancellationToken);

    internal static bool IsUnreachable(ApiProblem problem) =>
        problem.Status is 502 or 503 or 504 && problem.Code is null && problem.Detail is null;

    /// <summary>Basename only — never turn Content-Disposition into a path.</summary>
    internal static string? SafeExportFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var leaf = Path.GetFileName(name.Trim().Trim('"').Replace('\\', '/'));
        return string.IsNullOrWhiteSpace(leaf) || leaf is "." or ".." ? null : leaf;
    }

    private static void Append(StringBuilder url, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            url.Append('&').Append(name).Append('=').Append(Uri.EscapeDataString(value.Trim()));
        }
    }

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken cancellationToken)
    {
        try
        {
            var client = _factory.CreateClient(ClientName);
            using var request = new HttpRequestMessage(method, url);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Json);
            }

            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var problem = await ApiProblem.ReadAsync(response, cancellationToken).ConfigureAwait(false);
                // TokenRefreshHandler turns "unreachable"/"timed out" into a bare 503/504, and a proxy in front of a
                // stopped Api answers 502: all mean "can't reach NeedleBase", not an Api error. A typed code wins.
                return IsUnreachable(problem) ? ApiResult<T>.Offline() : ApiResult<T>.Fail(problem);
            }

            if (response.StatusCode == System.Net.HttpStatusCode.NoContent && typeof(T) == typeof(bool))
            {
                return ApiResult<T>.Ok((T)(object)true);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false);
            return value is null
                ? ApiResult<T>.Fail(new ApiProblem((int)response.StatusCode, null, null, null, new Dictionary<string, string[]>()))
                : ApiResult<T>.Ok(value);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The browser left (new click, Back, tab closed): normal, not an outage. Handled here, quietly, so it
            // doesn't surface as an unhandled TaskCanceledException; the page renders for nobody and is dropped.
            _logger.LogDebug("Api call {Method} {Url} cancelled: the browser closed the request", method, url);
            return ApiResult<T>.Offline();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Api call {Method} {Url} failed", method, url);
            return ApiResult<T>.Offline();
        }
    }
}
