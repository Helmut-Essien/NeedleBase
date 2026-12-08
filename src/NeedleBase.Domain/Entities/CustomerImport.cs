namespace NeedleBase.Domain.Entities;

/// <summary>
/// One spreadsheet upload (web customers C4). Server-only: not synced, and the file bytes are not an audit snapshot.
/// Phones learn about the customers this import created, not about this row.
/// </summary>
public sealed class CustomerImport : Entity, IBusinessScoped
{
    public const int FileNameMax = 180;
    public const int StatusMax = 16;
    public const string Previewed = "Previewed";
    public const string Committed = "Committed";
    public const string Undone = "Undone";
    public const string Expired = "Expired";

    public static readonly TimeSpan PreviewLifetime = TimeSpan.FromHours(24);
    public static readonly TimeSpan UndoWindow = TimeSpan.FromDays(7);

    public string BusinessId { get; private set; } = string.Empty;
    public string CreatedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public int RowCount { get; private set; }
    public string Status { get; private set; } = Previewed;
    public string? MappingJson { get; private set; }
    public string? ResultJson { get; private set; }
    public byte[]? FileBytes { get; private set; }
    public DateTimeOffset? CommittedAtUtc { get; private set; }

    private CustomerImport()
    {
    }

    public static CustomerImport Create(
        string id,
        string businessId,
        string createdByUserId,
        string fileName,
        int rowCount,
        byte[] fileBytes,
        DateTimeOffset utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(businessId);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdByUserId);
        ArgumentNullException.ThrowIfNull(fileBytes);
        if (fileName.Length is 0 or > FileNameMax)
        {
            throw new ArgumentException("File name is required.", nameof(fileName));
        }

        if (rowCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rowCount));
        }

        return new CustomerImport
        {
            Id = id,
            BusinessId = businessId,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = utcNow,
            FileName = fileName,
            RowCount = rowCount,
            Status = Previewed,
            FileBytes = fileBytes
        };
    }

    public void RememberMapping(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        MappingJson = json;
    }

    public void RememberResult(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        ResultJson = json;
    }

    public void MarkCommitted(string resultJson, DateTimeOffset utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resultJson);
        Status = Committed;
        ResultJson = resultJson;
        CommittedAtUtc ??= utcNow;
    }

    public void MarkUndone(string resultJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resultJson);
        Status = Undone;
        ResultJson = resultJson;
    }

    /// <summary>Drops the spreadsheet. Further commit and undo say the upload has expired.</summary>
    public void Expire()
    {
        Status = Expired;
        FileBytes = null;
    }
}
