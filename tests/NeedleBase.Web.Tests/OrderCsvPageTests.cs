using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;
using OrdersIndex = NeedleBase.Web.Pages.Orders.IndexModel;

namespace NeedleBase.Web.Tests;

/// <summary>Web-plan O4: the Orders CSV link keeps the current filters and does not need a writable shop.</summary>
public class OrderCsvPageTests
{
    [Fact]
    public async Task Download_streams_the_file_with_the_current_filters_not_the_page()
    {
        var api = new FakeApi
        {
            Staff = () => ApiResult<IReadOnlyList<StaffNameDto>>.Ok([new StaffNameDto("u-tailor", "Kofi Mensah", BusinessRole.Tailor)])
        };
        var page = Pages.With(new OrdersIndex(api)
        {
            Search = "ama",
            Status = ["Sewing", "Ready"],
            Assigned = "u-tailor",
            DueFrom = "2026-12-01",
            MinTotal = "100",
            HasBalance = true,
            OverdueOnly = true,
            Sort = "due",
            PageNumber = 3
        }, BusinessRole.Owner);

        var file = Assert.IsType<FileContentResult>(await page.OnGetCsvAsync(default));
        Assert.Equal("needlebase-orders.csv", file.FileDownloadName);
        var call = Assert.Single(api.Calls, c => c.StartsWith("document:", StringComparison.Ordinal));
        Assert.Contains("api/orders.csv?", call);
        Assert.Contains("search=ama", call);
        Assert.Contains("status=Sewing%2CReady", call);
        Assert.Contains("assignedTo=u-tailor", call);
        Assert.Contains("dueFrom=2026-12-01", call);
        Assert.Contains("minTotal=100", call);
        Assert.Contains("hasBalance=true", call);
        Assert.Contains("overdue=true", call);
        Assert.Contains("sort=due", call);
        Assert.DoesNotContain("page=", call);
        Assert.Contains("handler=Csv", page.CsvUrl());
        Assert.Contains("assigned=u-tailor", page.CsvUrl());
        Assert.DoesNotContain("p=3", page.CsvUrl());

        // ".." in a search is a filter, not a path. The download must still be requested.
        var dotted = new FakeApi();
        var dottedPage = Pages.With(new OrdersIndex(dotted) { Search = "a..b" }, BusinessRole.Owner);
        Assert.IsType<FileContentResult>(await dottedPage.OnGetCsvAsync(default));
        Assert.Contains("document:api/orders.csv?search=a..b", dotted.Calls);
    }

    [Fact]
    public async Task Starter_is_sent_back_to_the_list_and_a_read_only_shop_still_downloads()
    {
        var starter = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { CanOfficeTools = false })
        };
        var starterPage = Pages.With(new OrdersIndex(starter), BusinessRole.Owner);
        Assert.IsType<RedirectResult>(await starterPage.OnGetCsvAsync(default));
        Assert.DoesNotContain(starter.Calls, c => c.StartsWith("document:", StringComparison.Ordinal));

        var lapsed = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { IsReadOnly = true })
        };
        var lapsedPage = Pages.With(new OrdersIndex(lapsed), BusinessRole.Tailor);
        Assert.IsType<FileContentResult>(await lapsedPage.OnGetCsvAsync(default));
        Assert.Contains(lapsed.Calls, c => c.StartsWith("document:api/orders.csv", StringComparison.Ordinal));
    }
}
