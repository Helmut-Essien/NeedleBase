using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Owed;

namespace NeedleBase.Application.Owed;

public interface IOwedService
{
    Task<RecordResult<OwedListResponse>> ListAsync(OwedQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a reminder-draft opening (web-owes OW3): Owner/Manager, a known channel and a customer of this
    /// shop. The audit event itself is written by the caller (throttled, like the WhatsApp "opened" ping).
    /// </summary>
    Task<RecordResult<bool>> RecordReminderAsync(string? customerId, string? channel, CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds a customer's statement for a period (web-owes OW4). Owner/Manager only, and the plan must include
    /// OfficeTools (Workshop and above) — otherwise <see cref="RecordError.OfficeToolsNotAllowed"/>. A customer
    /// of another shop is <see cref="RecordError.CustomerNotFound"/>. Null bounds mean all time on that side.
    /// </summary>
    Task<RecordResult<CustomerStatementDto>> StatementAsync(string? customerId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default);

    /// <summary>The statement as an A4 PDF (web-owes OW5). Same gates as <see cref="StatementAsync"/>.</summary>
    Task<RecordResult<StatementFileDto>> StatementPdfAsync(string? customerId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every owing order for the CSV export (web-owes OW5), with the same filters as the on-screen list.
    /// Owner/Manager only and the plan must include OfficeTools (Workshop and above).
    /// </summary>
    Task<RecordResult<OwedCsvExport>> OwedCsvAsync(OwedQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// The dashboard "Top owing" feed (web-owes OW6): the first <paramref name="take"/> customers of the
    /// owed list (oldest first), without the list's per-page enrichment. Owner/Manager only; every paid plan.
    /// </summary>
    Task<RecordResult<IReadOnlyList<TopOwingCustomerDto>>> TopOwingAsync(int take, CancellationToken cancellationToken = default);
}
