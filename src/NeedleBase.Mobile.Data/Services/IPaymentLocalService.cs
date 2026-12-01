using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Receipts;

namespace NeedleBase.Mobile.Data.Services;

/// <summary>Payments on this device (Slice 5). Writes auto-queue for sync; amounts in cedi, en-GH display.</summary>
public interface IPaymentLocalService
{
    /// <summary>The order's money (null when the order isn't on this device).</summary>
    Task<LocalOrderPayments?> GetForOrderAsync(string businessId, string orderId, CancellationToken cancellationToken = default);

    /// <summary>Newest first, voided included (shown struck through).</summary>
    Task<IReadOnlyList<LocalPaymentListItem>> ListAsync(string businessId, int take = 100, CancellationToken cancellationToken = default);

    Task<LocalPaymentReceipt?> GetReceiptAsync(string businessId, string paymentId, CancellationToken cancellationToken = default);

    /// <summary>Entry rules = the server's (<see cref="NeedleBase.Application.Payments.PaymentRules"/>): no overpay, not on a cancelled order.</summary>
    Task<RecordResult<PaymentDto>> RecordAsync(string businessId, string orderId, RecordPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// This phone's user can't see payments any more (role is Tailor): delete synced payment copies that have no
    /// queued change, and ask for a full resync so a later promotion pulls them again. Returns how many were removed.
    /// </summary>
    Task<int> PurgeHiddenAsync(string businessId, CancellationToken cancellationToken = default);

    Task<RecordResult<PaymentDto>> VoidAsync(string businessId, string paymentId, string? reason, CancellationToken cancellationToken = default);
}

/// <summary>A payment plus whether it's still only on this device (queued for sync).</summary>
public sealed record LocalPayment(PaymentDto Payment, bool IsPending)
{
    public string Id => Payment.Id;
    public string AmountDisplay => Payment.AmountDisplay;

    /// <summary>"MoMo payment recorded" — never "paid via MoMo" (NeedleBase doesn't confirm with the provider).</summary>
    public string MethodLine => $"{Payment.Method} payment recorded · {Money.Date(Payment.RecordedAtUtc)}";

    /// <summary>Badge text, or null: "Recorded on this device" / "Voided on this device" until the server has it.</summary>
    public string? StatusBadge => LocalMoneyBadge.Text(Payment.IsVoided, IsPending);

    public bool HasStatusBadge => StatusBadge is not null;
    public bool IsVoided => Payment.IsVoided;
}

public sealed record LocalOrderPayments(OrderPaymentsDto Summary, IReadOnlyList<LocalPayment> Payments)
{
    public bool HasPayments => Payments.Count > 0;
    public bool HasPending => Payments.Any(p => p.IsPending);

    /// <summary>Owner/manager can add one: not cancelled and something is still owed.</summary>
    public bool CanRecord => Summary.OrderStatus != NeedleBase.Domain.Enums.OrderStatus.Cancelled && Summary.Balance > 0;
}

public sealed record LocalPaymentListItem(PaymentListItemDto Item, bool IsPending)
{
    public string Id => Item.Id;
    public string Title => $"{Item.AmountDisplay} · {Item.CustomerName}";
    public string Subtitle => $"Order #{Item.OrderDisplayRef} · {Item.Method} · {Item.RecordedDisplay}";
    public string? StatusBadge => LocalMoneyBadge.Text(Item.IsVoided, IsPending);
    public bool HasStatusBadge => StatusBadge is not null;
    public bool IsVoided => Item.IsVoided;
}

/// <summary>Everything a receipt shows: business header, customer, order totals, this payment.</summary>
public sealed record LocalPaymentReceipt(
    LocalPayment Payment,
    string OrderId,
    string OrderDisplayRef,
    string CustomerName,
    string CustomerPhone,
    OrderPaymentsDto Totals,
    IReadOnlyList<PaymentReceiptLine>? Garments = null)
{
    /// <summary>Share model (text + PDF). The internal payment note never leaves the phone.</summary>
    public PaymentReceiptShareModel ToShareModel(string businessName, string? businessPhone = null)
    {
        var p = Payment.Payment;
        return new PaymentReceiptShareModel(
            BusinessName: businessName,
            BusinessPhone: businessPhone,
            CustomerName: CustomerName,
            OrderDisplayRef: OrderDisplayRef,
            DateText: Money.Date(p.RecordedAtUtc),
            AmountText: p.AmountDisplay,
            MethodText: p.MethodDisplay,
            IsVoided: p.IsVoided,
            OrderTotalText: Money.Format(Totals.TotalAmount),
            PaidSoFarText: Money.Format(Totals.PaidAmount),
            BalanceLine: PaymentReceiptShare.BalanceLine(
                Totals.TotalAmount, Totals.PaidAmount, Totals.OrderStatus == NeedleBase.Domain.Enums.OrderStatus.Cancelled),
            IsPending: Payment.IsPending,
            Garments: Garments,
            IsOrderCancelled: Totals.OrderStatus == NeedleBase.Domain.Enums.OrderStatus.Cancelled);
    }

    /// <summary>Plain-text receipt for the share sheet (WhatsApp/SMS). Business name (and phone when set) are added by the app.</summary>
    public string ToShareText(string businessName, string? businessPhone = null) =>
        PaymentReceiptShare.ToShareText(ToShareModel(businessName, businessPhone));

    /// <summary>On-device PDF bytes for Workshop+ share. Same fields as <see cref="ToShareText"/>.</summary>
    public byte[] ToSharePdf(string businessName, string? businessPhone = null) =>
        PaymentReceiptShare.ToPdf(ToShareModel(businessName, businessPhone));
}

/// <summary>
/// One badge for a payment or expense row: a void that hasn't synced yet says so ("Voided on this device") instead of looking
/// settled, the same way a new payment says "Recorded on this device".
/// </summary>
public static class LocalMoneyBadge
{
    public const string Recorded = "Recorded on this device";
    public const string Voided = "Voided";
    public const string VoidedPending = "Voided on this device";

    public static string? Text(bool isVoided, bool isPending) =>
        isVoided ? (isPending ? VoidedPending : Voided) : isPending ? Recorded : null;
}
