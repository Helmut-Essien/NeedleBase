namespace NeedleBase.Api.Updates;

/// <summary>In-memory counters for the Android update feed (logging + tests; no public status route).</summary>
public interface IMobileUpdateFeedMetrics
{
    void RecordServedOk();
    void RecordServedStale();
    void RecordServedUnavailable();
    void RecordGitHubFailure();
    MobileUpdateFeedMetricsSnapshot Snapshot();
}

public sealed record MobileUpdateFeedMetricsSnapshot(
    long ServedOk,
    long ServedStale,
    long ServedUnavailable,
    long GitHubFailures);

public sealed class MobileUpdateFeedMetrics : IMobileUpdateFeedMetrics
{
    private long _servedOk;
    private long _servedStale;
    private long _servedUnavailable;
    private long _githubFailures;

    public void RecordServedOk() => Interlocked.Increment(ref _servedOk);
    public void RecordServedStale() => Interlocked.Increment(ref _servedStale);
    public void RecordServedUnavailable() => Interlocked.Increment(ref _servedUnavailable);
    public void RecordGitHubFailure() => Interlocked.Increment(ref _githubFailures);

    public MobileUpdateFeedMetricsSnapshot Snapshot() => new(
        Interlocked.Read(ref _servedOk),
        Interlocked.Read(ref _servedStale),
        Interlocked.Read(ref _servedUnavailable),
        Interlocked.Read(ref _githubFailures));
}
