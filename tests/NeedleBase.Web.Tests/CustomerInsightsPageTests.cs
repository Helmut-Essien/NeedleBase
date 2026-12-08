using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Customers;
using NeedleBase.Web.Pages.Customers;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>Regulars page (C3): role before plan, days clamped on the page, CSV only with office tools.</summary>
public class CustomerInsightsPageTests
{
    [Fact]
    public async Task Owner_loads_regulars_and_a_bad_day_count_becomes_90()
    {
        var api = new FakeApi();
        var page = Pages.With(new InsightsModel(api) { Kind = "lapsed", Days = 30, PageNumber = 2 }, "Owner");

        var result = await page.OnGetAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.True(page.Loaded);
        Assert.False(page.IsRegulars);
        Assert.Equal(90, page.SelectedDays);
        Assert.Equal("Everyone has been back in the last 90 days.", page.EmptyText);
        Assert.Equal((CustomerInsightRules.Lapsed, 90, 2), api.LastInsights);
        Assert.Contains("days=90", page.CsvUrl());
        Assert.DoesNotContain("days=30", page.CsvUrl());
    }

    [Fact]
    public async Task Tailor_is_told_no_and_starter_sees_the_workshop_note()
    {
        var tailorApi = new FakeApi();
        var tailor = Pages.With(new InsightsModel(tailorApi), "Tailor");
        await tailor.OnGetAsync(default);
        Assert.Equal(CustomerInsightRules.ForbiddenMessage, tailor.PageError);
        Assert.False(tailor.CanRetry);
        Assert.False(tailor.NeedsUpgrade);
        Assert.DoesNotContain(tailorApi.Calls, c => c.StartsWith("insights:", StringComparison.Ordinal));
        Assert.IsType<ForbidResult>(await tailor.OnGetCsvAsync(default));

        var starterApi = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(new SubscriptionStatusDto { CanOfficeTools = false })
        };
        var starter = Pages.With(new InsightsModel(starterApi), "Owner");
        await starter.OnGetAsync(default);
        Assert.True(starter.NeedsUpgrade);
        Assert.Null(starter.PageError);
        Assert.False(starter.Loaded);
        Assert.DoesNotContain(starterApi.Calls, c => c.StartsWith("insights:", StringComparison.Ordinal));
        Assert.IsType<RedirectResult>(await starter.OnGetCsvAsync(default));
        Assert.DoesNotContain(starterApi.Calls, c => c.StartsWith("document:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Download_asks_for_the_whole_list_and_a_read_only_shop_still_can()
    {
        var api = new FakeApi();
        var page = Pages.With(new InsightsModel(api) { Kind = "lapsed", Days = 180 }, "Manager");
        var file = Assert.IsType<FileContentResult>(await page.OnGetCsvAsync(default));
        Assert.Equal("needlebase-not-seen-lately.csv", file.FileDownloadName);
        Assert.Contains("document:api/customers/insights.csv?kind=lapsed&days=180", api.Calls);

        var row = new CustomerInsightRowDto("c1", "Ama Mensah", "+233245550123", 4, 50m, "GH₵ 50.00", new DateOnly(2026, 1, 2), "02 Jan 2026", true);
        api.Insights = (_, _, _) => ApiResult<PaginatedResponse<CustomerInsightRowDto>>.Ok(Data.Page([row]));
        var viewed = Pages.With(new InsightsModel(api), "Owner", "/Customers/Insights");
        await viewed.OnGetAsync(default);
        Assert.Contains("wa.me/233245550123", viewed.WhatsAppHref(row));
        Assert.Contains("Hello%20Ama", viewed.WhatsAppHref(row));
        Assert.Null(viewed.WhatsAppHref(row with { WhatsAppAgreed = false }));

        var lapsed = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { IsReadOnly = true })
        };
        var still = Pages.With(new InsightsModel(lapsed), "Owner");
        Assert.IsType<FileContentResult>(await still.OnGetCsvAsync(default));
        Assert.Contains(lapsed.Calls, c => c.StartsWith("document:api/customers/insights.csv?kind=regulars", StringComparison.Ordinal));
    }
}
