using NeedleBase.Domain.Common;
using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Payments;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Customers;

public sealed class CustomerService : ICustomerService
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IPlanAccess _plans;

    public CustomerService(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, IPlanAccess plans)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _plans = plans;
    }

    public async Task<CustomerListOutcome> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? sort = null,
        bool owes = false,
        bool activeOrder = false,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        if (!CustomerListRules.TryNormalize(sort, out var normalized))
        {
            return CustomerListOutcome.Fail(RecordErrorMessages.Validation);
        }

        var seeMoney = PaymentRules.CanManage(_currentUser.Role);
        if (!seeMoney && normalized is CustomerListRules.Spend or CustomerListRules.Owes)
        {
            normalized = CustomerListRules.Name;
        }

        if (normalized == CustomerListRules.Spend
            && !await _plans.HasOfficeToolsAsync(_currentUser.BusinessId!, cancellationToken).ConfigureAwait(false))
        {
            return CustomerListOutcome.Fail(OfficeToolsRules.NotAllowedCode);
        }

        if (!seeMoney)
        {
            owes = false;
        }

        (page, pageSize) = PaginatedResponse<CustomerListItemDto>.Normalize(page, pageSize);
        var query = _db.Customers.AsNoTracking();
        var searched = !string.IsNullOrWhiteSpace(search);
        if (searched)
        {
            query = CustomerSearchFilter.Apply(query, CustomerSearchKeys.Parse(search));
        }

        var fast = normalized == CustomerListRules.Name && !owes && !activeOrder;
        List<CustomerRow> pageRows;
        var total = 0;
        if (fast)
        {
            total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
            pageRows = await query
                .OrderBy(c => c.Name)
                .ThenBy(c => c.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(c => new CustomerRow(c.Id, c.Name, c.Phone, c.DateModifiedUtc))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            pageRows = await query
                .OrderBy(c => c.Name)
                .ThenBy(c => c.Id)
                .Select(c => new CustomerRow(c.Id, c.Name, c.Phone, c.DateModifiedUtc))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        IReadOnlyList<string>? figureIds = fast || searched
            ? pageRows.Select(c => c.Id).ToList()
            : null;
        var figures = await LoadFiguresAsync(figureIds, cancellationToken).ConfigureAwait(false);

        if (!fast)
        {
            IEnumerable<CustomerRow> matched = pageRows;
            if (owes)
            {
                matched = matched.Where(c => figures.GetValueOrDefault(c.Id).Owes > 0);
            }

            if (activeOrder)
            {
                matched = matched.Where(c => figures.GetValueOrDefault(c.Id).ActiveCount > 0);
            }

            matched = normalized switch
            {
                CustomerListRules.LastVisit => matched
                    .OrderBy(c => figures.GetValueOrDefault(c.Id).LastVisit is null)
                    .ThenByDescending(c => figures.GetValueOrDefault(c.Id).LastVisit)
                    .ThenBy(c => c.Name, StringComparer.Ordinal)
                    .ThenBy(c => c.Id, StringComparer.Ordinal),
                CustomerListRules.Spend => matched
                    .OrderByDescending(c => figures.GetValueOrDefault(c.Id).Spend)
                    .ThenBy(c => c.Name, StringComparer.Ordinal)
                    .ThenBy(c => c.Id, StringComparer.Ordinal),
                CustomerListRules.Owes => matched
                    .OrderByDescending(c => figures.GetValueOrDefault(c.Id).Owes)
                    .ThenBy(c => c.Name, StringComparer.Ordinal)
                    .ThenBy(c => c.Id, StringComparer.Ordinal),
                _ => matched.OrderBy(c => c.Name, StringComparer.Ordinal).ThenBy(c => c.Id, StringComparer.Ordinal)
            };
            var all = matched.ToList();
            total = all.Count;
            pageRows = all.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        }

        var regularIds = await RegularIdsAsync(pageRows.Select(c => c.Id).ToList(), cancellationToken).ConfigureAwait(false);
        var items = pageRows.Select(c => ToListItem(c, figures.GetValueOrDefault(c.Id), seeMoney, regularIds.Contains(c.Id))).ToList();
        return CustomerListOutcome.Ok(PaginatedResponse<CustomerListItemDto>.Create(items, total, page, pageSize));
    }

    public async Task<CustomerDetailDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        EnsureBusiness();

        var customer = await _db.Customers
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new
            {
                c.Id,
                c.BusinessId,
                c.Name,
                c.Phone,
                c.Email,
                c.Notes,
                c.PhotoRef,
                c.CreatedAtUtc,
                c.DateModifiedUtc,
                MeasurementCount = _db.MeasurementProfiles.Count(m => m.CustomerId == c.Id)
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (customer is null)
        {
            return null;
        }

        return new CustomerDetailDto(
            customer.Id,
            customer.BusinessId,
            customer.Name,
            customer.Phone,
            customer.Notes,
            customer.PhotoRef,
            customer.CreatedAtUtc,
            customer.DateModifiedUtc,
            customer.MeasurementCount,
            customer.Email);
    }

    /// <summary>Customers whose number is the same as <paramref name="phone"/> (any formatting), for a duplicate warning.</summary>
    public async Task<IReadOnlyList<CustomerListItemDto>> FindByPhoneAsync(
        string? phone,
        string? excludeId,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        var digits = CustomerSearchKeys.PhoneDigits(PhoneNumbers.Normalize(phone));
        if (digits.Length < PhoneNumbers.MinDigits - 1)
        {
            return [];
        }

        var normalized = PhoneNumbers.Normalize(phone);
        var rows = await _db.Customers.AsNoTracking()
            .Where(c => EF.Property<string>(c, CustomerSearchKeys.PhoneDigitsColumn) == digits || c.Phone == normalized)
            .Where(c => excludeId == null || c.Id != excludeId)
            .OrderBy(c => c.Name)
            .Take(5)
            .Select(c => new CustomerListItemDto(c.Id, c.Name, c.Phone, c.DateModifiedUtc, null))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Where(c => PhoneNumbers.Same(c.Phone, normalized)).ToList();
    }

    public async Task<RecordResult<CustomerDetailDto>> CreateAsync(
        CreateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        var businessId = EnsureBusiness();
        var now = _clock.UtcNow;
        var id = string.IsNullOrWhiteSpace(request.Id) ? IdGenerator.NewId() : request.Id.Trim();

        var existing = await _db.Customers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            if (!string.Equals(existing.BusinessId, businessId, StringComparison.Ordinal))
            {
                return RecordResult.Fail(RecordError.CustomerConflict);
            }

            return await GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }

        if (!request.Lenient && PhoneNumbers.Check(request.Phone) is { } phoneError)
        {
            return RecordResult.Fail(RecordError.PhoneInvalid, phoneError);
        }

        if (!request.Lenient && EmailAddresses.CheckOptional(request.Email) is { } emailError)
        {
            return RecordResult.Fail(RecordError.Validation, emailError);
        }

        // Sync lenient: drop a bad optional email rather than fail the whole customer upsert.
        var email = request.Lenient && EmailAddresses.CheckOptional(request.Email) is not null
            ? null
            : request.Email;

        try
        {
            var entity = Customer.Create(
                id,
                businessId,
                request.Name,
                request.Phone,
                request.Notes,
                request.PhotoRef,
                now,
                email);
            _db.Customers.Add(entity);
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var detail = await GetByIdAsync(entity.Id, cancellationToken).ConfigureAwait(false);
            return detail;
        }
        catch (DbUpdateException)
        {
            var raced = await _db.Customers
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
                .ConfigureAwait(false);
            if (raced is not null && string.Equals(raced.BusinessId, businessId, StringComparison.Ordinal))
            {
                return await GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            }

            return RecordResult.Fail(RecordError.CustomerConflict);
        }
        catch (ArgumentException ex)
        {
            return RecordResult.Fail(RecordError.Validation, ex.Message);
        }
    }

    public async Task<RecordResult<CustomerDetailDto>> UpdateAsync(
        string id,
        UpdateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        var entity = await _db.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (entity is null)
        {
            return RecordResult.Fail(RecordError.CustomerNotFound);
        }

        if (StaleUpdate.IsStale(request.BaseModifiedUtc, entity.DateModifiedUtc))
        {
            return RecordResult.Fail(RecordError.Stale);
        }

        // Only a changed number must pass the format rule, so an old customer's notes stay editable.
        if (!request.Lenient && !PhoneNumbers.Same(request.Phone, entity.Phone) &&
            PhoneNumbers.Check(request.Phone) is { } phoneError)
        {
            return RecordResult.Fail(RecordError.PhoneInvalid, phoneError);
        }

        if (!request.Lenient && EmailAddresses.CheckOptional(request.Email) is { } emailError)
        {
            return RecordResult.Fail(RecordError.Validation, emailError);
        }

        var email = request.Lenient && EmailAddresses.CheckOptional(request.Email) is not null
            ? null
            : request.Email;

        try
        {
            entity.Update(request.Name, request.Phone, request.Notes, request.PhotoRef, _clock.UtcNow, email);
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var detail = await GetByIdAsync(entity.Id, cancellationToken).ConfigureAwait(false);
            return detail;
        }
        catch (ArgumentException ex)
        {
            return RecordResult.Fail(RecordError.Validation, ex.Message);
        }
    }

    public async Task<CustomerDeleteResult> DeleteAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        var entity = await _db.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (entity is null)
        {
            return CustomerDeleteResult.NotFound;
        }

        // Orders reference customers with FK Restrict: never orphan or cascade-delete orders.
        if (await _db.Orders.AnyAsync(o => o.CustomerId == id, cancellationToken).ConfigureAwait(false))
        {
            return CustomerDeleteResult.HasOrders;
        }

        // MeasurementProfiles cascade via FK OnDelete(Cascade).
        _db.Customers.Remove(entity);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Defensive: an order was added between the check and the delete (FK violation).
            if (await _db.Orders.AnyAsync(o => o.CustomerId == id, cancellationToken).ConfigureAwait(false))
            {
                return CustomerDeleteResult.HasOrders;
            }

            throw;
        }

        return CustomerDeleteResult.Deleted;
    }

    public async Task<CustomerSummaryDto?> GetSummaryAsync(string id, CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var found = await _db.Customers.AsNoTracking()
            .AnyAsync(c => c.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (!found)
        {
            return null;
        }

        var seeMoney = PaymentRules.CanManage(_currentUser.Role);
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == id)
            .OrderByDescending(o => o.CreatedAtUtc)
            .ThenByDescending(o => o.Id)
            .Select(o => new { o.Id, o.DisplayRef, o.Status, o.DueDate, o.TotalAmount, o.CreatedAtUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.CustomerId == id)
            .OrderByDescending(p => p.RecordedAtUtc)
            .ThenByDescending(p => p.Id)
            .Select(p => new { p.Id, p.OrderId, p.Method, p.Amount, p.RecordedAtUtc, p.IsVoided })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var measures = await _db.MeasurementProfiles.AsNoTracking()
            .Where(m => m.CustomerId == id)
            .Select(m => new { m.GarmentTemplate, m.Unit, m.MeasuredAtUtc, m.Id })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var paidByOrder = payments
            .Where(p => !p.IsVoided)
            .GroupBy(p => p.OrderId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        decimal BalanceOf(string orderId, decimal total)
        {
            paidByOrder.TryGetValue(orderId, out var paid);
            var balance = total - paid;
            return balance > 0 ? balance : 0m;
        }

        var balance = orders
            .Where(o => o.Status != OrderStatus.Cancelled)
            .Sum(o => BalanceOf(o.Id, o.TotalAmount));
        var spend = payments.Where(p => !p.IsVoided).Sum(p => p.Amount);
        DateTimeOffset? lastOrder = orders.Count == 0 ? null : orders.Max(o => o.CreatedAtUtc);
        var livePays = payments.Where(p => !p.IsVoided).ToList();
        DateTimeOffset? lastPay = livePays.Count == 0 ? null : livePays.Max(p => p.RecordedAtUtc);
        var last = Later(lastOrder, lastPay);
        DateTimeOffset? first = orders.Count == 0 ? null : orders.Min(o => o.CreatedAtUtc);

        var orderPage = orders
            .Take(PaginationDefaults.DefaultPageSize)
            .Select(o => new CustomerSummaryOrderDto(
                o.Id,
                o.DisplayRef,
                o.Status,
                OrderStatus.DisplayName(o.Status),
                o.DueDate,
                seeMoney ? o.TotalAmount : null,
                seeMoney ? o.Status == OrderStatus.Cancelled ? 0m : BalanceOf(o.Id, o.TotalAmount) : null))
            .ToList();
        var paymentPage = seeMoney
            ? payments
                .Take(PaginationDefaults.DefaultPageSize)
                .Select(p => new CustomerSummaryPaymentDto(
                    p.Id,
                    p.OrderId,
                    p.Method,
                    PaymentMethod.DisplayName(p.Method),
                    p.Amount,
                    Money.Format(p.Amount),
                    p.RecordedAtUtc,
                    Money.Date(p.RecordedAtUtc),
                    p.IsVoided))
                .ToList()
            : [];
        var measureRows = measures
            .GroupBy(m => m.GarmentTemplate)
            .Select(g => g.OrderByDescending(m => m.MeasuredAtUtc).ThenByDescending(m => m.Id, StringComparer.Ordinal).First())
            .OrderBy(m => GarmentTemplate.DisplayName(m.GarmentTemplate), StringComparer.Ordinal)
            .Select(m =>
            {
                var day = Accra(m.MeasuredAtUtc);
                return new CustomerSummaryMeasureDto(
                    m.GarmentTemplate,
                    GarmentTemplate.DisplayName(m.GarmentTemplate),
                    m.Unit,
                    day,
                    Day(day));
            })
            .ToList();

        var lastDay = last is { } at ? Accra(at) : (DateOnly?)null;
        var firstDay = first is { } from ? Accra(from) : (DateOnly?)null;
        var window = CustomerInsightRules.RegularWindowStart(BusinessTime.Today(_clock.UtcNow));
        var isRegular = orders.Count(o => o.Status != OrderStatus.Cancelled && o.CreatedAtUtc >= window) >= CustomerInsightRules.RegularOrders;
        return new CustomerSummaryDto(
            id,
            firstDay,
            firstDay is { } shownFirst ? Day(shownFirst) : null,
            lastDay,
            lastDay is { } shownLast ? Day(shownLast) : null,
            orders.Count,
            seeMoney ? spend : null,
            seeMoney ? $"Spent with you {Money.Format(spend)}" : null,
            seeMoney ? balance : null,
            seeMoney ? balance == 0 ? "Owes nothing" : $"Owes {Money.Format(balance)}" : null,
            orderPage,
            orders.Count,
            paymentPage,
            seeMoney ? payments.Count : 0,
            measureRows,
            isRegular);
    }

    private async Task<Dictionary<string, Figure>> LoadFiguresAsync(
        IReadOnlyList<string>? ids,
        CancellationToken cancellationToken)
    {
        if (ids is { Count: 0 })
        {
            return [];
        }

        var orders = _db.Orders.AsNoTracking();
        var livePayments = _db.Payments.AsNoTracking().Where(p => !p.IsVoided);
        if (ids is not null)
        {
            orders = orders.Where(o => ids.Contains(o.CustomerId));
            livePayments = livePayments.Where(p => ids.Contains(p.CustomerId));
        }

        var orderGroups = await orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new OrderStat(
                g.Key,
                g.Count(),
                g.Count(o => o.Status != OrderStatus.Collected && o.Status != OrderStatus.Cancelled),
                g.Max(o => (DateTimeOffset?)o.CreatedAtUtc)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var payGroups = await livePayments
            .GroupBy(p => p.CustomerId)
            .Select(g => new PayStat(g.Key, g.Sum(p => p.Amount), g.Max(p => (DateTimeOffset?)p.RecordedAtUtc)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var openOrders = _db.Orders.AsNoTracking().Where(o => o.Status != OrderStatus.Cancelled);
        if (ids is not null)
        {
            openOrders = openOrders.Where(o => ids.Contains(o.CustomerId));
        }

        var open = await openOrders
            .Select(o => new { o.Id, o.CustomerId, o.TotalAmount })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var paidByOrder = await livePayments
            .GroupBy(p => p.OrderId)
            .Select(g => new { OrderId = g.Key, Amount = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.OrderId, x => x.Amount, cancellationToken)
            .ConfigureAwait(false);

        var owes = new Dictionary<string, decimal>();
        foreach (var order in open)
        {
            paidByOrder.TryGetValue(order.Id, out var paid);
            var balance = order.TotalAmount - paid;
            if (balance <= 0)
            {
                continue;
            }

            owes[order.CustomerId] = owes.GetValueOrDefault(order.CustomerId) + balance;
        }

        var payMap = payGroups.ToDictionary(p => p.CustomerId);
        var result = new Dictionary<string, Figure>(orderGroups.Count);
        foreach (var order in orderGroups)
        {
            payMap.TryGetValue(order.CustomerId, out var pay);
            result[order.CustomerId] = new Figure(
                order.OrderCount,
                order.ActiveCount,
                Later(order.LastOrder, pay?.LastPay),
                pay?.Spend ?? 0m,
                owes.GetValueOrDefault(order.CustomerId));
        }

        foreach (var pay in payGroups)
        {
            if (result.ContainsKey(pay.CustomerId))
            {
                continue;
            }

            result[pay.CustomerId] = new Figure(0, 0, pay.LastPay, pay.Spend, owes.GetValueOrDefault(pay.CustomerId));
        }

        return result;
    }

    public Task<CustomerInsightsOutcome> InsightsAsync(
        string? kind,
        int? days,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default) =>
        InsightsCoreAsync(kind, days, page, pageSize, export: false, maxRows: 0, cancellationToken);

    public Task<CustomerInsightsOutcome> InsightsExportAsync(
        string? kind,
        int? days,
        int maxRows,
        CancellationToken cancellationToken = default) =>
        InsightsCoreAsync(kind, days, 1, maxRows, export: true, maxRows, cancellationToken);

    private async Task<CustomerInsightsOutcome> InsightsCoreAsync(
        string? kind,
        int? days,
        int page,
        int pageSize,
        bool export,
        int maxRows,
        CancellationToken cancellationToken)
    {
        EnsureBusiness();
        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return CustomerInsightsOutcome.Fail(CustomerInsightRules.ForbiddenCode);
        }

        if (!await _plans.HasOfficeToolsAsync(_currentUser.BusinessId!, cancellationToken).ConfigureAwait(false))
        {
            return CustomerInsightsOutcome.Fail(OfficeToolsRules.NotAllowedCode);
        }

        if (!CustomerInsightRules.TryKind(kind, out var normalized))
        {
            return CustomerInsightsOutcome.Fail(RecordErrorMessages.Validation);
        }

        int? usedDays = null;
        if (normalized == CustomerInsightRules.Lapsed)
        {
            if (!CustomerInsightRules.TryDays(days, out var parsed))
            {
                return CustomerInsightsOutcome.Fail(RecordErrorMessages.Validation);
            }

            usedDays = parsed;
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        var picks = await LoadPicksAsync(normalized, today, usedDays, cancellationToken).ConfigureAwait(false);
        if (export)
        {
            var take = Math.Max(1, maxRows);
            var slice = picks.Take(take).ToList();
            var rows = await ToInsightRowsAsync(slice, loadConsent: false, cancellationToken).ConfigureAwait(false);
            return CustomerInsightsOutcome.Export(rows, picks.Count, normalized, usedDays);
        }

        (page, pageSize) = PaginatedResponse<CustomerInsightRowDto>.Normalize(page, pageSize);
        var pagePicks = picks.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var pageRows = await ToInsightRowsAsync(pagePicks, loadConsent: true, cancellationToken).ConfigureAwait(false);
        return CustomerInsightsOutcome.Ok(
            PaginatedResponse<CustomerInsightRowDto>.Create(pageRows, picks.Count, page, pageSize),
            normalized,
            usedDays);
    }

    private async Task<List<CustomerInsightPick>> LoadPicksAsync(
        string kind,
        DateOnly today,
        int? days,
        CancellationToken cancellationToken)
    {
        var window = CustomerInsightRules.RegularWindowStart(today);
        var recent = await _db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Cancelled && o.CreatedAtUtc >= window)
            .GroupBy(o => o.CustomerId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var lifetime = await _db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Cancelled)
            .GroupBy(o => o.CustomerId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var lastOrders = await _db.Orders.AsNoTracking()
            .GroupBy(o => o.CustomerId)
            .Select(g => new { Id = g.Key, Last = g.Max(o => (DateTimeOffset?)o.CreatedAtUtc) })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var pays = await _db.Payments.AsNoTracking()
            .Where(p => !p.IsVoided)
            .GroupBy(p => p.CustomerId)
            .Select(g => new { Id = g.Key, Spend = g.Sum(p => p.Amount), Last = g.Max(p => (DateTimeOffset?)p.RecordedAtUtc) })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var recentMap = recent.ToDictionary(x => x.Id, x => x.Count);
        var lifetimeMap = lifetime.ToDictionary(x => x.Id, x => x.Count);
        var lastOrderMap = lastOrders.ToDictionary(x => x.Id, x => x.Last);
        var payMap = pays.ToDictionary(x => x.Id);

        List<string> ids;
        if (kind == CustomerInsightRules.Lapsed)
        {
            var cut = CustomerInsightRules.LapsedBefore(today, days ?? CustomerInsightRules.DefaultDays);
            ids = lifetimeMap
                .Where(kv => kv.Value >= 1)
                .Select(kv => kv.Key)
                .Where(id =>
                {
                    payMap.TryGetValue(id, out var pay);
                    lastOrderMap.TryGetValue(id, out var lastOrder);
                    var last = Later(lastOrder, pay?.Last);
                    return last is { } at && at < cut;
                })
                .ToList();
        }
        else
        {
            ids = recentMap.Where(kv => kv.Value >= CustomerInsightRules.RegularOrders).Select(kv => kv.Key).ToList();
        }

        if (ids.Count == 0)
        {
            return [];
        }

        var people = await _db.Customers.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.Phone })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var inputs = new List<CustomerInsightInput>(people.Count);
        foreach (var person in people)
        {
            payMap.TryGetValue(person.Id, out var pay);
            lastOrderMap.TryGetValue(person.Id, out var lastOrder);
            inputs.Add(new CustomerInsightInput(
                person.Id,
                person.Name,
                person.Phone,
                recentMap.GetValueOrDefault(person.Id),
                lifetimeMap.GetValueOrDefault(person.Id),
                Later(lastOrder, pay?.Last),
                pay?.Spend ?? 0m));
        }

        return CustomerInsightRules.Select(kind, kind == CustomerInsightRules.Lapsed
            ? CustomerInsightRules.LapsedBefore(today, days ?? CustomerInsightRules.DefaultDays)
            : null, inputs);
    }

    private async Task<List<CustomerInsightRowDto>> ToInsightRowsAsync(
        IReadOnlyList<CustomerInsightPick> picks,
        bool loadConsent,
        CancellationToken cancellationToken)
    {
        if (picks.Count == 0)
        {
            return [];
        }

        HashSet<string> agreed = [];
        if (loadConsent)
        {
            var ids = picks.Select(p => p.Id).ToList();
            var opted = await _db.WhatsAppConsents.AsNoTracking()
                .Where(w => ids.Contains(w.CustomerId) && w.OptedIn)
                .Select(w => w.CustomerId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            agreed = opted.ToHashSet(StringComparer.Ordinal);
        }

        return picks.Select(p =>
        {
            var day = p.LastVisit is { } at ? Accra(at) : (DateOnly?)null;
            return new CustomerInsightRowDto(
                p.Id,
                p.Name,
                p.Phone,
                p.OrderCount,
                p.Spend,
                Money.Format(p.Spend),
                day,
                day is { } shown ? Day(shown) : null,
                agreed.Contains(p.Id));
        }).ToList();
    }

    private async Task<HashSet<string>> RegularIdsAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var window = CustomerInsightRules.RegularWindowStart(BusinessTime.Today(_clock.UtcNow));
        var counts = await _db.Orders.AsNoTracking()
            .Where(o => ids.Contains(o.CustomerId) && o.Status != OrderStatus.Cancelled && o.CreatedAtUtc >= window)
            .GroupBy(o => o.CustomerId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return counts
            .Where(c => c.Count >= CustomerInsightRules.RegularOrders)
            .Select(c => c.Id)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static CustomerListItemDto ToListItem(CustomerRow customer, Figure figure, bool seeMoney, bool isRegular) =>
        new(
            customer.Id,
            customer.Name,
            customer.Phone,
            customer.DateModifiedUtc,
            null,
            figure.LastVisit is { } at ? Accra(at) : null,
            figure.OrderCount,
            seeMoney ? figure.Owes : null,
            isRegular);

    private static DateTimeOffset? Later(DateTimeOffset? left, DateTimeOffset? right) =>
        left is null ? right : right is null || left >= right ? left : right;

    private static DateOnly Accra(DateTimeOffset utc) =>
        DateOnly.FromDateTime(BusinessTime.ToLocal(utc).DateTime);

    private static string Day(DateOnly day) =>
        day.ToString("dd MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GH"));

    private string EnsureBusiness()
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        return _currentUser.BusinessId;
    }

    private sealed record CustomerRow(string Id, string Name, string Phone, DateTimeOffset DateModifiedUtc);

    private readonly record struct Figure(
        int OrderCount,
        int ActiveCount,
        DateTimeOffset? LastVisit,
        decimal Spend,
        decimal Owes);

    private sealed record OrderStat(string CustomerId, int OrderCount, int ActiveCount, DateTimeOffset? LastOrder);

    private sealed record PayStat(string CustomerId, decimal Spend, DateTimeOffset? LastPay);
}

/// <summary>Query names for <c>GET api/customers</c>. Blank means name.</summary>
public static class CustomerListRules
{
    public const string Name = "name";
    public const string LastVisit = "lastVisit";
    public const string Spend = "spend";
    public const string Owes = "owes";

    public static bool TryNormalize(string? sort, out string normalized)
    {
        if (string.IsNullOrWhiteSpace(sort))
        {
            normalized = Name;
            return true;
        }

        normalized = sort.Trim().ToLowerInvariant() switch
        {
            "name" => Name,
            "lastvisit" => LastVisit,
            "spend" => Spend,
            "owes" => Owes,
            _ => string.Empty
        };
        return normalized.Length > 0;
    }
}
