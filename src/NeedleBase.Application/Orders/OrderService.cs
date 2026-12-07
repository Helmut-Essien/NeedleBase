using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Email;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Payments;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Orders;

public sealed class OrderService : IOrderService
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IPlanAccess _plans;
    private readonly IPlanEmailNotifier _planEmails;
    private readonly PlanEmailAssignmentBuffer _assignmentEmails;

    public OrderService(
        IApplicationDbContext db,
        ICurrentUser currentUser,
        IClock clock,
        IPlanAccess plans,
        IPlanEmailNotifier planEmails,
        PlanEmailAssignmentBuffer assignmentEmails)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _plans = plans;
        _planEmails = planEmails;
        _assignmentEmails = assignmentEmails;
    }

    public Task<PaginatedResponse<OrderListItemDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default) =>
        ListAsync(page, pageSize, search, status, null, null, cancellationToken);

    public Task<PaginatedResponse<OrderListItemDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        string? sort,
        string? assignedTo,
        CancellationToken cancellationToken = default) =>
        ListAsync(new OrderListQuery
        {
            Page = page,
            PageSize = pageSize,
            Search = search,
            Status = status,
            Sort = sort,
            AssignedTo = assignedTo
        }, cancellationToken);

    public async Task<PaginatedResponse<OrderListItemDto>> ListAsync(
        OrderListQuery listQuery,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        var (page, pageSize) = PaginatedResponse<OrderListItemDto>.Normalize(listQuery.Page, listQuery.PageSize);
        var today = BusinessTime.Today(_clock.UtcNow);
        var query = FilteredOrders(listQuery, today);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await Ordered(query, listQuery.Sort)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Order.Id,
                x.Order.DisplayRef,
                x.Order.CustomerId,
                x.CustomerName,
                x.Order.Status,
                x.Order.DueDate,
                x.Order.FittingDate,
                x.Order.TotalAmount,
                x.Order.DateModifiedUtc,
                x.Order.AssignedToUserId
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        Dictionary<string, int>? pieces = null;
        if (listQuery.IncludePieces && rows.Count > 0)
        {
            var ids = rows.Select(x => x.Id).ToList();
            var sums = await _db.OrderLines.AsNoTracking()
                .Where(l => ids.Contains(l.OrderId))
                .GroupBy(l => l.OrderId)
                .Select(g => new { g.Key, Qty = g.Sum(l => l.Quantity) })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            pieces = sums.ToDictionary(x => x.Key, x => x.Qty, StringComparer.Ordinal);
        }

        var items = rows.Select(x => new OrderListItemDto(
            x.Id,
            x.DisplayRef,
            x.CustomerId,
            x.CustomerName,
            x.Status,
            x.DueDate,
            x.TotalAmount,
            x.DateModifiedUtc,
            OrderStatus.IsOverdue(x.Status, x.DueDate, today),
            x.AssignedToUserId,
            FittingDate: x.FittingDate,
            Pieces: pieces is null ? null : pieces.GetValueOrDefault(x.Id))).ToList();

        return PaginatedResponse<OrderListItemDto>.Create(items, total, page, pageSize);
    }

    public async Task<RecordResult<OrderCsvExport>> OrdersCsvAsync(
        OrderListQuery listQuery,
        CancellationToken cancellationToken = default,
        int maxRows = CsvWriter.DefaultMaxRows)
    {
        var businessId = EnsureBusiness();
        ArgumentNullException.ThrowIfNull(listQuery);

        // Plan check before any order rows are read (web-plan O4). A lapsed shop still passes: this is a read.
        var entitlements = await _plans.GetEntitlementsAsync(businessId, cancellationToken).ConfigureAwait(false);
        if (!OfficeToolsRules.HasOfficeTools(entitlements))
        {
            return RecordResult.Fail(RecordError.OfficeToolsNotAllowed);
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        var query = FilteredOrders(listQuery, today);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var includeMoney = PaymentRules.CanManage(_currentUser.Role);
        var cap = maxRows < 1 ? CsvWriter.DefaultMaxRows : maxRows;
        var slice = await Ordered(query, listQuery.Sort)
            .Take(cap)
            .Select(x => new
            {
                x.Order.DisplayRef,
                x.CustomerName,
                x.CustomerPhone,
                x.Order.Status,
                x.Order.CreatedAtUtc,
                x.Order.DueDate,
                x.Order.TotalAmount,
                x.Order.AssignedToUserId,
                Paid = _db.Payments
                    .Where(p => p.OrderId == x.Order.Id && !p.IsVoided)
                    .Sum(p => (decimal?)p.Amount) ?? 0m
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var assigneeIds = slice
            .Select(r => r.AssignedToUserId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .Cast<string>()
            .ToList();
        var names = await _db.MemberNamesAsync(assigneeIds, cancellationToken).ConfigureAwait(false);

        var rows = slice.Select(r =>
        {
            decimal? paid = includeMoney ? r.Paid : null;
            // Balance is what is left on the order (total minus non-voided payments), including a cancelled one,
            // so Total, Paid and Balance add up. The "Has a balance" filter still skips cancelled orders.
            decimal? balance = includeMoney ? r.TotalAmount - r.Paid : null;
            var assigned = r.AssignedToUserId is { Length: > 0 } id
                ? names.GetValueOrDefault(id, string.Empty)
                : string.Empty;
            return new OrderCsvRow(
                r.DisplayRef,
                r.CustomerName,
                CustomerSearchKeys.FormatPhone(r.CustomerPhone),
                r.Status,
                r.CreatedAtUtc,
                r.DueDate,
                r.TotalAmount,
                paid,
                balance,
                assigned);
        }).ToList();

        return new OrderCsvExport(rows, total, includeMoney);
    }

    /// <summary>The O1 list filters, shared by the paged list and the CSV so the file matches the screen.</summary>
    private IQueryable<ListSource> FilteredOrders(OrderListQuery listQuery, DateOnly today)
    {
        var search = listQuery.Search;
        var assignedTo = listQuery.AssignedTo;
        var query =
            from o in _db.Orders.AsNoTracking()
            join c in _db.Customers.AsNoTracking() on o.CustomerId equals c.Id
            select new ListSource { Order = o, CustomerName = c.Name, CustomerPhone = c.Phone };

        var statusTokens = (listQuery.Status ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (statusTokens.Length == 1
            && string.Equals(statusTokens[0], OrderListSort.OpenFilter, StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(x => x.Order.Status != OrderStatus.Collected && x.Order.Status != OrderStatus.Cancelled);
        }
        else if (statusTokens.Length > 0)
        {
            var statuses = statusTokens.ToList();
            query = query.Where(x => statuses.Contains(x.Order.Status));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var refTerm = SearchText.Ref(search);
            var matching = CustomerSearchFilter.Apply(_db.Customers.AsNoTracking(), CustomerSearchKeys.Parse(search))
                .Select(c => c.Id);
            query = query.Where(x =>
                x.Order.DisplayRef.Contains(refTerm) ||
                matching.Contains(x.Order.CustomerId));
        }

        if (!string.IsNullOrWhiteSpace(assignedTo))
        {
            if (assignedTo.Trim().Equals(OrderListQuery.UnassignedAssignee, StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.Order.AssignedToUserId == null || x.Order.AssignedToUserId == string.Empty);
            }
            else
            {
                var assignee = assignedTo.Trim().Equals("me", StringComparison.OrdinalIgnoreCase)
                    ? _currentUser.UserId
                    : assignedTo.Trim();
                // No caller id ("me" without a user) must match nothing, not orders stored with an empty assignee.
                query = string.IsNullOrEmpty(assignee)
                    ? query.Where(_ => false)
                    : query.Where(x => x.Order.AssignedToUserId == assignee);
            }
        }

        if (listQuery.DueFrom is { } dueFrom)
        {
            query = query.Where(x => x.Order.DueDate >= dueFrom);
        }

        if (listQuery.DueTo is { } dueTo)
        {
            query = query.Where(x => x.Order.DueDate <= dueTo);
        }

        if (listQuery.CreatedFrom is { } createdFrom)
        {
            var createdFromUtc = BusinessTime.StartOfDayUtc(createdFrom);
            query = query.Where(x => x.Order.CreatedAtUtc >= createdFromUtc);
        }

        if (listQuery.CreatedTo is { } createdTo)
        {
            var createdToUtcExclusive = BusinessTime.StartOfDayUtc(createdTo.AddDays(1));
            query = query.Where(x => x.Order.CreatedAtUtc < createdToUtcExclusive);
        }

        if (listQuery.FittingFrom is { } fittingFrom)
        {
            query = query.Where(x => x.Order.FittingDate != null && x.Order.FittingDate >= fittingFrom);
        }

        if (listQuery.FittingTo is { } fittingTo)
        {
            query = query.Where(x => x.Order.FittingDate != null && x.Order.FittingDate <= fittingTo);
        }

        if (listQuery.MinTotal is { } minTotal)
        {
            query = query.Where(x => x.Order.TotalAmount >= minTotal);
        }

        if (listQuery.MaxTotal is { } maxTotal)
        {
            query = query.Where(x => x.Order.TotalAmount <= maxTotal);
        }

        if (listQuery.Overdue)
        {
            query = query.Where(x => x.Order.DueDate != null && x.Order.DueDate < today
                && x.Order.Status != OrderStatus.Collected && x.Order.Status != OrderStatus.Cancelled);
        }

        // Money filter: Tailors never see payments, so for them the flag is ignored, not refused (web-plan O1).
        if (listQuery.HasBalance && PaymentRules.CanManage(_currentUser.Role))
        {
            query = query.Where(x => x.Order.Status != OrderStatus.Cancelled
                && x.Order.TotalAmount > (_db.Payments
                    .Where(p => p.OrderId == x.Order.Id && !p.IsVoided)
                    .Sum(p => (decimal?)p.Amount) ?? 0m));
        }

        return query;
    }

    private static IOrderedQueryable<ListSource> Ordered(IQueryable<ListSource> query, string? sort) =>
        sort?.Trim() switch
        {
            var s when string.Equals(s, OrderListSort.Due, StringComparison.OrdinalIgnoreCase) =>
                query.OrderBy(x => x.Order.DueDate == null).ThenBy(x => x.Order.DueDate).ThenBy(x => x.Order.Id),
            var s when string.Equals(s, OrderListSort.Oldest, StringComparison.OrdinalIgnoreCase) =>
                query.OrderBy(x => x.Order.CreatedAtUtc).ThenBy(x => x.Order.Id),
            var s when string.Equals(s, OrderListSort.Customer, StringComparison.OrdinalIgnoreCase) =>
                query.OrderBy(x => x.CustomerName).ThenByDescending(x => x.Order.CreatedAtUtc).ThenByDescending(x => x.Order.Id),
            var s when string.Equals(s, OrderListSort.Total, StringComparison.OrdinalIgnoreCase) =>
                query.OrderByDescending(x => x.Order.TotalAmount).ThenByDescending(x => x.Order.CreatedAtUtc).ThenByDescending(x => x.Order.Id),
            _ => query.OrderByDescending(x => x.Order.CreatedAtUtc).ThenByDescending(x => x.Order.Id)
        };

    /// <summary>Join row for the orders list and the CSV. Not an entity.</summary>
    private sealed class ListSource
    {
        public Order Order { get; set; } = null!;
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerPhone { get; set; } = string.Empty;
    }

    public async Task<OrderDetailDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        var today = BusinessTime.Today(_clock.UtcNow);

        var row = await (
            from o in _db.Orders.AsNoTracking()
            join c in _db.Customers.AsNoTracking() on o.CustomerId equals c.Id
            where o.Id == id
            select new
            {
                Order = o,
                CustomerName = c.Name,
                CustomerPhone = c.Phone
            }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        var lines = await _db.OrderLines.AsNoTracking()
            .Where(l => l.OrderId == id)
            .OrderBy(l => l.SortOrder)
            .ThenBy(l => l.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return MapDetail(row.Order, row.CustomerName, row.CustomerPhone, lines, today);
    }

    public async Task<OrderResult> CreateAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var businessId = EnsureBusiness();
        var now = _clock.UtcNow;
        var id = string.IsNullOrWhiteSpace(request.Id) ? IdGenerator.NewId() : request.Id.Trim();

        // Idempotency is per order id (client ULID). Line ids are always server-generated.
        var existing = await _db.Orders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            return string.Equals(existing.BusinessId, businessId, StringComparison.Ordinal)
                ? OrderResult.Ok(await GetByIdAsync(id, cancellationToken).ConfigureAwait(false))
                : OrderResult.Fail(OrderError.IdConflict);
        }

        var customerExists = await _db.Customers.AsNoTracking()
            .AnyAsync(c => c.Id == request.CustomerId, cancellationToken)
            .ConfigureAwait(false);
        if (!customerExists)
        {
            return OrderResult.Fail(OrderError.CustomerNotFound);
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            return OrderResult.Fail(OrderError.Invalid, "An order needs at least one garment line.");
        }

        if (!await IsActiveMemberAsync(request.AssignedToUserId, cancellationToken).ConfigureAwait(false))
        {
            return OrderResult.Fail(OrderError.AssigneeInvalid);
        }

        try
        {
            var profileIds = OrderLineFactory.ProfileIds(request.Lines);
            var profilesById = profileIds.Count == 0
                ? new Dictionary<string, MeasurementProfile>(StringComparer.Ordinal)
                : await _db.MeasurementProfiles.AsNoTracking()
                    .Where(m => m.CustomerId == request.CustomerId && profileIds.Contains(m.Id))
                    .ToDictionaryAsync(m => m.Id, StringComparer.Ordinal, cancellationToken)
                    .ConfigureAwait(false);

            var (lines, lineError) = OrderLineFactory.Build(businessId, id, request.Lines, profilesById, request.Lenient);
            if (lines is null)
            {
                return OrderResult.Fail(lineError);
            }

            var entity = Order.Create(
                id,
                businessId,
                request.CustomerId,
                request.DueDate,
                request.FittingDate,
                request.AssignedToUserId,
                request.Notes,
                lines,
                now);

            if (OrderLineFactory.TotalMismatch(request.TotalAmount, entity.TotalAmount))
            {
                return OrderResult.Fail(OrderError.TotalMismatch);
            }

            await EnsureUniqueDisplayRefAsync(entity, cancellationToken).ConfigureAwait(false);
            _db.Orders.Add(entity);

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    break;
                }
                catch (DbUpdateException) when (attempt < 3)
                {
                    var raced = await _db.Orders
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
                        .ConfigureAwait(false);
                    if (raced is not null)
                    {
                        _db.Orders.Entry(entity).State = EntityState.Detached;
                        return string.Equals(raced.BusinessId, businessId, StringComparison.Ordinal)
                            ? OrderResult.Ok(await GetByIdAsync(id, cancellationToken).ConfigureAwait(false))
                            : OrderResult.Fail(OrderError.IdConflict);
                    }

                    // Otherwise the (BusinessId, DisplayRef) unique index raced: pick a new ref and retry.
                    entity.ReassignDisplayRef(Order.NewRandomDisplayRef());
                }
            }

            var created = await GetByIdAsync(entity.Id, cancellationToken).ConfigureAwait(false);
            await NotifyAssignmentAfterSaveAsync(
                businessId, entity.Id, entity.DisplayRef, created?.CustomerName ?? "a customer", entity.DueDate,
                previousAssigneeUserId: null, entity.AssignedToUserId, cancellationToken).ConfigureAwait(false);
            return OrderResult.Ok(created!);
        }
        catch (ArgumentException ex)
        {
            return OrderResult.Fail(OrderLineFactory.FromException(ex), ex.Message);
        }
    }

    /// <summary>
    /// Owner/Manager edit: header and, when <see cref="UpdateOrderRequest.Lines"/> is set, the garment lines (rules in
    /// <see cref="OrderEditor"/>). Runs under the order row lock so a payment recorded at the same moment can't slip
    /// under the "total ≥ paid" check.
    /// </summary>
    public async Task<OrderResult> UpdateAsync(
        string id,
        UpdateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        if (!OrderEditor.CanEdit(_currentUser.Role))
        {
            return OrderResult.Fail(OrderError.Forbidden);
        }

        if (_db.HasActiveTransaction)
        {
            // Outer transaction (e.g. sync push) owns commit/rollback and buffer flush.
            return await UpdateLockedAsync(id, request, cancellationToken).ConfigureAwait(false);
        }

        var updated = await _db.InTransactionAsync(async ct =>
        {
            var r = await UpdateLockedAsync(id, request, ct).ConfigureAwait(false);
            return (r, r.Error == OrderError.None);
        }, cancellationToken).ConfigureAwait(false);
        if (updated.Error == OrderError.None)
        {
            await _assignmentEmails.FlushAsync(_planEmails, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            _assignmentEmails.Clear();
        }

        return updated;
    }

    /// <summary>
    /// Assign/unassign only (code-gaps G14). Same role, terminal, stale, active-member, audit and assignment-email
    /// rules as <see cref="UpdateAsync"/>. Header fields are read under the order row lock so a concurrent notes/due
    /// edit is not overwritten by a stale pre-read.
    /// </summary>
    public async Task<OrderResult> UpdateAssigneeAsync(
        string id,
        UpdateOrderAssigneeRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        if (!OrderEditor.CanEdit(_currentUser.Role))
        {
            return OrderResult.Fail(OrderError.Forbidden);
        }

        if (_db.HasActiveTransaction)
        {
            return await UpdateAssigneeLockedAsync(id, request, cancellationToken).ConfigureAwait(false);
        }

        var updated = await _db.InTransactionAsync(async ct =>
        {
            var r = await UpdateAssigneeLockedAsync(id, request, ct).ConfigureAwait(false);
            return (r, r.Error == OrderError.None);
        }, cancellationToken).ConfigureAwait(false);
        if (updated.Error == OrderError.None)
        {
            await _assignmentEmails.FlushAsync(_planEmails, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            _assignmentEmails.Clear();
        }

        return updated;
    }

    /// <summary>Lock the row, then apply assignee with the locked header (due/fitting/notes).</summary>
    private async Task<OrderResult> UpdateAssigneeLockedAsync(
        string id,
        UpdateOrderAssigneeRequest request,
        CancellationToken cancellationToken)
    {
        await _db.LockOrderAsync(id, cancellationToken).ConfigureAwait(false);
        var current = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new { o.DueDate, o.FittingDate, o.Notes })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            return OrderResult.Fail(OrderError.NotFound);
        }

        // UpdateLockedAsync locks again in this same transaction (safe) and reloads the tracked entity.
        return await UpdateLockedAsync(id, new UpdateOrderRequest
        {
            BaseModifiedUtc = request.BaseModifiedUtc,
            DueDate = current.DueDate,
            FittingDate = current.FittingDate,
            Notes = current.Notes,
            AssignedToUserId = string.IsNullOrWhiteSpace(request.AssignedToUserId) ? null : request.AssignedToUserId.Trim(),
            Lines = null
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OrderResult> UpdateLockedAsync(string id, UpdateOrderRequest request, CancellationToken cancellationToken)
    {
        await _db.LockOrderAsync(id, cancellationToken).ConfigureAwait(false);
        var entity = await _db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (entity is null)
        {
            return OrderResult.Fail(OrderError.NotFound);
        }

        if (StaleUpdate.IsStale(request.BaseModifiedUtc, entity.DateModifiedUtc))
        {
            return OrderResult.Fail(OrderError.Stale);
        }

        if (OrderStatus.IsTerminal(entity.Status))
        {
            return OrderResult.Fail(OrderError.Locked);
        }

        // Re-saving the current assignee is allowed even if they have since been deactivated (editing notes on
        // their order must not fail); a newly chosen assignee must be an active member.
        if (!string.Equals(request.AssignedToUserId?.Trim(), entity.AssignedToUserId, StringComparison.Ordinal) &&
            !await IsActiveMemberAsync(request.AssignedToUserId, cancellationToken).ConfigureAwait(false))
        {
            return OrderResult.Fail(OrderError.AssigneeInvalid);
        }

        try
        {
            var previousAssignee = entity.AssignedToUserId;
            // Only what the edit needs: profiles for new lines (by named id or garment), paid only when lines change.
            IReadOnlyList<MeasurementProfile> profiles = [];
            decimal paid = 0;
            if (request.Lines is { } reqLines)
            {
                var (ids, garments) = OrderEditor.ProfileNeeds(entity, reqLines);
                if (ids.Count + garments.Count > 0)
                {
                    profiles = await _db.MeasurementProfiles.AsNoTracking()
                        .Where(m => m.CustomerId == entity.CustomerId && (ids.Contains(m.Id) || garments.Contains(m.GarmentTemplate)))
                        .ToListAsync(cancellationToken).ConfigureAwait(false);
                }

                paid = await _db.Payments.AsNoTracking()
                    .Where(p => p.OrderId == id && !p.IsVoided)
                    .SumAsync(p => (decimal?)p.Amount, cancellationToken).ConfigureAwait(false) ?? 0m;
            }

            var (error, detail) = OrderEditor.Apply(entity, request, profiles, paid, _clock.UtcNow);
            if (error != OrderError.None)
            {
                return OrderResult.Fail(error, detail);
            }

            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var updated = await GetByIdAsync(entity.Id, cancellationToken).ConfigureAwait(false);
            await NotifyAssignmentAfterSaveAsync(
                entity.BusinessId, entity.Id, entity.DisplayRef, updated?.CustomerName ?? "a customer", entity.DueDate,
                previousAssignee, entity.AssignedToUserId, cancellationToken).ConfigureAwait(false);
            return OrderResult.Ok(updated!);
        }
        catch (ArgumentException ex)
        {
            return OrderResult.Fail(OrderLineFactory.FromException(ex), ex.Message);
        }
    }

    /// <summary>
    /// Queue immediately when not in a DB transaction; otherwise buffer until commit
    /// (sync push can roll back after SaveChanges).
    /// </summary>
    private async Task NotifyAssignmentAfterSaveAsync(
        string businessId,
        string orderId,
        string displayRef,
        string customerName,
        DateOnly? dueDate,
        string? previousAssigneeUserId,
        string? assigneeUserId,
        CancellationToken cancellationToken)
    {
        if (_db.HasActiveTransaction)
        {
            _assignmentEmails.Enqueue(
                businessId, orderId, displayRef, customerName, dueDate, previousAssigneeUserId, assigneeUserId);
            return;
        }

        await _planEmails.NotifyAssignmentAsync(
            businessId, orderId, displayRef, customerName, dueDate, previousAssigneeUserId, assigneeUserId,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<OrderResult> UpdateStatusAsync(
        string id,
        UpdateOrderStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        // Row lock first: without it two PATCHes carrying the same baseModifiedUtc (a double submit, or web + another
        // device) both passed the stale check and the later silently overwrote the earlier.
        if (_db.HasActiveTransaction)
        {
            return await UpdateStatusLockedAsync(id, request, cancellationToken).ConfigureAwait(false);
        }

        return await _db.InTransactionAsync(async ct =>
        {
            var r = await UpdateStatusLockedAsync(id, request, ct).ConfigureAwait(false);
            return (r, r.Error == OrderError.None);
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OrderResult> UpdateStatusLockedAsync(string id, UpdateOrderStatusRequest request, CancellationToken cancellationToken)
    {
        await _db.LockOrderAsync(id, cancellationToken).ConfigureAwait(false);
        var entity = await _db.Orders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (entity is null)
        {
            return OrderResult.Fail(OrderError.NotFound);
        }

        if (!OrderEditor.CanChangeStatus(_currentUser.Role, _currentUser.UserId, entity.AssignedToUserId) &&
            !string.Equals(entity.Status, request.Status, StringComparison.Ordinal))
        {
            return OrderResult.Fail(OrderError.NotAssigned);
        }

        if (StaleUpdate.IsStale(request.BaseModifiedUtc, entity.DateModifiedUtc))
        {
            return OrderResult.Fail(OrderError.Stale);
        }

        try
        {
            entity.SetStatus(request.Status, _clock.UtcNow);
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return OrderResult.Ok(await GetByIdAsync(entity.Id, cancellationToken).ConfigureAwait(false));
        }
        catch (ArgumentException ex)
        {
            return OrderResult.Fail(OrderLineFactory.FromException(ex), ex.Message);
        }
    }

    public Task<OrderError> DeleteAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        // Locked against a payment being recorded at the same moment (else the FK would fail with a 500).
        return _db.HasActiveTransaction
            ? DeleteLockedAsync(id, cancellationToken)
            : _db.InTransactionAsync(async ct =>
            {
                var error = await DeleteLockedAsync(id, ct).ConfigureAwait(false);
                return (error, error == OrderError.None);
            }, cancellationToken);
    }

    private async Task<OrderError> DeleteLockedAsync(string id, CancellationToken cancellationToken)
    {
        await _db.LockOrderAsync(id, cancellationToken).ConfigureAwait(false);
        var entity = await _db.Orders
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (entity is null)
        {
            return OrderError.NotFound;
        }

        if (await _db.Payments.AsNoTracking().AnyAsync(p => p.OrderId == id, cancellationToken).ConfigureAwait(false))
        {
            return OrderError.HasPayments; // money records are never deleted with their order
        }

        if (await _db.Expenses.AsNoTracking().AnyAsync(e => e.OrderId == id, cancellationToken).ConfigureAwait(false))
        {
            return OrderError.HasExpenses; // nor are expenses (voided ones still keep the link, like payments)
        }

        _db.Orders.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return OrderError.None;
    }

    /// <summary>Null/blank assignee is allowed; otherwise must be an active member of this business.</summary>
    private async Task<bool> IsActiveMemberAsync(string? userId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return true;
        }

        var trimmed = userId.Trim();
        return await _db.StaffMemberships.AsNoTracking()
            .AnyAsync(m => m.UserId == trimmed && m.IsActive, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task EnsureUniqueDisplayRefAsync(Order entity, CancellationToken cancellationToken)
    {
        for (var i = 0; i < 5; i++)
        {
            var taken = await _db.Orders.AsNoTracking()
                .AnyAsync(o => o.DisplayRef == entity.DisplayRef, cancellationToken)
                .ConfigureAwait(false);
            if (!taken)
            {
                return;
            }

            entity.ReassignDisplayRef(Order.NewRandomDisplayRef());
        }
    }

    private static OrderDetailDto MapDetail(
        Order order,
        string customerName,
        string customerPhone,
        IReadOnlyList<OrderLine> lines,
        DateOnly today) =>
        new(
            order.Id,
            order.BusinessId,
            order.DisplayRef,
            order.CustomerId,
            customerName,
            customerPhone,
            order.Status,
            order.DueDate,
            order.FittingDate,
            order.AssignedToUserId,
            order.TotalAmount,
            order.Notes,
            order.CreatedAtUtc,
            order.DateModifiedUtc,
            OrderStatus.IsOverdue(order.Status, order.DueDate, today),
            lines.Select(l => new OrderLineDto(
                l.Id,
                l.GarmentTemplate,
                l.Quantity,
                l.UnitPrice,
                l.LineTotal,
                l.MeasurementProfileId,
                l.Unit,
                MeasurementFieldsSerializer.Deserialize(l.MeasurementFieldsJson),
                l.Notes,
                l.SortOrder,
                l.MeasurementTakenAtUtc)).ToList());

    private string EnsureBusiness()
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        return _currentUser.BusinessId;
    }
}
