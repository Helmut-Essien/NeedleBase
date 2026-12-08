using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Production;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Pages.Settings;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

public class ShopDisplayPageModelTests
{
    [Fact]
    public async Task Production_owner_lists_and_create_sets_one_time_link()
    {
        var api = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(
                SubscriptionStatusDto.Unlocked with { CanShopDisplay = true }),
            DisplayTokens = () => ApiResult<IReadOnlyList<DisplayTokenDto>>.Ok(
                [new("d1", "Shop TV", Data.Modified, null)])
        };
        var page = Pages.With(new ShopDisplayModel(api), BusinessRole.Owner);
        Assert.IsType<PageResult>(await page.OnGetAsync(default));
        Assert.True(page.CanCreate);
        Assert.Single(page.Tokens);

        page.Name = "Counter";
        var redirect = Assert.IsType<RedirectToPageResult>(await page.OnPostCreateAsync(default));
        Assert.NotNull(redirect);
        Assert.Contains(api.Calls, c => c == "display-create");
    }

    [Fact]
    public async Task Workshop_shows_upsell_and_tailor_is_forbidden()
    {
        var workshop = Pages.With(new ShopDisplayModel(new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(
                SubscriptionStatusDto.Unlocked with { CanShopDisplay = false, CanOfficeTools = true })
        }), BusinessRole.Owner);
        await workshop.OnGetAsync(default);
        Assert.True(workshop.NeedsUpgrade);

        var tailor = Pages.With(new ShopDisplayModel(new FakeApi()), BusinessRole.Tailor);
        await tailor.OnGetAsync(default);
        Assert.Equal(ShopDisplayRules.ForbiddenMessage, tailor.PageError);
    }

    [Fact]
    public async Task Display_page_shows_board_or_switched_off()
    {
        var api = new FakeApi
        {
            ShopDisplayBoard = t => t == "good"
                ? ApiResult<ShopDisplayBoardDto>.Ok(new(
                    "Ama Stitches", new DateOnly(2026, 12, 8), Data.Modified,
                    [new("ABCD1234", "Efua", new DateOnly(2026, 12, 8))], 1, false,
                    [], 0, false, [], 0, false))
                : ApiResult<ShopDisplayBoardDto>.Fail(new ApiProblem(401, ShopDisplayRules.SwitchedOffCode, "off",
                    ShopDisplayRules.SwitchedOffMessage, new Dictionary<string, string[]>()))
        };

        var ok = new NeedleBase.Web.Pages.Production.DisplayModel(api) { Token = "good" };
        Assert.IsType<PageResult>(await ok.OnGetAsync(default));
        Assert.False(ok.SwitchedOff);
        Assert.Equal("Ama Stitches", ok.Board!.ShopName);
        Assert.Single(ok.Board.DueToday);

        var off = new NeedleBase.Web.Pages.Production.DisplayModel(api) { Token = "bad" };
        await off.OnGetAsync(default);
        Assert.True(off.SwitchedOff);
        Assert.Null(off.Board);
    }
}

public class ShopDisplayRenderTests : IClassFixture<RenderTests.WebFactory>
{
    private readonly RenderTests.WebFactory _factory;

    public ShopDisplayRenderTests(RenderTests.WebFactory factory) => _factory = factory;

    [Fact]
    public async Task Settings_and_display_render_without_inline_style()
    {
        _factory.Api.Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(
            SubscriptionStatusDto.Unlocked with { CanShopDisplay = true });
        _factory.Api.DisplayTokens = () => ApiResult<IReadOnlyList<DisplayTokenDto>>.Ok(
            [new("d1", "Front TV", Data.Modified, null)]);

        var (status, html) = await GetAsync("/Settings/ShopDisplay", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Shop display", html);
        Assert.Contains(ShopDisplayRules.SetupWarning, html);
        Assert.Contains(ShopDisplayRules.CreateButton, html);
        Assert.Contains("Front TV", html);
        Assert.Contains("data-nb-confirm", html);
        Assert.DoesNotContain("style=\"", html);
        Assert.DoesNotContain("onsubmit=", html);

        _factory.Api.ShopDisplayBoard = _ => ApiResult<ShopDisplayBoardDto>.Ok(new(
            "Ama Stitches", new DateOnly(2026, 12, 8), Data.Modified,
            [new("ABCD1234", "Efua", new DateOnly(2026, 12, 8))], 1, false,
            [], 0, false,
            [new("READY001", "Kofi", null)], 1, false));
        var (dStatus, dHtml) = await GetAnonymousAsync("/Production/Display?token=abc");
        Assert.Equal(HttpStatusCode.OK, dStatus);
        Assert.Contains("Ama Stitches", dHtml);
        Assert.Contains("Due today", dHtml);
        Assert.Contains("Overdue", dHtml);
        Assert.Contains("Ready to collect", dHtml);
        Assert.Contains("/js/shop-display.", dHtml);
        Assert.Contains("#ABCD1234", dHtml);
        Assert.Contains("Efua", dHtml);
        Assert.DoesNotContain("style=\"", dHtml);
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string path, string role)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        using var response = await client.GetAsync(path);
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAnonymousAsync(string path)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var response = await client.GetAsync(path);
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }
}
