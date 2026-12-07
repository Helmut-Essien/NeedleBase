using System.Globalization;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Common;

namespace NeedleBase.Application.Owed;

/// <summary>
/// Payment-reminder drafts for Who owes me (web-owes OW3). Drafts only: WhatsApp opens wa.me and email opens the
/// owner's own mail app — NeedleBase itself sends nothing, so no customer email opt-in is needed. The automatic
/// emails NeedleBase sends (status, receipt, correction) still need the opt-in, unchanged.
/// </summary>
public static class OwedReminder
{
    public const string WhatsAppChannel = "whatsapp";
    public const string EmailChannel = "email";

    /// <summary>One owing order as the reminder text needs it (ref, optional due date).</summary>
    public sealed record Order(string DisplayRef, DateOnly? DueDate);

    public static string? NormalizeChannel(string? channel) => channel?.Trim().ToLowerInvariant() switch
    {
        WhatsAppChannel => WhatsAppChannel,
        EmailChannel => EmailChannel,
        _ => null
    };

    public static bool IsValidChannel(string? channel) => NormalizeChannel(channel) is not null;

    /// <summary>
    /// The friendly reminder text (editable in WhatsApp/mail before sending). One order names it and its due date;
    /// several name the count and the refs we know (an ellipsis when the list was capped).
    /// </summary>
    public static string Text(string? customerName, string? shopName, decimal totalOwed, int orderCount, IReadOnlyList<Order> orders)
    {
        var first = PersonName.FirstName(customerName);
        var hello = first is null ? "Hello" : $"Hello {first}";
        var shop = string.IsNullOrWhiteSpace(shopName) ? "your tailor" : shopName.Trim();
        var money = Money.Format(totalOwed);
        string body;
        if (orderCount <= 1 && orders.Count > 0)
        {
            var order = orders[0];
            var due = order.DueDate is { } d
                ? $", due {d.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GH"))}"
                : string.Empty;
            body = $"{hello}, this is {shop}. A friendly reminder that {money} is still to be paid for order #{order.DisplayRef}{due}. You can pay by cash or MoMo when you come in. Thank you.";
        }
        else if (orders.Count > 0)
        {
            var refs = string.Join(", ", orders.Select(o => $"#{o.DisplayRef}"));
            var more = orderCount > orders.Count ? "…" : string.Empty;
            body = $"{hello}, this is {shop}. A friendly reminder that {money} is still to be paid for {orderCount} orders ({refs}{more}). You can pay by cash or MoMo when you come in. Thank you.";
        }
        else
        {
            body = $"{hello}, this is {shop}. A friendly reminder that {money} is still to be paid. You can pay by cash or MoMo when you come in. Thank you.";
        }

        return TextCut.Max(body, NeedleBase.Application.WhatsApp.WhatsAppLinks.MaxText);
    }

    public static string EmailSubject(string? shopName, int orderCount, string? firstDisplayRef)
    {
        var shop = string.IsNullOrWhiteSpace(shopName) ? "NeedleBase" : shopName.Trim();
        return orderCount <= 1 && !string.IsNullOrWhiteSpace(firstDisplayRef)
            ? $"{shop}: payment reminder for order #{firstDisplayRef.Trim()}"
            : $"{shop}: payment reminder for {Math.Max(orderCount, 0)} orders";
    }

    /// <summary>The email body is the reminder text plus the already-paid line.</summary>
    public static string EmailBody(string reminderText) =>
        $"{reminderText} If you have already paid, please ignore this message.";

    /// <summary>mailto: draft in the owner's own mail app; NeedleBase sends nothing.</summary>
    public static string EmailUrl(string email, string subject, string body) =>
        $"mailto:{email.Trim()}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";

    /// <summary>What the Copy button puts on the clipboard (subject + body, for pasting into webmail).</summary>
    public static string CopyText(string subject, string body) => $"Subject: {subject}\n\n{body}";

    /// <summary>"Not reminded yet" / "Reminded today" / "Reminded N day(s) ago" (Accra calendar days).</summary>
    public static string RemindedLabel(DateTimeOffset? lastReminderAt, DateOnly today)
    {
        if (lastReminderAt is not { } at)
        {
            return "Not reminded yet";
        }

        var days = today.DayNumber - BusinessTime.Today(at).DayNumber;
        return days switch
        {
            <= 0 => "Reminded today",
            1 => "Reminded 1 day ago",
            _ => $"Reminded {days} days ago"
        };
    }
}
