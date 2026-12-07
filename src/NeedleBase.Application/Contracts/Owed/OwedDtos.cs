using System.Globalization;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Owed;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Contracts.Owed;

/// <summary>Filter + page for <c>GET api/money/owed</c> (web-owes OW1).</summary>
public sealed class OwedQuery
{
    /// <summary>Age bucket key: <c>not-due</c>, <c>1-30</c>, <c>31-60</c>, <c>61-90</c>, <c>over-90</c>.</summary>
    public string? Age { get; set; }

    public decimal? MinAmount { get; set; }
    public decimal? MaxAmount { get; set; }

    /// <summary>Customer name or phone search (same matching as the customers list).</summary>
    public string? Customer { get; set; }

    /// <summary><c>any</c> (default), <c>active</c>, <c>ready</c>, <c>collected</c>.</summary>
    public string? Status { get; set; }

    /// <summary>When true, only customers with at least one Collected order still owing.</summary>
    public bool CollectedOnly { get; set; }

    /// <summary><c>oldest</c> (default), <c>biggest</c>, <c>name</c>.</summary>
    public string? Sort { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = PaginationDefaults.DefaultPageSize;
}

/// <summary>One order still owing for a customer (embedded under the customer row).</summary>
public sealed record OwedOrderDto(
    string OrderId,
    string DisplayRef,
    string Status,
    DateOnly? DueDate,
    DateTimeOffset CreatedAtUtc,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Balance,
    int AgeDays,
    string AgeBucket,
    bool IsCollectedUnpaid)
{
    public string StatusDisplay => OrderStatus.DisplayName(Status);
    public string TotalDisplay => Money.Format(TotalAmount);
    public string PaidDisplay => Money.Format(PaidAmount);
    public string BalanceDisplay => Money.Format(Balance);
    public string AgeBucketDisplay => OwedAge.Display(AgeBucket);
    public string? DueDateDisplay => DueDate?.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GH"));
    public string CreatedDisplay => Money.Date(CreatedAtUtc);
}

/// <summary>Customer with a positive total owed across one or more orders.</summary>
public sealed record OwedCustomerDto(
    string CustomerId,
    string Name,
    string Phone,
    string PhoneDisplay,
    string? Email,
    bool EmailOptedIn,
    bool? WhatsAppOptedIn,
    decimal TotalOwed,
    int OrderCount,
    int OldestAgeDays,
    string AgeBucket,
    bool HasCollectedUnpaid,
    DateTimeOffset? LastPaymentDate,
    IReadOnlyList<OwedOrderDto> Orders,
    DateTimeOffset? LastReminderAt,
    string LastReminderDisplay,
    string ReminderText,
    string EmailSubject,
    string EmailBody)
{
    public string TotalOwedDisplay => Money.Format(TotalOwed);
    public string AgeBucketDisplay => OwedAge.Display(AgeBucket);
    public string? LastPaymentDisplay => LastPaymentDate is { } at ? Money.Date(at) : null;

    /// <summary>The customer explicitly asked not to get WhatsApp messages: no reminder button, offer a call.</summary>
    public bool WhatsAppOptedOut => WhatsAppOptedIn == false;
}

/// <summary>Records that a reminder draft was opened (web-owes OW3; <c>POST api/money/reminders</c>).</summary>
public sealed class RecordReminderRequest
{
    [System.ComponentModel.DataAnnotations.MaxLength(26)]
    public string? CustomerId { get; set; }

    /// <summary><c>whatsapp</c> or <c>email</c> (the channel the owner opened; drafts only, nothing is sent).</summary>
    [System.ComponentModel.DataAnnotations.MaxLength(16)]
    public string? Channel { get; set; }
}

/// <summary>Count + total for one age bucket (whole filter, not just the page).</summary>
public sealed record AgeBucketDto(string Bucket, int CustomerCount, decimal TotalOwed)
{
    public string Label => OwedAge.Display(Bucket);
    public string TotalOwedDisplay => Money.Format(TotalOwed);
}

/// <summary>An order paid above its total (excluded from owed totals; shown so the owner can fix it).</summary>
public sealed record OwedOverpaidOrderDto(
    string OrderId,
    string DisplayRef,
    string CustomerId,
    string CustomerName,
    string Status,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Overpaid)
{
    public string OverpaidDisplay => Money.Format(Overpaid);
    public string StatusDisplay => OrderStatus.DisplayName(Status);
}

/// <summary>
/// Who-owes-me list: paged customers plus totals and age buckets over the whole filter.
/// Overpaid orders are never netted into <see cref="TotalOwed"/>.
/// </summary>
public sealed record OwedListResponse(
    PaginatedResponse<OwedCustomerDto> Items,
    decimal TotalOwed,
    int CustomerCount,
    int OrderCount,
    IReadOnlyList<AgeBucketDto> ByAge,
    IReadOnlyList<OwedOverpaidOrderDto> Overpaid)
{
    public string TotalOwedDisplay => Money.Format(TotalOwed);
    public int OverpaidCount => Overpaid.Count;
}
