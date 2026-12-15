using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Expenses;
using NeedleBase.Application.Documents;

namespace NeedleBase.Application.Expenses;

/// <summary>Expenses use cases (plans step 7b-2). Owner/Manager on plans with profit reports; tenant-filtered.</summary>
public interface IExpenseService
{
    Task<RecordResult<ExpenseListResponse>> ListAsync(ExpenseListQuery query, CancellationToken cancellationToken = default);

    /// <summary>CSV of the current filter (web-plan E1). Workshop+ <c>OfficeTools</c>; a lapsed shop may still download.</summary>
    Task<RecordResult<ExpenseCsvExport>> CsvAsync(
        ExpenseListQuery query, CancellationToken cancellationToken = default, int maxRows = CsvWriter.DefaultMaxRows);

    Task<RecordResult<ExpenseDto>> GetAsync(string id, CancellationToken cancellationToken = default);

    Task<RecordResult<ExpenseSaveResult>> RecordAsync(RecordExpenseRequest request, CancellationToken cancellationToken = default);

    Task<RecordResult<ExpenseDto>> VoidAsync(string id, VoidExpenseRequest request, CancellationToken cancellationToken = default);
}
