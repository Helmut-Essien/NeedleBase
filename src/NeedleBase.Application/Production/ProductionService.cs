using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Payments;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Production;

public interface IProductionService
{
    Task<ProductionCall<ProductionCalendarDto>> CalendarAsync(DateOnly from, DateOnly to, string? who, CancellationToken cancellationToken = default);

    Task<ProductionCall<ProductionWorkloadDto>> WorkloadAsync(DateOnly from, int days, CancellationToken cancellationToken = default);

    Task<ProductionCall<JobSheetDto>> JobSheetAsync(string orderId, CancellationToken cancellationToken = default);

    Task<ProductionCall<ProductionPdf>> JobSheetsPdfAsync(IReadOnlyList<string>? orderIds, CancellationToken cancellationToken = default);

    Task<ProductionCall<ProductionPdf>> WeekJobSheetsPdfAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}

public sealed record ProductionPdf(byte[] Bytes, string FileName);

public sealed class ProductionCall<T> where T : class
{
    public T? Value { get; private init; }
    public string? Error { get; private init; }
    public string? Message { get; private init; }
    public bool Truncated { get; private init; }
    public bool IsSuccess => Error is null;

    public static ProductionCall<T> Ok(T value, bool truncated = false) => new() { Value = value, Truncated = truncated };

    public static ProductionCall<T> Fail(string error, string? message) => new() { Error = error, Message = message };
}

/// <summary>
/// Calendar, workload and job sheets (web-production P3–P5). Reads indexed orders and calls
/// <see cref="ProductionPlanner"/> for the days and counts. Job sheets are built only from
/// <see cref="JobSheetDto"/> (no phone, no money). GET-only, so a lapsed shop can still print.
/// </summary>
public sealed class ProductionService : IProductionService
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IPlanAccess _plans;

    public ProductionService(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, IPlanAccess plans)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _plans = plans;
    }

    public async Task<ProductionCall<ProductionCalendarDto>> CalendarAsync(
        DateOnly from, DateOnly to, string? who, CancellationToken cancellationToken = default)
    {
        if (await DenyOfficeAsync(cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        if (!ValidSpan(from, to))
        {
            return ProductionCall<ProductionCalendarDto>.Fail(OrderErrorMessages.Validation, ProductionRules.RangeInvalidMessage);
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        var todayInRange = today >= from && today <= to;
        var rows = await Open(who)
            .Where(o =>
                (o.DueDate != null && o.DueDate >= from && o.DueDate <= to)
                || (o.FittingDate != null && o.FittingDate >= from && o.FittingDate <= to)
                || (todayInRange && o.DueDate != null && o.DueDate < today))
            .Join(
                _db.Customers.AsNoTracking(),
                o => o.CustomerId,
                c => c.Id,
                (o, c) => new
                {
                    o.Id,
                    o.DisplayRef,
                    Name = c.Name,
                    o.Status,
                    o.DueDate,
                    o.FittingDate,
                    o.AssignedToUserId
                })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var names = await _db.MemberNamesAsync(
            rows.Select(r => r.AssignedToUserId).Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).Distinct(StringComparer.Ordinal).ToList(),
            cancellationToken).ConfigureAwait(false);
        var orders = rows.Select(r => new CalendarOrder(
            r.Id,
            r.DisplayRef,
            r.Name,
            r.Status,
            r.DueDate,
            r.FittingDate,
            r.AssignedToUserId is { Length: > 0 } id && names.TryGetValue(id, out var name) ? name : null)).ToList();
        return ProductionCall<ProductionCalendarDto>.Ok(ProductionPlanner.Calendar(from, to, today, orders));
    }

    public async Task<ProductionCall<ProductionWorkloadDto>> WorkloadAsync(
        DateOnly from, int days, CancellationToken cancellationToken = default)
    {
        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return ProductionCall<ProductionWorkloadDto>.Fail(ProductionRules.WorkloadForbiddenCode, ProductionRules.WorkloadForbiddenMessage);
        }

        if (await DenyOfficeAsync(cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return ProductionCall<ProductionWorkloadDto>.Fail(denied.Error!, denied.Message);
        }

        if (days < 1 || days > ProductionRules.MaxWorkloadDays)
        {
            return ProductionCall<ProductionWorkloadDto>.Fail(OrderErrorMessages.Validation, ProductionRules.WorkloadDaysMessage);
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        var end = from.AddDays(days - 1);
        var orderRows = await Open(who: null)
            .Where(o => o.DueDate != null && ((o.DueDate >= from && o.DueDate <= end) || o.DueDate < today))
            .Select(o => new { o.Id, o.AssignedToUserId, o.DueDate })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var pieces = await PiecesAsync(orderRows.Select(o => o.Id).ToList(), cancellationToken).ConfigureAwait(false);
        var orders = orderRows.Select(o => new WorkloadOrder(o.AssignedToUserId, o.DueDate, pieces.GetValueOrDefault(o.Id))).ToList();

        var active = await _db.StaffMemberships.AsNoTracking()
            .Where(m => m.IsActive)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var nameIds = active
            .Concat(orderRows.Select(o => o.AssignedToUserId).Where(id => !string.IsNullOrEmpty(id)).Select(id => id!))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var names = await _db.MemberNamesAsync(nameIds, cancellationToken).ConfigureAwait(false);
        var staff = active
            .Distinct(StringComparer.Ordinal)
            .Select(id => (id, names.TryGetValue(id, out var name) && name.Length > 0 ? name : "Team member"))
            .ToList();
        return ProductionCall<ProductionWorkloadDto>.Ok(ProductionPlanner.Workload(from, days, today, staff, orders, names));
    }

    public async Task<ProductionCall<JobSheetDto>> JobSheetAsync(string orderId, CancellationToken cancellationToken = default)
    {
        if (await DenyOfficeAsync(cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return ProductionCall<JobSheetDto>.Fail(denied.Error!, denied.Message);
        }

        var sheets = await LoadSheetsAsync([orderId], cancellationToken).ConfigureAwait(false);
        return sheets.Count == 0
            ? ProductionCall<JobSheetDto>.Fail(OrderErrorMessages.OrderNotFound, OrderErrorMessages.For(OrderErrorMessages.OrderNotFound))
            : ProductionCall<JobSheetDto>.Ok(sheets[0]);
    }

    public async Task<ProductionCall<ProductionPdf>> JobSheetsPdfAsync(
        IReadOnlyList<string>? orderIds, CancellationToken cancellationToken = default)
    {
        if (await DenyOfficeAsync(cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return ProductionCall<ProductionPdf>.Fail(denied.Error!, denied.Message);
        }

        var raw = orderIds ?? [];
        if (raw.Count == 0)
        {
            return ProductionCall<ProductionPdf>.Fail(OrderErrorMessages.Validation, ProductionRules.ChooseOrderMessage);
        }

        if (raw.Count > ProductionRules.MaxJobSheets)
        {
            return ProductionCall<ProductionPdf>.Fail(OrderErrorMessages.Validation, ProductionRules.TooManySheetsMessage);
        }

        var ids = DistinctIds(raw);
        if (ids.Count == 0)
        {
            return ProductionCall<ProductionPdf>.Fail(OrderErrorMessages.Validation, ProductionRules.ChooseOrderMessage);
        }

        var sheets = await LoadSheetsAsync(ids, cancellationToken).ConfigureAwait(false);
        if (sheets.Count == 0)
        {
            return ProductionCall<ProductionPdf>.Fail(OrderErrorMessages.OrderNotFound, OrderErrorMessages.For(OrderErrorMessages.OrderNotFound));
        }

        return await PdfAsync(sheets, truncated: false, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ProductionCall<ProductionPdf>> WeekJobSheetsPdfAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        if (await DenyOfficeAsync(cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return ProductionCall<ProductionPdf>.Fail(denied.Error!, denied.Message);
        }

        if (!ValidSpan(from, to))
        {
            return ProductionCall<ProductionPdf>.Fail(OrderErrorMessages.Validation, ProductionRules.RangeInvalidMessage);
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        var todayInRange = today >= from && today <= to;
        var ids = await Open(who: null)
            .Where(o =>
                (o.DueDate != null && o.DueDate >= from && o.DueDate <= to)
                || (o.FittingDate != null && o.FittingDate >= from && o.FittingDate <= to)
                || (todayInRange && o.DueDate != null && o.DueDate < today))
            .OrderBy(o => o.DueDate).ThenBy(o => o.Id)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (ids.Count == 0)
        {
            return ProductionCall<ProductionPdf>.Fail(OrderErrorMessages.OrderNotFound, ProductionRules.NoSheetsMessage);
        }

        var truncated = ids.Count > ProductionRules.MaxJobSheets;
        var sheets = await LoadSheetsAsync(ids.Take(ProductionRules.MaxJobSheets).ToList(), cancellationToken).ConfigureAwait(false);
        return await PdfAsync(sheets, truncated, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ProductionCall<ProductionPdf>> PdfAsync(
        IReadOnlyList<JobSheetDto> sheets, bool truncated, CancellationToken cancellationToken)
    {
        var shop = await ShopNameAsync(cancellationToken).ConfigureAwait(false);
        var today = BusinessTime.Today(_clock.UtcNow);
        var name = DocumentFiles.FileName(sheets.Count == 1 ? "job-sheet" : "job-sheets", today, "pdf");
        return ProductionCall<ProductionPdf>.Ok(new ProductionPdf(JobSheetPdf.Build(shop, sheets, truncated), name), truncated);
    }

    private async Task<IReadOnlyList<JobSheetDto>> LoadSheetsAsync(IReadOnlyList<string> orderIds, CancellationToken cancellationToken)
    {
        var ids = DistinctIds(orderIds);
        if (ids.Count == 0)
        {
            return [];
        }

        var me = _currentUser.UserId ?? string.Empty;
        var query = _db.Orders.AsNoTracking().Where(o => ids.Contains(o.Id));
        if (_currentUser.Role == BusinessRole.Tailor)
        {
            query = query.Where(o => o.AssignedToUserId == me);
        }

        var rows = await (
            from o in query
            join c in _db.Customers.AsNoTracking() on o.CustomerId equals c.Id
            select new { o.Id, o.DisplayRef, Customer = c.Name, o.DueDate, o.FittingDate, o.Notes })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var allowedIds = rows.Select(r => r.Id).ToList();
        if (allowedIds.Count == 0)
        {
            return [];
        }

        // Only lines for orders this caller may see. A Tailor's request can name other people's orders;
        // those ids never reach this query.
        var lineRows = await _db.OrderLines.AsNoTracking()
            .Where(l => allowedIds.Contains(l.OrderId))
            .OrderBy(l => l.SortOrder).ThenBy(l => l.Id)
            .Select(l => new { l.OrderId, l.GarmentTemplate, l.Quantity, l.Unit, l.Notes, l.MeasurementFieldsJson })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var linesByOrder = lineRows.GroupBy(l => l.OrderId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<JobSheetLineInput>)g.Select(l => new JobSheetLineInput(
                l.GarmentTemplate,
                l.Quantity,
                l.Unit,
                l.Notes,
                MeasurementFieldsSerializer.Deserialize(l.MeasurementFieldsJson))).ToList(), StringComparer.Ordinal);
        var byId = rows.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var sheets = new List<JobSheetDto>();
        foreach (var id in ids)
        {
            if (!byId.TryGetValue(id, out var row))
            {
                continue;
            }

            sheets.Add(JobSheetModel.Create(
                row.Id,
                row.DisplayRef,
                row.Customer,
                row.DueDate,
                row.FittingDate,
                row.Notes,
                linesByOrder.TryGetValue(id, out var lines) ? lines : []));
        }

        return sheets;
    }

    private IQueryable<Order> Open(string? who)
    {
        var query = _db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Collected && o.Status != OrderStatus.Cancelled);
        if (_currentUser.Role == BusinessRole.Tailor)
        {
            var me = _currentUser.UserId ?? string.Empty;
            return query.Where(o => o.AssignedToUserId == me);
        }

        var token = who?.Trim();
        if (string.IsNullOrEmpty(token) || token.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return query;
        }

        if (token.Equals("me", StringComparison.OrdinalIgnoreCase))
        {
            var me = _currentUser.UserId ?? string.Empty;
            return string.IsNullOrEmpty(me) ? query.Where(_ => false) : query.Where(o => o.AssignedToUserId == me);
        }

        if (token.Equals("unassigned", StringComparison.OrdinalIgnoreCase))
        {
            return query.Where(o => o.AssignedToUserId == null || o.AssignedToUserId == string.Empty);
        }

        return query.Where(o => o.AssignedToUserId == token);
    }

    private async Task<Dictionary<string, int>> PiecesAsync(IReadOnlyList<string> orderIds, CancellationToken cancellationToken)
    {
        if (orderIds.Count == 0)
        {
            return new Dictionary<string, int>(StringComparer.Ordinal);
        }

        var sums = await _db.OrderLines.AsNoTracking()
            .Where(l => orderIds.Contains(l.OrderId))
            .GroupBy(l => l.OrderId)
            .Select(g => new { g.Key, Qty = g.Sum(l => l.Quantity) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return sums.ToDictionary(x => x.Key, x => x.Qty, StringComparer.Ordinal);
    }

    private async Task<string> ShopNameAsync(CancellationToken cancellationToken)
    {
        var id = _currentUser.BusinessId ?? string.Empty;
        var name = await _db.Businesses.AsNoTracking()
            .Where(b => b.Id == id)
            .Select(b => b.Name)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(name) ? "Shop" : name.Trim();
    }

    private async Task<ProductionCall<ProductionCalendarDto>?> DenyOfficeAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        if (await _plans.HasOfficeToolsAsync(_currentUser.BusinessId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return ProductionCall<ProductionCalendarDto>.Fail(OfficeToolsRules.NotAllowedCode, OfficeToolsRules.NotAllowedMessage);
    }

    private static bool ValidSpan(DateOnly from, DateOnly to) =>
        to >= from && to.DayNumber - from.DayNumber + 1 <= ProductionRules.MaxSpanDays;

    private static List<string> DistinctIds(IReadOnlyList<string> raw)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ids = new List<string>();
        foreach (var value in raw)
        {
            var id = value?.Trim();
            if (string.IsNullOrEmpty(id) || id.Length > Domain.Common.FieldLimits.Id)
            {
                continue;
            }

            if (seen.Add(id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }
}
