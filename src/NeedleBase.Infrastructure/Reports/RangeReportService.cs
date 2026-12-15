using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Reports;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Infrastructure.Reports;

/// <summary>
/// Any-period report, its PDF and the accountant pack (web-reports R2 and R5). Same plan and role gate as the
/// monthly report. Two indexed reads (orders up to the end date, payments up to the end date) plus the expenses
/// and garment lines in the window. The maths is <see cref="RangeReportCalculator"/>.
/// </summary>
public sealed class RangeReportService
{
    private readonly ApplicationDbContext _db;
    private readonly IClock _clock;

    public RangeReportService(ApplicationDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<(RangeReportDto? Report, string? ErrorCode)> GetAsync(
        string businessId, string? role, string? fromText, string? toText, CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync(businessId, role, fromText, toText, withPackRows: false, cancellationToken).ConfigureAwait(false);
        return (loaded.Report, loaded.Error);
    }

    public async Task<(byte[]? Bytes, string? FileName, string? ErrorCode)> PdfAsync(
        string businessId, string? role, string? fromText, string? toText, CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync(businessId, role, fromText, toText, withPackRows: false, cancellationToken).ConfigureAwait(false);
        if (loaded.Report is null)
        {
            return (null, null, loaded.Error);
        }

        var pdf = RangeReportPdf.Build(loaded.Report, loaded.ShopName, loaded.ShopPhone, BusinessTime.Today(_clock.UtcNow));
        return (pdf.Bytes, pdf.FileName, null);
    }

    public async Task<(byte[]? Bytes, string? FileName, bool Truncated, string? ErrorCode)> PackAsync(
        string businessId, string? role, string? fromText, string? toText, CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync(businessId, role, fromText, toText, withPackRows: true, cancellationToken).ConfigureAwait(false);
        if (loaded.Report is null)
        {
            return (null, null, false, loaded.Error);
        }

        var pack = await AccountantPack.BuildAsync(
            loaded.Report, loaded.ShopName, loaded.ShopPhone, BusinessTime.Today(_clock.UtcNow),
            loaded.Payments, loaded.Expenses, loaded.Orders, cancellationToken).ConfigureAwait(false);
        return (pack.Bytes, pack.FileName, pack.Truncated, null);
    }

    private async Task<Loaded> LoadAsync(
        string businessId, string? role, string? fromText, string? toText, bool withPackRows, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(businessId);
        if (!ReportRules.CanView(role))
        {
            return Loaded.Fail(ReportRules.ForbiddenCode);
        }

        var shop = await _db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => new { b.Name, b.Phone, b.LicenseKeyProtected, b.LicensePlan, b.LicenseIsTrial, b.LicenseIsComplimentary })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (shop is null)
        {
            return Loaded.Fail(MonthlyReportService.BusinessNotFoundCode);
        }

        var entitlements = PlanCatalog.Resolve(
            shop.LicenseKeyProtected, shop.LicensePlan, shop.LicenseIsTrial, shop.LicenseIsComplimentary).Entitlements;
        if (!entitlements.ProfitAndMonthlyReports)
        {
            return Loaded.Fail(ReportRules.NotAllowedCode);
        }

        var today = BusinessTime.Today(_clock.UtcNow);
        if (!ReportRules.TryResolveRange(fromText, toText, today, out var from, out var to))
        {
            return Loaded.Fail(ReportRules.RangeInvalidCode);
        }

        var endExclusive = BusinessTime.StartOfDayUtc(to.AddDays(1));
        var rangeStart = BusinessTime.StartOfDayUtc(from);
        var expenseFrom = ExpenseStart(from, to);

        var orderRows = await _db.Orders.AsNoTracking()
            .Where(o => o.BusinessId == businessId && o.CreatedAtUtc < endExclusive)
            .Select(o => new { o.Id, o.Status, o.TotalAmount, o.CreatedAtUtc, o.DisplayRef, o.CustomerId, o.CollectedAtUtc })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var paymentRows = await _db.Payments.AsNoTracking()
            .Where(p => p.BusinessId == businessId && p.RecordedAtUtc < endExclusive)
            .Select(p => new { p.Amount, p.Method, p.RecordedAtUtc, p.IsVoided, p.OrderId, p.CustomerId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var expenseRows = await _db.Expenses.AsNoTracking()
            .Where(e => e.BusinessId == businessId && e.SpentOn >= expenseFrom && e.SpentOn <= to)
            .Select(e => new { e.Amount, e.Category, e.SpentOn, e.IsVoided, e.Note, e.RecordedByUserId, e.OrderId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var lines = await (
            from line in _db.OrderLines.AsNoTracking()
            join order in _db.Orders.AsNoTracking() on line.OrderId equals order.Id
            where order.BusinessId == businessId && order.CreatedAtUtc >= rangeStart && order.CreatedAtUtc < endExclusive
            select new ReportLineRow(line.GarmentTemplate, line.Quantity, line.UnitPrice, order.CreatedAtUtc, order.Status))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var report = RangeReportCalculator.Build(
            from,
            to,
            orderRows.Select(o => new ReportOrderRow(o.Status, o.TotalAmount, o.CreatedAtUtc, 0m, o.Id, o.CollectedAtUtc)),
            paymentRows.Select(p => new ReportPaymentRow(p.Amount, p.Method, p.RecordedAtUtc, p.IsVoided, p.OrderId)),
            expenseRows.Select(e => new ReportExpenseRow(e.Amount, e.Category, e.SpentOn, e.IsVoided)),
            lines);

        var phone = entitlements.ShopPhoneOnReceipts && !string.IsNullOrWhiteSpace(shop.Phone) ? shop.Phone : null;
        if (!withPackRows)
        {
            return Loaded.Ok(report, shop.Name, phone, [], [], []);
        }

        var customerIds = orderRows.Select(o => o.CustomerId).Concat(paymentRows.Select(p => p.CustomerId)).Distinct().ToList();
        var customers = await _db.Customers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name })
            .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken).ConfigureAwait(false);
        var orderRef = orderRows.ToDictionary(o => o.Id, o => o.DisplayRef, StringComparer.Ordinal);
        var names = await _db.MemberNamesAsync(
            expenseRows.Select(e => e.RecordedByUserId).Where(id => !string.IsNullOrEmpty(id)).Cast<string>().Distinct().ToList(),
            cancellationToken).ConfigureAwait(false);

        string Customer(string id) => customers.TryGetValue(id, out var name) ? name : string.Empty;
        var payments = paymentRows
            .Where(p => In(BusinessTime.Today(p.RecordedAtUtc), from, to))
            .OrderBy(p => p.RecordedAtUtc).ThenBy(p => p.OrderId)
            .Select(p => new PackPaymentRow(
                BusinessTime.Today(p.RecordedAtUtc),
                orderRef.TryGetValue(p.OrderId, out var reference) ? reference : string.Empty,
                Customer(p.CustomerId),
                p.Method,
                p.Amount,
                p.IsVoided))
            .ToList();
        var paidUpToEnd = paymentRows
            .Where(p => !p.IsVoided && BusinessTime.Today(p.RecordedAtUtc) <= to)
            .GroupBy(p => p.OrderId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var orders = orderRows
            .Where(o => In(BusinessTime.Today(o.CreatedAtUtc), from, to))
            .OrderBy(o => o.CreatedAtUtc).ThenBy(o => o.Id)
            .Select(o => new PackOrderRow(
                o.DisplayRef,
                Customer(o.CustomerId),
                BusinessTime.Today(o.CreatedAtUtc),
                o.Status,
                o.TotalAmount,
                paidUpToEnd.TryGetValue(o.Id, out var paid) ? paid : 0m))
            .ToList();
        var expenses = expenseRows
            .Where(e => In(e.SpentOn, from, to))
            .OrderBy(e => e.SpentOn)
            .Select(e => new PackExpenseRow(
                e.SpentOn,
                e.Category,
                e.Amount,
                e.OrderId is not null && orderRef.TryGetValue(e.OrderId, out var reference) ? reference : null,
                e.Note,
                e.RecordedByUserId is not null && names.TryGetValue(e.RecordedByUserId, out var who) ? who : null,
                e.IsVoided))
            .ToList();
        return Loaded.Ok(report, shop.Name, phone, payments, expenses, orders);
    }

    private static DateOnly ExpenseStart(DateOnly from, DateOnly to)
    {
        var length = to.DayNumber - from.DayNumber + 1;
        try
        {
            return from.AddDays(-1).AddDays(-(length - 1));
        }
        catch (ArgumentOutOfRangeException)
        {
            return from;
        }
    }

    private static bool In(DateOnly day, DateOnly from, DateOnly to) => day >= from && day <= to;

    private sealed record Loaded(
        RangeReportDto? Report,
        string? Error,
        string ShopName,
        string? ShopPhone,
        IReadOnlyList<PackPaymentRow> Payments,
        IReadOnlyList<PackExpenseRow> Expenses,
        IReadOnlyList<PackOrderRow> Orders)
    {
        public static Loaded Fail(string error) => new(null, error, string.Empty, null, [], [], []);

        public static Loaded Ok(
            RangeReportDto report, string shopName, string? phone,
            IReadOnlyList<PackPaymentRow> payments, IReadOnlyList<PackExpenseRow> expenses, IReadOnlyList<PackOrderRow> orders) =>
            new(report, null, shopName, phone, payments, expenses, orders);
    }
}
