namespace NeedleBase.Web.Pages;

/// <summary>Previous/Next pager that keeps the page's other query values (web-plan D2; partial <c>_Pager</c>).</summary>
public sealed class PagerModel
{
    private readonly string _path;
    private readonly IReadOnlyDictionary<string, string?> _query;

    public PagerModel(string path, int page, int totalPages, int totalCount, IReadOnlyDictionary<string, string?> query)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(query);
        _path = path;
        Page = page;
        TotalPages = totalPages;
        TotalCount = totalCount;
        _query = query;
    }

    public int Page { get; }
    public int TotalPages { get; }
    public int TotalCount { get; }

    public string Url(int page) => FilterQuery.Path(_path, _query, page);
}
