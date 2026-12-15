using NeedleBase.Application.Contracts.Customers;

namespace NeedleBase.Application.Abstractions;

/// <summary>Spreadsheet import of customers (web-customers-plan C4). The wizard page is a later chunk.</summary>
public interface ICustomerImportService
{
    ImportCall<byte[]> Template();

    Task<ImportCall<ImportPreviewDto>> PreviewAsync(Stream? content, string? fileName, CancellationToken cancellationToken = default);

    Task<ImportCall<ImportValidationDto>> ValidateAsync(string importId, ImportMappingRequest? mapping, CancellationToken cancellationToken = default);

    Task<ImportCall<ImportCommitDto>> CommitAsync(string importId, string? duplicates, CancellationToken cancellationToken = default);

    Task<ImportCall<ImportUndoDto>> UndoAsync(string importId, CancellationToken cancellationToken = default);

    Task<ImportCall<IReadOnlyList<ImportCheckedRowDto>>> ProblemsAsync(string importId, CancellationToken cancellationToken = default);
}
