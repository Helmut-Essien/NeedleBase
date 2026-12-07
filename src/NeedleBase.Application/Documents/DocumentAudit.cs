using NeedleBase.Application.Audit;

namespace NeedleBase.Application.Documents;

/// <summary>
/// Activity-log entries for CSV and PDF downloads (decided in web-plan.md D1). Throttled like the
/// <c>access.*_viewed</c> events: at most one entry per person, per document kind, per hour.
/// </summary>
public static class DocumentAudit
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(1);

    /// <summary>"Downloaded money owed (CSV) · Filters: over 90 days".</summary>
    public static AuditEntry Entry(string action, string what, string? filterSummary = null)
    {
        if (action is not (AuditActions.CsvDownloaded or AuditActions.PdfDownloaded))
        {
            throw new ArgumentException("Use AuditActions.CsvDownloaded or AuditActions.PdfDownloaded.", nameof(action));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        var kind = action == AuditActions.CsvDownloaded ? "CSV" : "PDF";
        var summary = $"Downloaded {what.Trim()} ({kind})";
        if (!string.IsNullOrWhiteSpace(filterSummary))
        {
            summary += " · Filters: " + filterSummary.Trim();
        }

        var max = Domain.Entities.AuditEvent.SummaryMax;
        return new AuditEntry(action, summary.Length <= max ? summary : summary[..(max - 1)] + "…");
    }

    public static string ThrottleKey(string action, string what, string? businessId, string? userId) =>
        $"{action}:{what.Trim().ToLowerInvariant()}:{businessId}:{userId}";

    /// <summary>Writes the entry (best effort, throttled).</summary>
    public static Task LogAsync(
        IAuditLog audit,
        string action,
        string what,
        string? filterSummary,
        string? businessId,
        string? userId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(audit);
        return audit.WriteAsync(Entry(action, what, filterSummary), ThrottleKey(action, what, businessId, userId), Window, cancellationToken);
    }
}
