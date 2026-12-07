using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Owed;

/// <summary>
/// Who owes me (web-owes OW1). Owner/Manager only. Tenant-filtered sets; cancelled excluded;
/// overpaid listed separately and never netted into totals.
/// </summary>
public sealed class OwedService : IOwedService
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IPlanAccess _plans;

    public OwedService(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, IPlanAccess plans)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _plans = plans;
    }

    public async Task<RecordResult<OwedListResponse>> ListAsync(OwedQuery query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        if (!OwedRules.CanView(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.MoneyForbidden);
        }

        ArgumentNullException.ThrowIfNull(query);
        if (ValidateFilter(query) is { } filterError)
        {
            return filterError;
        }

        var sort = OwedRules.NormalizeSort(query.Sort);
        var (page, pageSize) = PaginatedResponse<OwedCustomerDto>.Normalize(query.Page, query.PageSize);
        var today = BusinessTime.Today(_clock.UtcNow);
        var (grouped, overpaid) = await GroupedOwingAsync(query, today, cancellationToken).ConfigureAwait(false);

        var byAge = OwedAge.All
            .Select(bucket =>
            {
                var inBucket = grouped.Where(c => c.AgeBucket == bucket).ToList();
                return new AgeBucketDto(bucket, inBucket.Count, inBucket.Sum(c => c.TotalOwed));
            })
            .ToList();

        IEnumerable<CustomerAgg> sorted = SortGrouped(grouped, sort);

        var all = sorted.ToList();
        var totalCount = all.Count;
        var pageRows = all.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var pageIds = pageRows.Select(c => c.CustomerId).ToList();

        var lastPayments = pageIds.Count == 0
            ? new Dictionary<string, DateTimeOffset>()
            : await _db.Payments.AsNoTracking()
                .Where(p => !p.IsVoided && pageIds.Contains(p.CustomerId))
                .GroupBy(p => p.CustomerId)
                .Select(g => new { CustomerId = g.Key, At = g.Max(p => p.RecordedAtUtc) })
                .ToDictionaryAsync(x => x.CustomerId, x => x.At, cancellationToken)
                .ConfigureAwait(false);

        var emailConsent = pageIds.Count == 0
            ? new Dictionary<string, bool>()
            : await _db.CustomerEmailConsents.AsNoTracking()
                .Where(c => pageIds.Contains(c.CustomerId))
                .ToDictionaryAsync(c => c.CustomerId, c => c.OptedIn, cancellationToken)
                .ConfigureAwait(false);

        var whatsAppConsent = pageIds.Count == 0
            ? new Dictionary<string, bool>()
            : await _db.WhatsAppConsents.AsNoTracking()
                .Where(c => pageIds.Contains(c.CustomerId))
                .ToDictionaryAsync(c => c.CustomerId, c => c.OptedIn, cancellationToken)
                .ConfigureAwait(false);

        var lastReminders = pageIds.Count == 0
            ? new Dictionary<string, DateTimeOffset>()
            : await _db.AuditEvents.AsNoTracking()
                .Where(e => e.Action == AuditActions.ReminderOpened && e.CustomerId != null && pageIds.Contains(e.CustomerId))
                .GroupBy(e => e.CustomerId!)
                .Select(g => new { CustomerId = g.Key, At = g.Max(e => e.OccurredAtUtc) })
                .ToDictionaryAsync(x => x.CustomerId, x => x.At, cancellationToken)
                .ConfigureAwait(false);

        // Businesses has no tenant filter, so scope it to the caller's own shop id explicitly.
        var shopName = await _db.Businesses.AsNoTracking()
            .Where(b => b.Id == _currentUser.BusinessId)
            .Select(b => b.Name)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var items = pageRows.Select(c =>
        {
            emailConsent.TryGetValue(c.CustomerId, out var emailOptedIn);
            bool? whatsAppOptedIn = whatsAppConsent.TryGetValue(c.CustomerId, out var wa) ? wa : null;
            lastPayments.TryGetValue(c.CustomerId, out var lastPay);
            DateTimeOffset? lastPaymentDate = lastPayments.ContainsKey(c.CustomerId) ? lastPay : null;
            DateTimeOffset? lastReminderAt = lastReminders.TryGetValue(c.CustomerId, out var reminded) ? reminded : null;
            var orders = c.Orders
                .Take(OwedRules.OrdersPerCustomer)
                .Select(o => new OwedOrderDto(
                    o.OrderId, o.DisplayRef, o.Status, o.DueDate, o.CreatedAtUtc,
                    o.TotalAmount, o.PaidAmount, o.Balance, o.AgeDays, o.AgeBucket, o.IsCollectedUnpaid))
                .ToList();
            var reminderText = OwedReminder.Text(c.Name, shopName, c.TotalOwed, c.OrderCount,
                orders.Select(o => new OwedReminder.Order(o.DisplayRef, o.DueDate)).ToList());
            return new OwedCustomerDto(
                c.CustomerId, c.Name, c.Phone, CustomerSearchKeys.FormatPhone(c.Phone), c.Email,
                emailOptedIn, whatsAppOptedIn, c.TotalOwed, c.OrderCount, c.OldestAgeDays, c.AgeBucket,
                c.HasCollectedUnpaid, lastPaymentDate, orders,
                lastReminderAt, OwedReminder.RemindedLabel(lastReminderAt, today), reminderText,
                OwedReminder.EmailSubject(shopName, c.OrderCount, orders.FirstOrDefault()?.DisplayRef),
                OwedReminder.EmailBody(reminderText));
        }).ToList();

        var overpaidNames = overpaid.Select(o => o.CustomerId).Distinct().ToList();
        var overpaidCustomerNames = overpaidNames.Count == 0
            ? new Dictionary<string, string>()
            : await _db.Customers.AsNoTracking()
                .Where(c => overpaidNames.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken)
                .ConfigureAwait(false);

        var overpaidDtos = overpaid
            .OrderByDescending(o => o.Paid - o.TotalAmount)
            .ThenBy(o => o.DisplayRef, StringComparer.Ordinal)
            .Select(o =>
            {
                overpaidCustomerNames.TryGetValue(o.CustomerId, out var name);
                var over = o.Paid - o.TotalAmount;
                return new OwedOverpaidOrderDto(
                    o.Id, o.DisplayRef, o.CustomerId, name ?? string.Empty, o.Status,
                    o.TotalAmount, o.Paid, over);
            })
            .ToList();

        return new OwedListResponse(
            PaginatedResponse<OwedCustomerDto>.Create(items, totalCount, page, pageSize),
            grouped.Sum(c => c.TotalOwed),
            grouped.Count,
            grouped.Sum(c => c.OrderCount),
            byAge,
            overpaidDtos);
    }

    /// <summary>
    /// Balances → owing orders → per-customer groups with the list filters applied (shared by the paged list
    /// and the CSV export, so the file always matches the screen). Overpaid orders come back separately.
    /// </summary>
    private async Task<(List<CustomerAgg> Grouped, List<OrderBalanceRow> Overpaid)> GroupedOwingAsync(
        OwedQuery query, DateOnly today, CancellationToken cancellationToken)
    {
        var ageFilter = string.IsNullOrWhiteSpace(query.Age) ? null : query.Age.Trim();
        var statusFilter = OwedRules.NormalizeStatusFilter(query.Status);
        var customerSearch = QueryText.Normalize(query.Customer, 100);

        // Same balance shape as DashboardService (correlated non-voided sum).
        var balanceRows = await _db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Cancelled)
            .Select(o => new
            {
                o.Id,
                o.DisplayRef,
                o.CustomerId,
                o.Status,
                o.DueDate,
                o.CreatedAtUtc,
                o.TotalAmount,
                Paid = _db.Payments.Where(p => p.OrderId == o.Id && !p.IsVoided).Sum(p => (decimal?)p.Amount) ?? 0m
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var balances = balanceRows
            .Select(o => new OrderBalanceRow(
                o.Id, o.DisplayRef, o.CustomerId, o.Status, o.DueDate, o.CreatedAtUtc, o.TotalAmount, o.Paid))
            .ToList();

        var overpaid = balances
            .Where(r => OwedRules.Balance(r.TotalAmount, r.Paid) < 0)
            .ToList();

        var owingRows = balances
            .Select(r =>
            {
                var balance = OwedRules.Balance(r.TotalAmount, r.Paid);
                if (balance <= 0)
                {
                    return null;
                }

                if (!OwedRules.OrderMatchesStatus(r.Status, statusFilter))
                {
                    return null;
                }

                if (query.CollectedOnly && r.Status != OrderStatus.Collected)
                {
                    return null;
                }

                var (bucket, ageDays, _) = OwedAge.Classify(r.DueDate, r.CreatedAtUtc, today);
                return new OwingOrder(
                    r.Id, r.DisplayRef, r.CustomerId, r.Status, r.DueDate, r.CreatedAtUtc,
                    r.TotalAmount, r.Paid, balance, ageDays, bucket,
                    r.Status == OrderStatus.Collected);
            })
            .Where(x => x is not null)
            .Select(x => x!)
            .ToList();

        var customerIds = owingRows.Select(o => o.CustomerId).Distinct().ToList();
        HashSet<string>? matchedCustomerIds = null;
        if (customerSearch is not null)
        {
            var searchQuery = CustomerSearchKeys.Parse(customerSearch);
            matchedCustomerIds = (await CustomerSearchFilter.Apply(
                    _db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)), searchQuery)
                .Select(c => c.Id)
                .ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();
        }

        var customers = await _db.Customers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.Phone, c.Email })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var customerMap = customers.ToDictionary(c => c.Id);

        var grouped = owingRows
            .GroupBy(o => o.CustomerId)
            .Select(g =>
            {
                if (!customerMap.TryGetValue(g.Key, out var customer))
                {
                    return null;
                }

                if (matchedCustomerIds is not null && !matchedCustomerIds.Contains(g.Key))
                {
                    return null;
                }

                var orders = g.OrderByDescending(o => o.AgeDays)
                    .ThenByDescending(o => o.IsCollectedUnpaid)
                    .ThenBy(o => o.DisplayRef, StringComparer.Ordinal)
                    .ToList();
                var totalOwed = orders.Sum(o => o.Balance);
                if (query.MinAmount is { } min && totalOwed < min)
                {
                    return null;
                }

                if (query.MaxAmount is { } max && totalOwed > max)
                {
                    return null;
                }

                var oldest = orders[0];
                if (ageFilter is not null && oldest.AgeBucket != ageFilter)
                {
                    return null;
                }

                return new CustomerAgg(
                    g.Key,
                    customer.Name,
                    customer.Phone,
                    customer.Email,
                    totalOwed,
                    orders.Count,
                    oldest.AgeDays,
                    oldest.AgeBucket,
                    orders.Any(o => o.IsCollectedUnpaid),
                    orders);
            })
            .Where(x => x is not null)
            .Select(x => x!)
            .ToList();

        return (grouped, overpaid);
    }

    public async Task<RecordResult<bool>> RecordReminderAsync(string? customerId, string? channel, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        if (!OwedRules.CanView(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.MoneyForbidden);
        }

        if (!OwedReminder.IsValidChannel(channel))
        {
            return RecordResult.Fail(RecordError.Validation, "Pick WhatsApp or email.");
        }

        var id = customerId?.Trim();
        if (string.IsNullOrEmpty(id)
            || !await _db.Customers.AsNoTracking().AnyAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false))
        {
            return RecordResult.Fail(RecordError.CustomerNotFound);
        }

        return true;
    }

    public async Task<RecordResult<CustomerStatementDto>> StatementAsync(string? customerId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        if (!OwedRules.CanView(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.MoneyForbidden);
        }

        if (from is { } f && to is { } t && f > t)
        {
            return RecordResult.Fail(RecordError.Validation, "The start date can't be after the end date.");
        }

        // One entitlement read serves both the OfficeTools gate and the receipt-phone rule below.
        var entitlements = await _plans.GetEntitlementsAsync(_currentUser.BusinessId, cancellationToken).ConfigureAwait(false);
        if (!Licensing.OfficeToolsRules.HasOfficeTools(entitlements))
        {
            return RecordResult.Fail(RecordError.OfficeToolsNotAllowed);
        }

        var id = customerId?.Trim();
        var customer = string.IsNullOrEmpty(id)
            ? null
            : await _db.Customers.AsNoTracking()
                .Where(c => c.Id == id)
                .Select(c => new { c.Id, c.Name, c.Phone, c.Email })
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (customer is null)
        {
            return RecordResult.Fail(RecordError.CustomerNotFound);
        }

        var orderRows = await _db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customer.Id)
            .Select(o => new { o.Id, o.DisplayRef, o.Status, o.TotalAmount, o.CreatedAtUtc, o.DateModifiedUtc })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var paymentRows = await _db.Payments.AsNoTracking()
            .Where(p => p.CustomerId == customer.Id)
            .Select(p => new { p.Id, p.OrderId, p.Amount, p.Method, p.RecordedAtUtc, p.IsVoided })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Businesses has no tenant filter, so scope it to the caller's own shop id explicitly.
        var shop = await _db.Businesses.AsNoTracking()
            .Where(b => b.Id == _currentUser.BusinessId)
            .Select(b => new { b.Name, b.Phone })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        var built = CustomerStatement.Build(
            orderRows.Select(o => new CustomerStatement.OrderInput(o.Id, o.DisplayRef, o.Status, o.TotalAmount, o.CreatedAtUtc, o.DateModifiedUtc)).ToList(),
            paymentRows.Select(p => new CustomerStatement.PaymentInput(p.Id, p.OrderId, p.Amount, p.Method, p.RecordedAtUtc, p.IsVoided)).ToList(),
            from, to);

        return new CustomerStatementDto(
            customer.Id, customer.Name, CustomerSearchKeys.FormatPhone(customer.Phone), customer.Email,
            shop?.Name ?? string.Empty,
            entitlements is { ShopPhoneOnReceipts: true } && !string.IsNullOrWhiteSpace(shop?.Phone)
                ? CustomerSearchKeys.FormatPhone(shop.Phone)
                : null,
            from, to, CustomerStatement.PeriodLabel(from, to),
            built.OpeningBalance, built.Lines, built.ClosingBalance, built.Orders);
    }

    public async Task<RecordResult<StatementFileDto>> StatementPdfAsync(string? customerId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default)
    {
        var statement = await StatementAsync(customerId, from, to, cancellationToken).ConfigureAwait(false);
        if (!statement.IsSuccess)
        {
            return RecordResult.Fail(statement.Error, statement.Detail);
        }

        var (bytes, fileName) = StatementPdf.Build(statement.Value!, BusinessTime.Today(_clock.UtcNow));
        return new StatementFileDto(bytes, fileName);
    }

    public async Task<RecordResult<OwedCsvExport>> OwedCsvAsync(OwedQuery query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        if (!OwedRules.CanView(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.MoneyForbidden);
        }

        ArgumentNullException.ThrowIfNull(query);
        if (ValidateFilter(query) is { } filterError)
        {
            return filterError;
        }

        var entitlements = await _plans.GetEntitlementsAsync(_currentUser.BusinessId, cancellationToken).ConfigureAwait(false);
        if (!Licensing.OfficeToolsRules.HasOfficeTools(entitlements))
        {
            return RecordResult.Fail(RecordError.OfficeToolsNotAllowed);
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        var (grouped, _) = await GroupedOwingAsync(query, today, cancellationToken).ConfigureAwait(false);
        var rows = SortGrouped(grouped, OwedRules.NormalizeSort(query.Sort))
            .SelectMany(c => c.Orders.Select(o => new OwedCsvRowDto(
                c.Name, CustomerSearchKeys.FormatPhone(c.Phone), o.DisplayRef, o.Status, o.CreatedAtUtc,
                o.DueDate, o.TotalAmount, o.PaidAmount, o.Balance, o.AgeDays,
                o.Status == OrderStatus.Collected)))
            .ToList();
        return new OwedCsvExport(rows);
    }

    public async Task<RecordResult<IReadOnlyList<TopOwingCustomerDto>>> TopOwingAsync(int take, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        if (!OwedRules.CanView(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.MoneyForbidden);
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        var (grouped, _) = await GroupedOwingAsync(new OwedQuery(), today, cancellationToken).ConfigureAwait(false);
        var rows = SortGrouped(grouped, OwedRules.SortOldest)
            .Take(Math.Clamp(take, 1, 20))
            .Select(c => new TopOwingCustomerDto(c.CustomerId, c.Name, c.TotalOwed, c.OrderCount,
                c.OldestAgeDays, c.AgeBucket, c.HasCollectedUnpaid))
            .ToList();
        return rows;
    }

    private static IEnumerable<CustomerAgg> SortGrouped(List<CustomerAgg> grouped, string? sort) => sort switch
    {
        OwedRules.SortBiggest => grouped
            .OrderByDescending(c => c.TotalOwed)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.CustomerId, StringComparer.Ordinal),
        OwedRules.SortName => grouped
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.CustomerId, StringComparer.Ordinal),
        _ => grouped
            .OrderByDescending(c => c.OldestAgeDays)
            .ThenByDescending(c => c.HasCollectedUnpaid)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.CustomerId, StringComparer.Ordinal)
    };

    private static RecordFailure? ValidateFilter(OwedQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Age) && !OwedAge.IsValid(query.Age.Trim()))
        {
            return new RecordFailure(RecordError.MoneyFilterInvalid, "Pick an age from the list.");
        }

        if (!OwedRules.IsValidStatusFilter(query.Status))
        {
            return new RecordFailure(RecordError.MoneyFilterInvalid, "Pick a status from the list.");
        }

        if (!OwedRules.IsValidSort(query.Sort))
        {
            return new RecordFailure(RecordError.MoneyFilterInvalid, "Pick a sort from the list.");
        }

        if (query.MinAmount is { } min && min < 0)
        {
            return new RecordFailure(RecordError.MoneyFilterInvalid, "Amount can't be negative.");
        }

        if (query.MaxAmount is { } max && max < 0)
        {
            return new RecordFailure(RecordError.MoneyFilterInvalid, "Amount can't be negative.");
        }

        if (query.MinAmount is { } lo && query.MaxAmount is { } hi && lo > hi)
        {
            return new RecordFailure(RecordError.MoneyFilterInvalid, "The lowest amount can't be more than the highest.");
        }

        return null;
    }

    private sealed record OrderBalanceRow(
        string Id,
        string DisplayRef,
        string CustomerId,
        string Status,
        DateOnly? DueDate,
        DateTimeOffset CreatedAtUtc,
        decimal TotalAmount,
        decimal Paid);

    private sealed record OwingOrder(
        string OrderId,
        string DisplayRef,
        string CustomerId,
        string Status,
        DateOnly? DueDate,
        DateTimeOffset CreatedAtUtc,
        decimal TotalAmount,
        decimal PaidAmount,
        decimal Balance,
        int AgeDays,
        string AgeBucket,
        bool IsCollectedUnpaid);

    private sealed record CustomerAgg(
        string CustomerId,
        string Name,
        string Phone,
        string? Email,
        decimal TotalOwed,
        int OrderCount,
        int OldestAgeDays,
        string AgeBucket,
        bool HasCollectedUnpaid,
        List<OwingOrder> Orders);
}
