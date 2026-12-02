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
}
