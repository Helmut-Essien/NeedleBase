using NeedleBase.Application.Contracts.Payments;

namespace NeedleBase.Application.Contracts.Owed;

/// <summary>A built statement PDF (web-owes OW5): bytes plus the download file name.</summary>
public sealed record StatementFileDto(byte[] Bytes, string FileName);

/// <summary>One owing order in the who-owes-me CSV export (web-owes OW5): one row per order, not per customer.</summary>
public sealed record OwedCsvRowDto(
    string CustomerName,
    string PhoneDisplay,
    string DisplayRef,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateOnly? DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Balance,
    int AgeDays,
    bool IsCollected);

/// <summary>The full who-owes-me CSV export (same filters as the on-screen list, every owing order).</summary>
public sealed record OwedCsvExport(IReadOnlyList<OwedCsvRowDto> Rows);

/// <summary>One row of the dashboard "Top owing" feed (web-owes OW6): the list's first customers, oldest first.</summary>
public sealed record TopOwingCustomerDto(
    string CustomerId,
    string Name,
    decimal TotalOwed,
    int OrderCount,
    int OldestAgeDays,
    string AgeBucket,
    bool HasCollectedUnpaid)
{
    public string TotalOwedDisplay => Money.Format(TotalOwed);
    public string AgeBucketDisplay => NeedleBase.Application.Owed.OwedAge.Display(AgeBucket);
}
