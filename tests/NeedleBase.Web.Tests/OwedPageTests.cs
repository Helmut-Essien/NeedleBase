using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Owed;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;
using OwedPage = NeedleBase.Web.Pages.Owed.IndexModel;

namespace NeedleBase.Web.Tests;

/// <summary>Web-owes OW2: /Money/Owed page model and render (role, empty, filters, Starter upsell, nav).</summary>
public class OwedPageModelTests
{
    [Fact]
    public async Task Owner_loads_list_and_office_tools_flag()
    {
        var api = new FakeApi
        {
            Owed = _ => ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>.Ok(Data.OwedList([Data.OwedCustomer()])),
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { CanOfficeTools = true })
        };
        var page = Pages.With(new OwedPage(api), BusinessRole.Owner);
        Assert.IsType<PageResult>(await page.OnGetAsync(default));
        Assert.True(page.Loaded);
        Assert.True(page.CanOfficeTools);
        Assert.Equal(200m, page.Result!.TotalOwed);
        Assert.Contains("owed", api.Calls);
        Assert.Contains("subscription", api.Calls);
    }

    [Fact]
    public async Task Tailor_is_refused_without_calls()
    {
        var api = new FakeApi();
        var page = Pages.With(new OwedPage(api), BusinessRole.Tailor);
        await page.OnGetAsync(default);
        Assert.Empty(api.Calls);
        Assert.Equal(OwedRules.ForbiddenMessage, page.PageError);
        Assert.False(page.CanRetry);
        Assert.False(page.Loaded);
    }

    [Fact]
    public async Task Empty_and_filtered_empty_copy()
    {
        var plainApi = new FakeApi();
        var plain = Pages.With(new OwedPage(plainApi), BusinessRole.Manager);
        await plain.OnGetAsync(default);
        Assert.Equal("No one owes you money right now.", plain.EmptyText);
        Assert.False(plain.Filtered);

        var filteredApi = new FakeApi();
        var filtered = Pages.With(new OwedPage(filteredApi) { Customer = "Efua", CollectedOnly = true }, BusinessRole.Owner);
        await filtered.OnGetAsync(default);
        Assert.True(filtered.Filtered);
        Assert.Equal("No customers match these filters.", filtered.EmptyText);
        var q = Assert.Single(filteredApi.OwedQueries);
        Assert.Equal("Efua", q.Customer);
        Assert.True(q.CollectedOnly);
    }

    [Fact]
    public async Task Filters_are_normalised_before_the_api_call()
    {
        var api = new FakeApi();
        var page = Pages.With(new OwedPage(api)
        {
            Age = OwedAge.Over90,
            Status = "COLLECTED",
            Sort = "biggest",
            MinAmount = "50.5",
            PageNumber = 2
        }, BusinessRole.Owner);
        await page.OnGetAsync(default);
        var q = Assert.Single(api.OwedQueries);
        Assert.Equal((OwedAge.Over90, OwedRules.StatusCollected, OwedRules.SortBiggest, 50.5m, 2),
            (q.Age, q.Status, q.Sort, q.MinAmount, q.Page));
    }

    [Fact]
    public async Task Starter_without_office_tools_still_lists()
    {
        var api = new FakeApi
        {
            Owed = _ => ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>.Ok(Data.OwedList([Data.OwedCustomer()])),
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with
            {
                CanOfficeTools = false,
                CanShopDisplay = false,
                CanReports = false
            })
        };
        var page = Pages.With(new OwedPage(api), BusinessRole.Owner);
        await page.OnGetAsync(default);
        Assert.True(page.Loaded);
        Assert.False(page.CanOfficeTools);
        Assert.Equal(200m, page.Result!.TotalOwed);
    }
}

public class OwedRenderTests : IClassFixture<RenderTests.WebFactory>
{
    private readonly RenderTests.WebFactory _factory;

    public OwedRenderTests(RenderTests.WebFactory factory)
    {
        _factory = factory;
        factory.Api.Owed = _ => ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>.Ok(
            Data.OwedList([Data.OwedCustomer(collected: true)]));
    }

    private async Task<(System.Net.HttpStatusCode Status, string Html)> GetAsync(string url, string role)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        using var response = await client.GetAsync(url);
        return (response.StatusCode, System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Owner_nav_has_who_owes_me_and_page_renders()
    {
        var (_, dash) = await GetAsync("/Dashboard", BusinessRole.Owner);
        Assert.Contains(">Who owes me</a>", dash);

        var (status, html) = await GetAsync("/Money/Owed", BusinessRole.Owner);
        Assert.Equal(System.Net.HttpStatusCode.OK, status);
        Assert.Contains("Who owes me", html);
        Assert.Contains("Efua Mensah", html);
        Assert.Contains("Collected, not paid", html);
        Assert.Contains("Owed to you", html);
        Assert.Contains("data-nb-print", html);
        Assert.DoesNotContain("onclick=", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public async Task Tailor_has_no_nav_link_and_page_refuses()
    {
        var (_, dash) = await GetAsync("/Dashboard", BusinessRole.Tailor);
        Assert.DoesNotContain(">Who owes me</a>", dash);

        var (status, html) = await GetAsync("/Money/Owed", BusinessRole.Tailor);
        Assert.Equal(System.Net.HttpStatusCode.OK, status);
        Assert.Contains(OwedRules.ForbiddenMessage, html);
    }
}
