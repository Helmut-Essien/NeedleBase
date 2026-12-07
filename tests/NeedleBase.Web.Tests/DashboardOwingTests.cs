using System.Net;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;
using DashboardPage = NeedleBase.Web.Pages.Dashboard.IndexModel;

namespace NeedleBase.Web.Tests;

/// <summary>Web-owes OW6: the dashboard "Top owing" feed (model + render).</summary>
public class DashboardOwingModelTests
{
    [Fact]
    public async Task Owner_loads_top_owing_feed()
    {
        var api = new FakeApi();
        var page = Pages.With(new DashboardPage(api), BusinessRole.Owner);
        Assert.IsType<PageResult>(await page.OnGetAsync(default));
        Assert.Contains("top-owing:5", api.Calls);
        Assert.Equal(2, page.TopOwing.Count);
        Assert.Equal("Efua Mensah", page.TopOwing[0].Name);
        Assert.True(page.TopOwing[0].HasCollectedUnpaid);
    }

    [Fact]
    public async Task Tailor_never_requests_the_feed()
    {
        var api = new FakeApi
        {
            Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(Data.Summary(false))
        };
        var page = Pages.With(new DashboardPage(api), BusinessRole.Tailor);
        await page.OnGetAsync(default);
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("top-owing", StringComparison.Ordinal));
        Assert.Empty(page.TopOwing);
    }

    [Fact]
    public async Task Feed_failure_hides_the_card_not_the_page()
    {
        var api = new FakeApi { TopOwing = () => ApiResult<IReadOnlyList<TopOwingCustomerDto>>.Offline() };
        var page = Pages.With(new DashboardPage(api), BusinessRole.Manager);
        await page.OnGetAsync(default);
        Assert.True(page.Loaded);
        Assert.NotNull(page.Summary);
        Assert.Empty(page.TopOwing);
    }
}

public class DashboardOwingRenderTests : IClassFixture<RenderTests.WebFactory>
{
    private readonly RenderTests.WebFactory _factory;

    public DashboardOwingRenderTests(RenderTests.WebFactory factory) => _factory = factory;

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string url, string role)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        using var response = await client.GetAsync(url);
        return (response.StatusCode, System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Dashboard_shows_top_owing_with_see_all()
    {
        _factory.Api.Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(Data.Summary(true));
        var (status, html) = await GetAsync("/Dashboard", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Top owing", html);
        Assert.Contains("Efua Mensah", html);
        Assert.Contains("GH₵ 200.00", html);
        Assert.Contains("31–60 days", html);
        Assert.Contains("Collected, not paid", html);
        Assert.Contains("See all who owes me", html);
        Assert.Contains("/Money/Owed?customer=Efua%20Mensah", html);
    }

    [Fact]
    public async Task Tailor_dashboard_has_no_top_owing()
    {
        _factory.Api.Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(Data.Summary(false));
        var (status, html) = await GetAsync("/Dashboard", BusinessRole.Tailor);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain("Top owing", html);
    }
}
