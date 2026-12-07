using System.Globalization;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Owed;

/// <summary>
/// Builds a customer statement (web-owes OW4) from plain inputs so the maths is unit-testable without a database.
/// Rules: balance = order totals − non-voided payments (the same rule as everywhere else); a voided payment is
/// shown once, struck, and never counted; a cancelled order adds its total when taken and removes it when
/// cancelled (its <c>DateModifiedUtc</c> — cancelled orders can't be edited afterwards, so that is the cancel
/// time). The closing balance therefore always matches the customer's order balances at the end of the period.
/// Period bounds are Accra calendar days. Private payment notes and void reasons never reach a statement.
/// </summary>
public static class CustomerStatement
{
    public const string KindOrderTaken = "order";
    public const string KindPayment = "payment";
    public const string KindPaymentVoided = "paymentVoided";
    public const string KindOrderCancelled = "orderCancelled";

    public sealed record OrderInput(string OrderId, string DisplayRef, string Status, decimal TotalAmount, DateTimeOffset CreatedAtUtc, DateTimeOffset DateModifiedUtc);

    public sealed record PaymentInput(string PaymentId, string OrderId, decimal Amount, string Method, DateTimeOffset RecordedAtUtc, bool IsVoided);

    public sealed record Result(
        decimal OpeningBalance,
        IReadOnlyList<CustomerStatementLineDto> Lines,
        decimal ClosingBalance,
        IReadOnlyList<CustomerStatementOrderDto> Orders);

    private sealed record Event(
        DateTimeOffset At, int Rank, string Ref, string Kind, string Description,
        decimal? Charge, decimal? Payment, decimal Delta, string? OrderId, bool Voided);

    public static Result Build(
        IReadOnlyList<OrderInput> orders,
        IReadOnlyList<PaymentInput> payments,
        DateOnly? from,
        DateOnly? to)
    {
        var refs = orders.ToDictionary(o => o.OrderId, o => o.DisplayRef);
        var all = new List<Event>();

        // Same-instant lines order: order taken, payment, voided payment, cancellation.
        foreach (var o in orders)
        {
            all.Add(new Event(o.CreatedAtUtc, 0, o.DisplayRef, KindOrderTaken, $"Order #{o.DisplayRef} taken",
                o.TotalAmount, null, o.TotalAmount, o.OrderId, false));
            if (o.Status == OrderStatus.Cancelled)
            {
                var cancelledAt = o.DateModifiedUtc < o.CreatedAtUtc ? o.CreatedAtUtc : o.DateModifiedUtc;
                all.Add(new Event(cancelledAt, 3, o.DisplayRef, KindOrderCancelled,
                    $"Order #{o.DisplayRef} cancelled", -o.TotalAmount, null, -o.TotalAmount, o.OrderId, false));
            }
        }

        foreach (var p in payments)
        {
            all.Add(p.IsVoided
                ? new Event(p.RecordedAtUtc, 2, refs.GetValueOrDefault(p.OrderId, string.Empty),
                    KindPaymentVoided, "Payment voided — not counted", null, p.Amount, 0m, p.OrderId, true)
                : new Event(p.RecordedAtUtc, 1, refs.GetValueOrDefault(p.OrderId, string.Empty),
                    KindPayment, $"Payment ({PaymentMethod.DisplayName(p.Method)})", null, p.Amount, -p.Amount,
                    p.OrderId, false));
        }

        var opening = 0m;
        var running = 0m;
        var lines = new List<CustomerStatementLineDto>();
        foreach (var e in all.OrderBy(e => e.At).ThenBy(e => e.Rank).ThenBy(e => e.Ref, StringComparer.Ordinal))
        {
            var day = BusinessTime.Today(e.At);
            running += e.Delta;
            if (from is { } f && day < f)
            {
                opening = running;
                continue;
            }

            if (to is { } t && day > t)
            {
                continue;
            }

            lines.Add(new CustomerStatementLineDto(e.At, e.Kind, e.Description, e.Charge, e.Payment, running,
                e.OrderId, e.OrderId is null ? null : refs.GetValueOrDefault(e.OrderId), e.Voided));
        }

        var closing = lines.Count > 0 ? lines[^1].RunningBalance : opening;

        var summary = orders
            .OrderBy(o => o.CreatedAtUtc)
            .ThenBy(o => o.DisplayRef, StringComparer.Ordinal)
            .Select(o =>
            {
                var paid = payments.Where(p => p.OrderId == o.OrderId && !p.IsVoided).Sum(p => p.Amount);
                return new CustomerStatementOrderDto(o.OrderId, o.DisplayRef, o.Status, o.TotalAmount, paid,
                    o.TotalAmount - paid);
            })
            .ToList();

        return new Result(opening, lines, closing, summary);
    }

    /// <summary>"All time", "1 Nov 2026 to 30 Nov 2026", "From …", "Up to …" (statement screen/PDF header).</summary>
    public static string PeriodLabel(DateOnly? from, DateOnly? to) => (from, to) switch
    {
        (null, null) => "All time",
        ({ } f, { } t) => $"{FormatDay(f)} to {FormatDay(t)}",
        ({ } f, null) => $"From {FormatDay(f)}",
        (null, { } t) => $"Up to {FormatDay(t)}"
    };

    private static string FormatDay(DateOnly day) =>
        day.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GH"));
}
