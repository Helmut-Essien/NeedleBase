using System.Net;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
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
        Assert.Contains("dashboard", api.Calls);
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("top-owing", StringComparison.Ordinal));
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
    public async Task Empty_top_owing_keeps_the_page()
    {
        var api = new FakeApi
        {
            Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(
                Data.Summary(true) with { TopOwing = [] })
        };
        var page = Pages.With(new DashboardPage(api), BusinessRole.Manager);
        await page.OnGetAsync(default);
        Assert.True(page.Loaded);
        Assert.NotNull(page.Summary);
        Assert.Empty(page.TopOwing);
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("top-owing", StringComparison.Ordinal));
    }

    [Fact]
    public async Task See_all_keeps_a_tailor_on_their_own_orders()
    {
        var summary = Data.Summary(true) with
        {
            DueToday =
            [
                new NeedleBase.Application.Contracts.Dashboard.MorningOrderDto(
                    "o1", "ORD1", "Efua Mensah", "New", new DateOnly(2026, 10, 22), "Ama Owusu", false)
            ]
        };
        var owner = Pages.With(new DashboardPage(new FakeApi
        {
            Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(summary)
        }), BusinessRole.Owner);
        await owner.OnGetAsync(default);
        Assert.Equal("/Orders?status=open&dueFrom=2026-10-22&dueTo=2026-10-22", owner.DueTodayUrl);
        Assert.Null(owner.MorningUpsell);

        var starter = summary with { OfficeTools = false, ReadyNotCollected = null, Money = null, TopOwing = null };
        var tailor = Pages.With(new DashboardPage(new FakeApi
        {
            Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(starter)
        }), BusinessRole.Tailor);
        await tailor.OnGetAsync(default);
        Assert.Equal("/Orders?status=open&dueFrom=2026-10-22&dueTo=2026-10-22&assigned=me", tailor.DueTodayUrl);
        Assert.Equal("/Orders?overdue=true&assigned=me", tailor.OverdueUrl);
        Assert.Null(tailor.MorningUpsell);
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
        Assert.Contains("New order", html);
        Assert.Contains("href=\"/Orders/New\"", html);
        Assert.DoesNotContain("Active orders", html);
        Assert.DoesNotContain("Due in 7 days", html);
        var hero = html.IndexOf("nb-hero", StringComparison.Ordinal);
        var morning = html.IndexOf("nb-morning", StringComparison.Ordinal);
        Assert.True(hero >= 0 && morning > hero);
    }

    [Fact]
    public async Task Starter_dashboard_shows_the_workshop_note()
    {
        _factory.Api.Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(
            Data.Summary(true) with { OfficeTools = false, ReadyNotCollected = null });
        var (status, html) = await GetAsync("/Dashboard", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("come with the Workshop plan", html);
        Assert.Contains("See plans", html);
        Assert.Contains("Nothing due today.", html);
        Assert.Contains("No overdue orders. Well done.", html);
        Assert.DoesNotContain("id=\"fittings-today-heading\"", html);
        Assert.DoesNotContain("id=\"ready-heading\"", html);
    }

    [Fact]
    public async Task Empty_top_owing_says_nobody_owes_money()
    {
        _factory.Api.Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(
            Data.Summary(true) with { TopOwing = [] });
        var (_, html) = await GetAsync("/Dashboard", BusinessRole.Manager);
        Assert.Contains("No one owes you money right now.", html);
        Assert.DoesNotContain("Fittings", html);
        Assert.Contains("Nothing is waiting to be collected.", html);
    }

    [Fact]
    public async Task Tailor_dashboard_has_no_top_owing()
    {
        _factory.Api.Dashboard = () => ApiResult<NeedleBase.Application.Contracts.Dashboard.DashboardSummaryDto>.Ok(Data.Summary(false));
        var (status, html) = await GetAsync("/Dashboard", BusinessRole.Tailor);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain("Top owing", html);
        Assert.Contains("New order", html);
        Assert.Contains("Due today", html);
        Assert.Contains("By status", html);
        Assert.DoesNotContain("nb-hero", html);
        Assert.DoesNotContain("Active orders", html);
        Assert.DoesNotContain("Due in 7 days", html);
    }
}
