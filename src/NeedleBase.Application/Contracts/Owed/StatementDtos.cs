using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Contracts.Owed;

/// <summary>One dated line on a customer statement (web-owes OW4).</summary>
public sealed record CustomerStatementLineDto(
    DateTimeOffset DateUtc,
    string Kind,
    string Description,
    decimal? ChargeAmount,
    decimal? PaymentAmount,
    decimal RunningBalance,
    string? OrderId,
    string? DisplayRef,
    bool IsVoided)
{
    public string DateDisplay => Money.Date(DateUtc);
    public string? ChargeDisplay => ChargeAmount is { } c ? Money.Format(c) : null;
    public string? PaymentDisplay => PaymentAmount is { } p ? Money.Format(p) : null;
    public string RunningBalanceDisplay => Money.Format(RunningBalance);
}

/// <summary>Where one order stands on a statement (all of the customer's orders, not just the period).</summary>
public sealed record CustomerStatementOrderDto(
    string OrderId,
    string DisplayRef,
    string Status,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Balance)
{
    public string StatusDisplay => OrderStatus.DisplayName(Status);
    public string TotalDisplay => Money.Format(TotalAmount);
    public string PaidDisplay => Money.Format(PaidAmount);
    public string BalanceDisplay => Money.Format(Balance);
}

/// <summary>
/// A customer's statement over a period (web-owes OW4): opening balance, dated money lines and the closing
/// balance. Voided payments are shown struck and never counted; cancelled orders add then remove their total.
/// Shop phone is included only when the plan shows it on receipts (<c>ShopPhoneOnReceipts</c>).
/// </summary>
public sealed record CustomerStatementDto(
    string CustomerId,
    string CustomerName,
    string CustomerPhoneDisplay,
    string? CustomerEmail,
    string ShopName,
    string? ShopPhoneDisplay,
    DateOnly? From,
    DateOnly? To,
    string PeriodLabel,
    decimal OpeningBalance,
    IReadOnlyList<CustomerStatementLineDto> Lines,
    decimal ClosingBalance,
    IReadOnlyList<CustomerStatementOrderDto> Orders)
{
    public string OpeningDisplay => Money.Format(OpeningBalance);
    public string ClosingDisplay => Money.Format(ClosingBalance);

    /// <summary>"Balance owed GH₵ X" / "Nothing owed" / "Paid GH₵ X more than ordered".</summary>
    public string ClosingLabel => ClosingBalance > 0
        ? $"Balance owed {Money.Format(ClosingBalance)}"
        : ClosingBalance < 0
            ? $"Paid {Money.Format(-ClosingBalance)} more than ordered"
            : "Nothing owed";
}
