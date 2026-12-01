using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Owed;

namespace NeedleBase.Application.Owed;

public interface IOwedService
{
    Task<RecordResult<OwedListResponse>> ListAsync(OwedQuery query, CancellationToken cancellationToken = default);
}
