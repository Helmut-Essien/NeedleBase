using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Email;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Receipts;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Infrastructure.Email;

/// <summary>
/// Queues transactional customer emails in the same SaveChanges as the order/payment change (REST, web, sync).
/// Status notices, payment receipts and void corrections. Dedupe via <see cref="CustomerEmailSent"/>. Flush to <see cref="IEmailSender"/> after a successful commit.
/// </summary>
internal static class CustomerEmailOutbox
{
    private static readonly string[] DefaultStatuses = [OrderStatus.Ready, OrderStatus.Collected];

    public static async Task CollectAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        db.PendingCustomerEmails?.Clear();
        List<EmailMessage>? pending = null;

        var statusChanges = new List<(Order Order, string Status)>();
        foreach (var entry in db.ChangeTracker.Entries<Order>())
        {
            var status = entry.Entity.Status;
            var isChange = entry.State switch
            {
                EntityState.Added => status != OrderStatus.New,
                EntityState.Modified => entry.Property(o => o.Status).IsModified &&
                                        !string.Equals(entry.Property(o => o.Status).OriginalValue, status, StringComparison.Ordinal),
                _ => false
            };
            if (isChange)
            {
                statusChanges.Add((entry.Entity, status));
            }
        }

        var newPayments = db.ChangeTracker.Entries<Payment>()
            .Where(e => e.State == EntityState.Added && !e.Entity.IsVoided)
            .Select(e => e.Entity)
            .ToList();

        // A payment the shop has just voided (REST, web or sync all go through Payment.Void): false → true in this save.
        var voidedPayments = db.ChangeTracker.Entries<Payment>()
            .Where(e => e.State == EntityState.Modified && e.Entity.IsVoided &&
                        e.Property(p => p.IsVoided).IsModified && !e.Property(p => p.IsVoided).OriginalValue)
            .Select(e => e.Entity)
            .ToList();

        if (statusChanges.Count == 0 && newPayments.Count == 0 && voidedPayments.Count == 0)
        {
            return;
        }

        var businessIds = statusChanges.Select(c => c.Order.BusinessId)
            .Concat(newPayments.Select(p => p.BusinessId))
            .Concat(voidedPayments.Select(p => p.BusinessId))
            .Distinct()
            .ToList();
        var customerIds = statusChanges.Select(c => c.Order.CustomerId)
            .Concat(newPayments.Select(p => p.CustomerId))
            .Concat(voidedPayments.Select(p => p.CustomerId))
            .Distinct()
            .ToList();

        var consents = await db.CustomerEmailConsents.IgnoreQueryFilters().AsNoTracking()
            .Where(c => customerIds.Contains(c.CustomerId) && c.OptedIn)
            .Select(c => c.CustomerId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (consents.Count == 0)
        {
            return;
        }

        var customers = await db.Customers.IgnoreQueryFilters().AsNoTracking()
            .Where(c => customerIds.Contains(c.Id) && c.Email != null && c.Email != "")
            .Select(c => new { c.Id, c.Name, c.Email, c.BusinessId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var byCustomer = customers.Where(c => consents.Contains(c.Id)).ToDictionary(c => c.Id);
        if (byCustomer.Count == 0)
        {
            return;
        }

        var businesses = await db.Businesses.IgnoreQueryFilters().AsNoTracking()
            .Where(b => businessIds.Contains(b.Id))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var byBiz = businesses.ToDictionary(
            b => b.Id,
            b =>
            {
                var plan = PlanCatalog.Resolve(b).Entitlements;
                return new BizInfo(
                    b.Name,
                    b.Phone,
                    // Receipts show the shop phone only when the plan includes it (every paid plan does today).
                    plan.ShopPhoneOnReceipts ? b.Phone : null,
                    // PDF on email matches phone share: Workshop+ / unlimited only (Starter/trial → text body only).
                    plan.PdfReceipts);
            });

        var waSettings = await db.WhatsAppSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(s => businessIds.Contains(s.BusinessId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        var appBase = ResolveAppBase(db);

        if (statusChanges.Count > 0)
        {
            var orderIds = statusChanges.Select(c => c.Order.Id).Distinct().ToList();
            var already = await db.CustomerEmailSents.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.Kind == CustomerEmailSent.KindStatus && orderIds.Contains(s.RefId))
                .Select(s => new { s.RefId, s.StatusKey })
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            foreach (var (order, status) in statusChanges.DistinctBy(c => (c.Order.Id, c.Status)))
            {
                if (!byCustomer.TryGetValue(order.CustomerId, out var cust) || cust.Email is null)
                {
                    continue;
                }

                if (!ShouldEmailStatus(waSettings.FirstOrDefault(s => s.BusinessId == order.BusinessId), status))
                {
                    continue;
                }

                if (already.Any(a => a.RefId == order.Id && a.StatusKey == status))
                {
                    continue;
                }

                db.CustomerEmailSents.Add(CustomerEmailSent.ForStatus(IdGenerator.NewId(), order.BusinessId, order.Id, status, now));
                byBiz.TryGetValue(order.BusinessId, out var biz);
                var msg = EmailTemplates.CustomerOrderStatus(
                    cust.Email, cust.Name, biz?.Name ?? "your shop", biz?.Phone, order.DisplayRef,
                    OrderStatus.DisplayName(status), appBase);
                (pending ??= []).Add(msg);
            }
        }

        if (newPayments.Count > 0 || voidedPayments.Count > 0)
        {
            var paymentIds = newPayments.Select(p => p.Id).Concat(voidedPayments.Select(p => p.Id)).ToList();
            var sentForPayments = await db.CustomerEmailSents.IgnoreQueryFilters().AsNoTracking()
                .Where(s => (s.Kind == CustomerEmailSent.KindReceipt || s.Kind == CustomerEmailSent.KindReceiptVoid) &&
                            paymentIds.Contains(s.RefId))
                .Select(s => new { s.Kind, s.RefId })
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var receiptSent = sentForPayments.Where(s => s.Kind == CustomerEmailSent.KindReceipt).Select(s => s.RefId).ToHashSet();
            var voidSent = sentForPayments.Where(s => s.Kind == CustomerEmailSent.KindReceiptVoid).Select(s => s.RefId).ToHashSet();

            var orderIds = newPayments.Select(p => p.OrderId).Concat(voidedPayments.Select(p => p.OrderId)).Distinct().ToList();
            var orders = await db.Orders.IgnoreQueryFilters().AsNoTracking()
                .Where(o => orderIds.Contains(o.Id))
                .Select(o => new { o.Id, o.DisplayRef, o.TotalAmount, o.Status })
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var orderMap = orders.ToDictionary(o => o.Id);
            var lines = await db.OrderLines.IgnoreQueryFilters().AsNoTracking()
                .Where(l => orderIds.Contains(l.OrderId))
                .OrderBy(l => l.SortOrder)
                .Select(l => new { l.OrderId, l.GarmentTemplate, l.Quantity, l.UnitPrice })
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var garmentsByOrder = lines
                .GroupBy(l => l.OrderId)
                .ToDictionary(
                    g => g.Key,
                    g => (IReadOnlyList<PaymentReceiptLine>)g.Select(l => PaymentReceiptLine.From(l.GarmentTemplate, l.Quantity, l.UnitPrice)).ToList());

            // The database still holds the pre-save state: leave out payments voided in this save, add the ones being
            // added, so a multi-payment sync batch (or a void plus a new payment) shows the right paid-so-far everywhere.
            var voidedIds = voidedPayments.Select(p => p.Id).ToList();
            var paidInDb = await db.Payments.IgnoreQueryFilters().AsNoTracking()
                .Where(p => orderIds.Contains(p.OrderId) && !p.IsVoided && !voidedIds.Contains(p.Id))
                .GroupBy(p => p.OrderId)
                .Select(g => new { OrderId = g.Key, Sum = g.Sum(p => p.Amount) })
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var paidDbMap = paidInDb.ToDictionary(x => x.OrderId, x => x.Sum);
            var paidNewMap = newPayments
                .GroupBy(p => p.OrderId)
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));

            foreach (var pay in newPayments)
            {
                if (receiptSent.Contains(pay.Id) ||
                    !byCustomer.TryGetValue(pay.CustomerId, out var cust) || cust.Email is null ||
                    !orderMap.TryGetValue(pay.OrderId, out var ord))
                {
                    continue;
                }

                var paid = paidDbMap.GetValueOrDefault(pay.OrderId) + paidNewMap.GetValueOrDefault(pay.OrderId);
                var balanceLine = PaymentReceiptShare.BalanceLine(ord.TotalAmount, paid, ord.Status == OrderStatus.Cancelled);

                db.CustomerEmailSents.Add(CustomerEmailSent.ForReceipt(IdGenerator.NewId(), pay.BusinessId, pay.Id, now));
                byBiz.TryGetValue(pay.BusinessId, out var biz);
                var msg = EmailTemplates.CustomerPaymentReceipt(
                    cust.Email, cust.Name, biz?.Name ?? "your shop", biz?.ReceiptPhone, ord.DisplayRef,
                    Money.Date(pay.RecordedAtUtc), Money.Format(pay.Amount), PaymentMethod.DisplayName(pay.Method),
                    Money.Format(ord.TotalAmount), Money.Format(paid), balanceLine,
                    garmentsByOrder.GetValueOrDefault(pay.OrderId),
                    orderCancelled: ord.Status == OrderStatus.Cancelled,
                    attachPdf: biz?.CanPdfReceipts == true);
                (pending ??= []).Add(msg);
            }

            // Correction only for a payment whose receipt email was queued: the customer has nothing to correct otherwise.
            // Exactly once per payment (dedupe row + unique index; the void itself runs under the payment lock).
            foreach (var pay in voidedPayments.DistinctBy(p => p.Id))
            {
                if (!receiptSent.Contains(pay.Id) || voidSent.Contains(pay.Id) ||
                    !byCustomer.TryGetValue(pay.CustomerId, out var cust) || cust.Email is null ||
                    !orderMap.TryGetValue(pay.OrderId, out var ord))
                {
                    continue;
                }

                var paid = paidDbMap.GetValueOrDefault(pay.OrderId) + paidNewMap.GetValueOrDefault(pay.OrderId);
                var balanceLine = PaymentReceiptShare.BalanceLine(ord.TotalAmount, paid, ord.Status == OrderStatus.Cancelled);

                db.CustomerEmailSents.Add(CustomerEmailSent.ForReceiptVoid(IdGenerator.NewId(), pay.BusinessId, pay.Id, now));
                byBiz.TryGetValue(pay.BusinessId, out var biz);
                var msg = EmailTemplates.CustomerPaymentVoided(
                    cust.Email, cust.Name, biz?.Name ?? "your shop", biz?.ReceiptPhone, ord.DisplayRef,
                    Money.Date(pay.RecordedAtUtc), Money.Format(pay.Amount), PaymentMethod.DisplayName(pay.Method),
                    Money.Format(ord.TotalAmount), Money.Format(paid), balanceLine,
                    garmentsByOrder.GetValueOrDefault(pay.OrderId),
                    orderCancelled: ord.Status == OrderStatus.Cancelled,
                    attachPdf: biz?.CanPdfReceipts == true);
                (pending ??= []).Add(msg);
            }
        }

        db.PendingCustomerEmails = pending;
    }

    public static void Flush(ApplicationDbContext db, IEmailSender email)
    {
        var list = db.PendingCustomerEmails;
        db.PendingCustomerEmails = null;
        if (list is null || list.Count == 0 || !email.IsConfigured)
        {
            return;
        }

        foreach (var message in list)
        {
            email.TryQueue(message);
        }
    }

    private static bool ShouldEmailStatus(WhatsAppSettings? wa, string status)
    {
        if (wa is { Enabled: true })
        {
            return wa.Sends(status);
        }

        return DefaultStatuses.Contains(status, StringComparer.Ordinal);
    }

    private static string? ResolveAppBase(ApplicationDbContext db)
    {
        // Interceptor supplies AppBaseUrl via Ambient when available; templates tolerate null.
        return CustomerEmailAmbient.AppBaseUrl;
    }
}

internal sealed record BizInfo(string Name, string? Phone, string? ReceiptPhone, bool CanPdfReceipts);

/// <summary>Request-scoped ambient values for customer email templates (set by the interceptor).</summary>
internal static class CustomerEmailAmbient
{
    private static readonly AsyncLocal<string?> AppBase = new();
    public static string? AppBaseUrl
    {
        get => AppBase.Value;
        set => AppBase.Value = value;
    }
}
