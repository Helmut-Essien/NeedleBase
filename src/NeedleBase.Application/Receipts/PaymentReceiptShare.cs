using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Receipts;

/// <summary>One garment line on a receipt: "1 × Slit &amp; kaba, GH₵ 450.00 each, GH₵ 450.00".</summary>
public sealed record PaymentReceiptLine(string Garment, int Quantity, string UnitPriceText, string LineTotalText)
{
    public static PaymentReceiptLine From(string garmentTemplate, int quantity, decimal unitPrice) => new(
        GarmentTemplate.DisplayName(garmentTemplate),
        quantity,
        Money.Format(unitPrice),
        Money.Format(unitPrice * quantity));

    /// <summary>Short line for text and email: "1× Slit &amp; kaba — GH₵ 450.00".</summary>
    public string ShortText => $"{Quantity}× {Garment} — {LineTotalText}";
}

/// <summary>
/// Plain-language payment receipt content shared by text share, the on-device PDF and the customer receipt email.
/// Matches the mobile receipt preview (shop header, this payment, order totals).
/// The internal payment note and any void reason never appear here.
/// </summary>
public sealed record PaymentReceiptShareModel(
    string BusinessName,
    string? BusinessPhone,
    string CustomerName,
    string OrderDisplayRef,
    string DateText,
    string AmountText,
    string MethodText,
    bool IsVoided,
    string OrderTotalText,
    string PaidSoFarText,
    string BalanceLine,
    // Screen-only: the phone shows a "Recorded on this device" badge for staff. Never printed in the
    // shared text, the PDF or an email, so a customer never sees sync state.
    bool IsPending,
    IReadOnlyList<PaymentReceiptLine>? Garments = null,
    bool IsOrderCancelled = false);

public static class PaymentReceiptShare
{
    /// <summary>The text receipt stays short for WhatsApp: at most this many garment lines, then "+ N more".</summary>
    public const int TextGarmentLimit = 5;

    public const string VoidedLine = "This payment was voided. It no longer counts towards the order.";
    public const string CancelledLine = "This order was cancelled.";

    /// <summary>
    /// One balance wording for the phone, the PDF and emails: "Balance: GH₵ 500.00", "Paid in full",
    /// "GH₵ 50.00 overpaid", or for a cancelled order "Order cancelled · GH₵ 300.00 recorded".
    /// </summary>
    public static string BalanceLine(decimal total, decimal paid, bool orderCancelled = false)
    {
        if (orderCancelled)
        {
            return paid > 0 ? $"Order cancelled · {Money.Format(paid)} recorded" : "Order cancelled";
        }

        var balance = total - paid;
        return balance > 0
            ? $"Balance: {Money.Format(balance)}"
            : balance == 0 ? "Paid in full" : $"{Money.Format(-balance)} overpaid";
    }

    /// <summary>
    /// Shop phone on receipts follows the plan setting (<c>ShopPhoneOnReceipts</c>). Free (phone only) never shows it;
    /// a paid shop whose plan isn't known on this phone yet keeps showing it (every paid plan includes it).
    /// </summary>
    public static string? PhoneForReceipt(string? businessPhone, bool isFree, bool? planAllowsShopPhone)
    {
        if (string.IsNullOrWhiteSpace(businessPhone) || isFree || planAllowsShopPhone == false)
        {
            return null;
        }

        return NeedleBase.Application.Common.CustomerSearchKeys.FormatPhone(businessPhone);
    }

    /// <summary>Garment lines for text and email: up to <paramref name="limit"/>, then "+ N more garments".</summary>
    public static IReadOnlyList<string> GarmentShortLines(IReadOnlyList<PaymentReceiptLine>? garments, int limit)
    {
        if (garments is null || garments.Count == 0)
        {
            return [];
        }

        var lines = garments.Take(limit).Select(g => g.ShortText).ToList();
        var more = garments.Count - lines.Count;
        if (more > 0)
        {
            lines.Add(more == 1 ? "+ 1 more garment" : $"+ {more} more garments");
        }

        return lines;
    }

    /// <summary>Lines for SMS/WhatsApp text share (same fields as the PDF body).</summary>
    public static IReadOnlyList<string> Lines(PaymentReceiptShareModel m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var lines = new List<string> { m.BusinessName.Trim() };
        if (!string.IsNullOrWhiteSpace(m.BusinessPhone))
        {
            lines.Add(NeedleBase.Application.Common.CustomerSearchKeys.FormatPhone(m.BusinessPhone)); // "+233 24 555 0123", same as lists
        }

        lines.Add("Payment receipt");
        lines.Add(string.Empty);
        lines.Add($"Customer: {m.CustomerName}");
        lines.Add($"Order #{m.OrderDisplayRef}");
        lines.Add($"Date: {m.DateText}");
        lines.Add($"Amount: {m.AmountText}");
        lines.Add($"Method: {m.MethodText}");
        if (m.IsVoided)
        {
            lines.Add(VoidedLine);
        }
        else if (m.IsOrderCancelled)
        {
            lines.Add(CancelledLine);
        }

        var garments = GarmentShortLines(m.Garments, TextGarmentLimit);
        if (garments.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Garments:");
            lines.AddRange(garments);
        }

        lines.Add(string.Empty);
        lines.Add($"Order total: {m.OrderTotalText}");
        lines.Add($"Paid so far: {m.PaidSoFarText}");
        lines.Add(m.BalanceLine);

        return lines;
    }

    public static string ToShareText(PaymentReceiptShareModel m) => string.Join('\n', Lines(m));

    /// <summary>
    /// A5 PDF receipt with an embedded font (prints "GH₵"). Generated on demand — not stored in blob storage.
    /// Same design for the phone share and the customer receipt email attachment.
    /// </summary>
    public static byte[] ToPdf(PaymentReceiptShareModel m) => ReceiptPdf.Build(m);
}
