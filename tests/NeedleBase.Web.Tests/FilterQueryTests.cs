using NeedleBase.Web.Pages;

namespace NeedleBase.Web.Tests;

/// <summary>Web-plan D2: filter query strings and the shared pager.</summary>
public class FilterQueryWebTests
{
    [Fact]
    public void Of_drops_blanks_and_the_page_key()
    {
        var q = FilterQuery.Of(
            ("search", "  Ama  "),
            ("status", " "),
            ("p", "9"),
            ("assigned", "me"));
        Assert.Equal(new Dictionary<string, string?> { ["search"] = "Ama", ["assigned"] = "me" }, q);
    }

    [Fact]
    public void Path_builds_shareable_links()
    {
        var q = FilterQuery.Of(("search", "Kaba & slit"), ("status", "Ready"));
        Assert.Equal("/Orders?search=Kaba%20%26%20slit&status=Ready&p=2", FilterQuery.Path("/Orders", q, 2));
        Assert.Equal("/Orders?search=Kaba%20%26%20slit&status=Ready", FilterQuery.Path("/Orders", q));
        Assert.Equal("/Payments?p=1", FilterQuery.Path("/Payments", FilterQuery.Of(), 1));
    }

    [Fact]
    public void Pager_keeps_filters_across_pages()
    {
        var pager = new PagerModel("/Activity", 2, 5, 120, FilterQuery.Of(("from", "2026-11-01"), ("kind", "order.")));
        Assert.Equal("/Activity?from=2026-11-01&kind=order.&p=1", pager.Url(1));
        Assert.Equal("/Activity?from=2026-11-01&kind=order.&p=3", pager.Url(3));
        Assert.Equal(2, pager.Page);
        Assert.Equal(5, pager.TotalPages);
        Assert.Equal(120, pager.TotalCount);
    }
}
