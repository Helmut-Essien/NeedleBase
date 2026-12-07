using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Receipts;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Domain.Exceptions;

namespace NeedleBase.Application.Payments;

/// <summary>Payments use-cases (tenant-filtered DbSets: another business's ids read as not found).</summary>
public sealed class PaymentService : IPaymentService
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IPlanAccess _plan;

    public PaymentService(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, IPlanAccess plan)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _plan = plan;
    }

    public async Task<RecordResult<OrderPaymentsDto>> GetForOrderAsync(string orderId, CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.PaymentForbidden); // payments are hidden from tailors
        }

        var order = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(o => new { o.Id, o.Status, o.TotalAmount })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return RecordResult.Fail(RecordError.OrderNotFound);
        }

        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.OrderId == orderId)
            .OrderByDescending(p => p.RecordedAtUtc).ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var dtos = payments.Select(ToDto).ToList();
        return new OrderPaymentsDto(order.Id, order.Status, order.TotalAmount,
            PaymentRules.Paid(dtos.Select(p => (p.Amount, p.IsVoided))), dtos);
    }

    public async Task<RecordResult<PaginatedResponse<PaymentListItemDto>>> ListAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.PaymentForbidden);
        }

        (page, pageSize) = PaginatedResponse<PaymentListItemDto>.Normalize(page, pageSize);
        var query =
            from p in _db.Payments.AsNoTracking()
            join o in _db.Orders.AsNoTracking() on p.OrderId equals o.Id
            join c in _db.Customers.AsNoTracking() on p.CustomerId equals c.Id
            select new { Payment = p, o.DisplayRef, CustomerName = c.Name };

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await query
            .OrderByDescending(x => x.Payment.RecordedAtUtc).ThenByDescending(x => x.Payment.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var data = rows.Select(x => new PaymentListItemDto(
            x.Payment.Id, x.Payment.OrderId, x.DisplayRef, x.Payment.CustomerId, x.CustomerName,
            x.Payment.Amount, x.Payment.Method, x.Payment.RecordedAtUtc, x.Payment.IsVoided, x.Payment.DateModifiedUtc)).ToList();
        return PaginatedResponse<PaymentListItemDto>.Create(data, total, page, pageSize);
    }

    public async Task<RecordResult<PaymentDto>> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.PaymentForbidden);
        }

        var entity = await _db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);
        return entity is null ? RecordResult.Fail(RecordError.PaymentNotFound) : ToDto(entity);
    }

    public Task<RecordResult<PaymentDto>> RecordAsync(
        string orderId, RecordPaymentRequest request, CancellationToken cancellationToken = default)
    {
        // Sync push already runs each op in a transaction; REST gets its own so the locks hold to commit.
        return _db.HasActiveTransaction
            ? RecordLockedAsync(orderId, request, cancellationToken)
            : _db.InTransactionAsync(async ct =>
            {
                var result = await RecordLockedAsync(orderId, request, ct).ConfigureAwait(false);
                return (result, result.IsSuccess);
            }, cancellationToken);
    }

    private async Task<RecordResult<PaymentDto>> RecordLockedAsync(
        string orderId, RecordPaymentRequest request, CancellationToken cancellationToken)
    {
        var businessId = EnsureBusiness();
        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.PaymentForbidden);
        }

        var id = string.IsNullOrWhiteSpace(request.Id) ? IdGenerator.NewId() : request.Id.Trim();

        // Two devices / REST racing sync / an order delete: lock first, then read, so the balance check, the order's
        // existence and the insert all see the same committed state (serialised per order and per payment id).
        await _db.LockForPaymentAsync(orderId, id, cancellationToken).ConfigureAwait(false);
        var order = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(o => new { o.Id, o.CustomerId, o.Status, o.TotalAmount })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return RecordResult.Fail(RecordError.OrderNotFound);
        }

        var method = request.Method?.Trim() ?? string.Empty;
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();


        // Ids are global (another business's row is invisible through the tenant filter but still owns the key).
        var existing = await _db.Payments.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            var same = existing.BusinessId == businessId && existing.OrderId == orderId &&
                       existing.Amount == request.Amount && existing.Method == method && existing.Note == note;
            return same ? ToDto(existing) : RecordResult.Fail(RecordError.PaymentConflict);
        }

        var paid = await _db.Payments.AsNoTracking()
            .Where(p => p.OrderId == orderId && !p.IsVoided)
            .SumAsync(p => (decimal?)p.Amount, cancellationToken).ConfigureAwait(false) ?? 0m;
        var (error, detail) = PaymentRules.CheckEntry(order.Status, order.TotalAmount, paid, request.Amount, method, request.Lenient);
        if (error != RecordError.None)
        {
            return RecordResult.Fail(error, detail);
        }

        var now = Sync.SyncTime.Normalize(_clock.UtcNow); // µs, as stored: responses match later reads
        var recordedAt = Sync.SyncTime.Normalize(request.RecordedAtUtc ?? now);
        if (recordedAt > now + PaymentRules.FutureTolerance || recordedAt < PaymentRules.EarliestDate)
        {
            // A phone with a wrong clock still recorded real money: keep it, dated when it reached the server.
            if (!request.Lenient)
            {
                return RecordResult.Fail(RecordError.PaymentInvalid, "The payment date can't be in the future.");
            }

            recordedAt = now;
        }

        Payment entity;
        try
        {
            entity = Payment.Create(id, businessId, order.Id, order.CustomerId, request.Amount, method, note, recordedAt, now);
        }
        catch (DomainRuleException ex)
        {
            return RecordResult.Fail(RecordError.PaymentInvalid, ex.Message);
        }
        catch (ArgumentException)
        {
            return RecordResult.Fail(RecordError.PaymentInvalid);
        }

        // The id lock above makes a duplicate-key insert unreachable; anything else is a real fault.
        _db.Payments.Add(entity);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ToDto(entity);
    }

    public Task<RecordResult<PaymentDto>> VoidAsync(string id, VoidPaymentRequest request, CancellationToken cancellationToken = default)
    {
        EnsureBusiness();
        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return Task.FromResult<RecordResult<PaymentDto>>(RecordResult.Fail(RecordError.PaymentForbidden));
        }

        // Two voids at once (REST + sync): serialised, so the first reason really wins.
        return _db.HasActiveTransaction
            ? VoidLockedAsync(id, request, cancellationToken)
            : _db.InTransactionAsync(async ct =>
            {
                var result = await VoidLockedAsync(id, request, ct).ConfigureAwait(false);
                return (result, result.IsSuccess);
            }, cancellationToken);
    }

    private async Task<RecordResult<PaymentDto>> VoidLockedAsync(string id, VoidPaymentRequest request, CancellationToken cancellationToken)
    {
        var orderId = await _db.Payments.AsNoTracking().Where(p => p.Id == id).Select(p => p.OrderId)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (orderId is null)
        {
            return RecordResult.Fail(RecordError.PaymentNotFound);
        }

        await _db.LockForPaymentAsync(orderId, id, cancellationToken).ConfigureAwait(false);
        var entity = await _db.Payments.FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);
        if (entity is null)
        {
            return RecordResult.Fail(RecordError.PaymentNotFound);
        }

        if (entity.IsVoided)
        {
            return ToDto(entity); // idempotent; the first reason/time win
        }

        if (request.BaseModifiedUtc is { } baseModified && !SyncTimeEquals(baseModified, entity.DateModifiedUtc))
        {
            return RecordResult.Fail(RecordError.Stale);
        }

        try
        {
            entity.Void(request.Reason, Sync.SyncTime.Normalize(_clock.UtcNow));
        }
        catch (ArgumentException ex)
        {
            return RecordResult.Fail(RecordError.PaymentInvalid, ex.Message);
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(entity);
    }

    /// <summary>
    /// The WC4 receipt endpoint: same model the phone share and the receipt email use (<c>ReceiptPdf</c>, A5).
    /// Money role first (tailors never see payments), then the payment, then the plan gate.
    /// </summary>
    public async Task<RecordResult<PaymentReceiptFileDto>> ReceiptPdfAsync(string paymentId, CancellationToken cancellationToken = default)
    {
        var businessId = EnsureBusiness();
        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return RecordResult.Fail(RecordError.PaymentForbidden);
        }

        var payment = await _db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            return RecordResult.Fail(RecordError.PaymentNotFound); // another shop's id reads as not found (tenant filter)
        }

        var entitlements = await _plan.GetEntitlementsAsync(businessId, cancellationToken).ConfigureAwait(false);
        if (entitlements?.PdfReceipts != true)
        {
            return RecordResult.Fail(RecordError.PdfReceiptsNotAllowed);
        }

        var order = await _db.Orders.AsNoTracking().Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == payment.OrderId, cancellationToken).ConfigureAwait(false);
        var customer = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == payment.CustomerId, cancellationToken).ConfigureAwait(false);
        var business = await _db.Businesses.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == businessId, cancellationToken).ConfigureAwait(false);
        if (order is null || customer is null || business is null)
        {
            return RecordResult.Fail(RecordError.PaymentNotFound);
        }

        var paid = PaymentRules.Paid((await _db.Payments.AsNoTracking()
            .Where(p => p.OrderId == order.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Select(p => (p.Amount, p.IsVoided)));
        var cancelled = order.Status == OrderStatus.Cancelled;
        var model = new PaymentReceiptShareModel(
            business.Name,
            PaymentReceiptShare.PhoneForReceipt(business.Phone, isFree: false, entitlements.ShopPhoneOnReceipts),
            customer.Name,
            order.DisplayRef,
            Money.Date(payment.RecordedAtUtc),
            Money.Format(payment.Amount),
            PaymentMethod.DisplayName(payment.Method),
            payment.IsVoided,
            Money.Format(order.TotalAmount),
            Money.Format(paid),
            PaymentReceiptShare.BalanceLine(order.TotalAmount, paid, cancelled),
            IsPending: false,
            order.Lines.OrderBy(l => l.Id).Select(l => PaymentReceiptLine.From(l.GarmentTemplate, l.Quantity, l.UnitPrice)).ToList(),
            cancelled);
        return new PaymentReceiptFileDto(PaymentReceiptShare.ToPdf(model), $"receipt-{order.DisplayRef}.pdf");
    }

    public static PaymentDto ToDto(Payment p) => new(
        p.Id, p.OrderId, p.CustomerId, p.Amount, p.Method, p.Note, p.RecordedAtUtc,
        p.IsVoided, p.VoidedAtUtc, p.VoidReason, p.CreatedAtUtc, p.DateModifiedUtc);

    private static bool SyncTimeEquals(DateTimeOffset a, DateTimeOffset b) => Sync.SyncTime.SameInstant(a, b);

    private string EnsureBusiness()
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        return _currentUser.BusinessId;
    }
}
