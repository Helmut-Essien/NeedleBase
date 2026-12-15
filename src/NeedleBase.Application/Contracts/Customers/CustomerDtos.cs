using System.ComponentModel.DataAnnotations;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Common;

namespace NeedleBase.Application.Contracts.Customers;

public sealed record CustomerListItemDto(
    string Id,
    string Name,
    string Phone,
    DateTimeOffset DateModifiedUtc,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? LocalSyncState = null,
    DateOnly? LastVisitDate = null,
    int OrderCount = 0,
    decimal? Owes = null,
    bool IsRegular = false)
{
    /// <summary>Device only (never sent by the server): this row's queued sync state, see LocalSyncBadge.</summary>
    public string? SyncBadge => NeedleBase.Application.Common.LocalSyncBadge.Text(LocalSyncState);

    public bool HasSyncBadge => LocalSyncState is not null;

    public bool SyncNeedsAttention => LocalSyncState == NeedleBase.Application.Common.LocalSyncBadge.Attention;

    /// <summary>Accra calendar day, or null when this row was not filled (phone match) or there is no order or payment yet.</summary>
    public string? LastVisitDisplay => LastVisitDate is { } day
        ? day.ToString("dd MMM yyyy", GhanaCulture)
        : null;

    /// <summary>Null when the caller cannot see money. Zero is still an amount.</summary>
    public string? OwesDisplay => Owes is { } amount ? Money.Format(amount) : null;

    private static readonly System.Globalization.CultureInfo GhanaCulture = System.Globalization.CultureInfo.GetCultureInfo("en-GH");

    public string Initials
    {
        get
        {
            var parts = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
            {
                return "?";
            }

            if (parts.Length == 1)
            {
                return parts[0][..1].ToUpperInvariant();
            }

            return string.Concat(parts[0].AsSpan(0, 1), parts[^1].AsSpan(0, 1)).ToUpperInvariant();
        }
    }
}

public sealed record CustomerDetailDto(
    string Id,
    string BusinessId,
    string Name,
    string Phone,
    string? Notes,
    string? PhotoRef,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset DateModifiedUtc,
    int MeasurementCount,
    string? Email = null);

public sealed class CreateCustomerRequest
{
    /// <summary>
    /// Set only by sync push (never bound from JSON): skip input rules added after data may already have been
    /// queued on devices (amount/measurement limits, phone format), so legacy data never fails permanently.
    /// Domain invariants still apply.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Lenient { get; set; }

    public CreateCustomerRequest()
    {
    }

    public CreateCustomerRequest(
        string name, string phone, string? notes, string? photoRef, string? id = null, string? email = null)
    {
        Id = id;
        Name = name;
        Phone = phone;
        Notes = notes;
        PhotoRef = photoRef;
        Email = email;
    }

    /// <summary>Optional client ULID for offline idempotency.</summary>
    [MaxLength(FieldLimits.Id)]
    public string? Id { get; set; }

    [Required, MaxLength(FieldLimits.CustomerName)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(FieldLimits.Phone)]
    public string Phone { get; set; } = string.Empty;

    /// <summary>Optional. Format checked in Domain. Transactional email also needs a separate opt-in.</summary>
    [MaxLength(FieldLimits.Email)]
    public string? Email { get; set; }

    [MaxLength(FieldLimits.Notes)]
    public string? Notes { get; set; }

    [MaxLength(FieldLimits.PhotoRef)]
    public string? PhotoRef { get; set; }
}

public sealed class UpdateCustomerRequest
{
    /// <summary>
    /// Set only by sync push (never bound from JSON): skip input rules added after data may already have been
    /// queued on devices (amount/measurement limits, phone format), so legacy data never fails permanently.
    /// Domain invariants still apply.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Lenient { get; set; }

    /// <summary>Optional optimistic concurrency: the DateModifiedUtc the client last saw. Stale → 409 STALE_UPDATE.</summary>
    public DateTimeOffset? BaseModifiedUtc { get; set; }

    public UpdateCustomerRequest()
    {
    }

    public UpdateCustomerRequest(string name, string phone, string? notes, string? photoRef, string? email = null)
    {
        Name = name;
        Phone = phone;
        Notes = notes;
        PhotoRef = photoRef;
        Email = email;
    }

    [Required, MaxLength(FieldLimits.CustomerName)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(FieldLimits.Phone)]
    public string Phone { get; set; } = string.Empty;

    /// <summary>Optional. Format checked in Domain. Transactional email also needs a separate opt-in.</summary>
    [MaxLength(FieldLimits.Email)]
    public string? Email { get; set; }

    [MaxLength(FieldLimits.Notes)]
    public string? Notes { get; set; }

    [MaxLength(FieldLimits.PhotoRef)]
    public string? PhotoRef { get; set; }
}

/// <summary>
/// One customer's history for the web page. Money is null for a tailor, and <see cref="CustomerSummaryDto.Payments"/> is empty.
/// Page 1 is the newest 20 orders and the newest 20 payments.
/// </summary>
public sealed record CustomerSummaryDto(
    string CustomerId,
    DateOnly? FirstOrderDate,
    string? FirstOrderDisplay,
    DateOnly? LastVisitDate,
    string? LastVisitDisplay,
    int OrderCount,
    decimal? LifetimeSpend,
    string? LifetimeSpendDisplay,
    decimal? Balance,
    string? BalanceDisplay,
    IReadOnlyList<CustomerSummaryOrderDto> Orders,
    int OrderTotal,
    IReadOnlyList<CustomerSummaryPaymentDto> Payments,
    int PaymentTotal,
    IReadOnlyList<CustomerSummaryMeasureDto> Measurements,
    bool IsRegular = false);

/// <summary>
/// One row of Regulars or Not seen lately. Spend is lifetime payments that were not voided.
/// <see cref="OrderCount"/> is the 12-month count for regulars, and the lifetime count (cancelled left out) for not seen lately.
/// </summary>
public sealed record CustomerInsightRowDto(
    string Id,
    string Name,
    string Phone,
    int OrderCount,
    decimal Spend,
    string SpendDisplay,
    DateOnly? LastVisitDate,
    string? LastVisitDisplay,
    bool WhatsAppAgreed);

public sealed record CustomerSummaryOrderDto(
    string Id,
    string DisplayRef,
    string Status,
    string StatusDisplay,
    DateOnly? DueDate,
    decimal? Total,
    decimal? Balance);

public sealed record CustomerSummaryPaymentDto(
    string Id,
    string OrderId,
    string Method,
    string MethodDisplay,
    decimal Amount,
    string AmountDisplay,
    DateTimeOffset RecordedAtUtc,
    string RecordedDisplay,
    bool IsVoided);

public sealed record CustomerSummaryMeasureDto(
    string GarmentTemplate,
    string GarmentDisplay,
    string Unit,
    DateOnly MeasuredOn,
    string MeasuredDisplay);
