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
    public async Task ReminderPost_ManagerRecords_AndTailorForbidden()
    {
        var api = new FakeApi();
        var page = Pages.With(new OwedPage(api), BusinessRole.Manager);
        var result = await page.OnPostReminderAsync("c1", " WhatsApp ", default);
        Assert.IsType<Microsoft.AspNetCore.Mvc.StatusCodeResult>(result);
        Assert.Equal(("c1", "whatsapp"), Assert.Single(api.Reminders));

        var badPage = Pages.With(new OwedPage(new FakeApi()), BusinessRole.Owner);
        Assert.IsType<Microsoft.AspNetCore.Mvc.BadRequestResult>(await badPage.OnPostReminderAsync("c1", "sms", default));

        var tailorApi = new FakeApi();
        var tailor = Pages.With(new OwedPage(tailorApi), BusinessRole.Tailor);
        Assert.IsType<Microsoft.AspNetCore.Mvc.ForbidResult>(await tailor.OnPostReminderAsync("c1", "email", default));
        Assert.Empty(tailorApi.Reminders);
    }

    [Fact]
    public async Task Csv_download_streams_bytes_with_current_filters()
    {
        var api = new FakeApi
        {
            Document = _ => ApiResult<DownloadedDocument>.Ok(
                new DownloadedDocument("Customer,Phone"u8.ToArray(), "needlebase-money-owed-2026-12-02.csv", "text/csv; charset=utf-8", false))
        };
        var page = Pages.With(new OwedPage(api) { Customer = "Efua", CollectedOnly = true }, BusinessRole.Manager);
        var file = Assert.IsType<Microsoft.AspNetCore.Mvc.FileContentResult>(await page.OnGetCsvAsync(default));
        Assert.Equal("needlebase-money-owed-2026-12-02.csv", file.FileDownloadName);
        Assert.Contains("document:api/money/owed.csv?customer=Efua&collectedOnly=true", api.Calls);
        Assert.Contains("handler=Csv", page.CsvUrl());
        Assert.Contains("customer=Efua", page.CsvUrl());

        var tailorApi = new FakeApi();
        var tailor = Pages.With(new OwedPage(tailorApi), BusinessRole.Tailor);
        Assert.IsType<Microsoft.AspNetCore.Mvc.ForbidResult>(await tailor.OnGetCsvAsync(default));
        Assert.Empty(tailorApi.Calls);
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
    public async Task Reminders_RenderWhatsAppEmailCopyAndReminded()
    {
        var (status, html) = await GetAsync("/Money/Owed", BusinessRole.Owner);
        Assert.Equal(System.Net.HttpStatusCode.OK, status);
        Assert.Contains("WhatsApp reminder", html);
        Assert.Contains("https://wa.me/233245550123?text=", html);
        Assert.Contains("data-channel=\"whatsapp\"", html);
        Assert.Contains("Email reminder", html);
        Assert.Contains("mailto:efua@example.test?subject=", html);
        Assert.Contains("data-channel=\"email\"", html);
        Assert.Contains("Copy text", html);
        Assert.Contains("data-nb-copy=\"reminder-text-c1\"", html);
        Assert.Contains("Reminder text", html);
        Assert.Contains("If you have already paid, please ignore this message.", html);
        Assert.Contains("Not agreed to NeedleBase emails", html);
        Assert.Contains("Not reminded yet", html);
        Assert.Contains("Reminded", html);
        // The site.js beacon that logs a reminder needs this page's antiforgery token to post.
        Assert.Contains("id=\"nb-reminder-log\"", html);
        Assert.Contains("__RequestVerificationToken", html);
    }

    [Fact]
    public async Task ReminderBeacon_OverHttp_NeedsAntiforgery_ThenRecords()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", BusinessRole.Owner);
        using var getResponse = await client.GetAsync("/Money/Owed");
        var html = System.Net.WebUtility.HtmlDecode(await getResponse.Content.ReadAsStringAsync());
        var marker = "name=\"__RequestVerificationToken\"";
        var at = html.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(at >= 0, "No antiforgery token on the page for the reminder beacon.");
        var valueAt = html.IndexOf("value=\"", at, StringComparison.Ordinal) + "value=\"".Length;
        var token = html[valueAt..html.IndexOf('"', valueAt)];

        using var noToken = await client.PostAsync("/Money/Owed?handler=Reminder",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("customerId", "c1"), new KeyValuePair<string, string>("channel", "whatsapp")]));
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, noToken.StatusCode);

        using var ok = await client.PostAsync("/Money/Owed?handler=Reminder",
            new FormUrlEncodedContent([
                new KeyValuePair<string, string>("__RequestVerificationToken", token),
                new KeyValuePair<string, string>("customerId", "c1"),
                new KeyValuePair<string, string>("channel", "whatsapp")]));
        Assert.Equal(System.Net.HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Contains(_factory.Api.Reminders, r => r == ("c1", "whatsapp"));
    }

    [Fact]
    public async Task WhatsAppOptOut_ShowsCallInsteadOfReminder()
    {
        _factory.Api.Owed = _ => ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>.Ok(
            Data.OwedList([Data.OwedCustomer(whatsAppOptedIn: false)]));
        var (status, html) = await GetAsync("/Money/Owed", BusinessRole.Owner);
        Assert.Equal(System.Net.HttpStatusCode.OK, status);
        Assert.Contains("This customer asked not to get WhatsApp messages.", html);
        Assert.Contains("Call +233 24 555 0123", html);
        Assert.DoesNotContain("WhatsApp reminder", html);
    }

    [Fact]
    public async Task NoEmail_ShowsNoEmailSaved()
    {
        _factory.Api.Owed = _ => ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>.Ok(
            Data.OwedList([Data.OwedCustomer(email: null)]));
        var (_, html) = await GetAsync("/Money/Owed", BusinessRole.Owner);
        Assert.Contains("No email saved", html);
        Assert.DoesNotContain("Email reminder", html);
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
