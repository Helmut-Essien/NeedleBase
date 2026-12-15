namespace NeedleBase.Application.Contracts.Customers;

/// <summary>Column indexes from a check step. Name and phone are required; email and notes may be left unmapped.</summary>
public sealed class ImportMappingRequest
{
    public int? Name { get; set; }
    public int? Phone { get; set; }
    public int? Email { get; set; }
    public int? Notes { get; set; }
}

/// <summary>Duplicate choice for commit. Omit, or "skip", to leave matches alone. "fill" writes an empty email or notes only.</summary>
public sealed class ImportCommitRequest
{
    public string? Duplicates { get; set; }
}

public sealed record ImportMappingDto(int? Name, int? Phone, int? Email, int? Notes);

public sealed record ImportPreviewRowDto(int Row, IReadOnlyList<string> Cells);

public sealed record ImportStatsDto(int RowCount, int ColumnCount);

public sealed record ImportPreviewDto(
    string ImportId,
    string FileName,
    IReadOnlyList<string> Columns,
    ImportMappingDto Suggested,
    IReadOnlyList<ImportPreviewRowDto> Rows,
    ImportStatsDto Stats);

public sealed record ImportCheckedRowDto(int Row, string Name, string Phone, string? Email, string? Notes, string Result);

public sealed record ImportValidationDto(
    string ImportId,
    int NewCount,
    int AlreadyCount,
    int ProblemCount,
    IReadOnlyList<ImportCheckedRowDto> Rows);

public sealed record ImportCommitDto(string ImportId, int Added, int Skipped, int Filled, int Problems, string Summary);

public sealed record ImportUndoDto(string ImportId, int Removed, int Kept, string Summary);

/// <summary>A service result. <see cref="Code"/> set means failure; the controller maps it to ProblemDetails.</summary>
public sealed record ImportCall<T>(T? Value, string? Code, string? Detail, int Status)
{
    public bool Succeeded => Code is null;

    public static ImportCall<T> Success(T value) => new(value, null, null, 200);

    public static ImportCall<T> Fail(string code, string detail, int status) => new(default, code, detail, status);
}
