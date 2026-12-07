using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Owed;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;
using StatementPage = NeedleBase.Web.Pages.Customers.StatementModel;

namespace NeedleBase.Web.Tests;

/// <summary>Web-owes OW4: /Customers/Statement/{id} page model and render (roles, Starter upsell, periods, print).</summary>
public class StatementPageModelTests
{
    [Fact]
    public async Task Owner_loads_statement_all_time_by_default()
    {
        var api = new FakeApi();
        var page = Pages.With(new StatementPage(api) { Id = "c1" }, BusinessRole.Owner);
        Assert.IsType<PageResult>(await page.OnGetAsync(default));
        Assert.True(page.Loaded);
        Assert.False(page.NeedsUpgrade);
        Assert.Equal(200m, page.Statement!.ClosingBalance);
        Assert.Equal(("c1", (DateOnly?)null, (DateOnly?)null), api.LastStatement);
        Assert.Contains("statement", api.Calls);
    }

    [Fact]
    public void PeriodUrl_presets_carry_both_bounds()
    {
        var page = Pages.With(new StatementPage(new FakeApi()) { Id = "c1" }, BusinessRole.Owner);
        var url = page.PeriodUrl(page.Today.AddMonths(-3), page.Today);
        // The statement header must read "X to Y", not "From X", for the Last-3-months preset.
        Assert.Contains("from=", url);
        Assert.Contains("&to=", url);
        Assert.Equal($"/Customers/Statement/c1", page.PeriodUrl(null, null));
    }

    [Fact]
    public async Task Period_is_passed_through_and_bad_range_never_calls_the_api()
    {
        var api = new FakeApi();
        var page = Pages.With(new StatementPage(api) { Id = "c1", From = "2026-11-01", To = "2026-11-30" }, BusinessRole.Manager);
        await page.OnGetAsync(default);
        Assert.Equal(("c1", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), api.LastStatement);

        var badApi = new FakeApi();
        var bad = Pages.With(new StatementPage(badApi) { Id = "c1", From = "2026-12-01", To = "2026-11-01" }, BusinessRole.Owner);
        await bad.OnGetAsync(default);
        Assert.Equal("The start date can't be after the end date.", bad.PageError);
        Assert.Empty(badApi.Calls);

        var junkApi = new FakeApi();
        var junk = Pages.With(new StatementPage(junkApi) { Id = "c1", From = "next week" }, BusinessRole.Owner);
        await junk.OnGetAsync(default);
        Assert.Equal("Check the dates.", junk.PageError);
        Assert.Empty(junkApi.Calls);
    }

    [Fact]
    public async Task Starter_gets_the_workshop_upsell_state()
    {
        var api = new FakeApi
        {
            Statement = _ => Data.Problem<CustomerStatementDto>(HttpStatusCode.Forbidden, "OFFICE_TOOLS_NOT_ALLOWED")
        };
        var page = Pages.With(new StatementPage(api) { Id = "c1" }, BusinessRole.Owner);
        Assert.IsType<PageResult>(await page.OnGetAsync(default));
        Assert.True(page.NeedsUpgrade);
        Assert.False(page.Loaded);
        Assert.Null(page.Statement);
    }

    [Fact]
    public async Task Tailor_is_refused_without_calls()
    {
        var api = new FakeApi();
        var page = Pages.With(new StatementPage(api) { Id = "c1" }, BusinessRole.Tailor);
        await page.OnGetAsync(default);
        Assert.Empty(api.Calls);
        Assert.Equal(OwedRules.ForbiddenMessage, page.PageError);
        Assert.False(page.CanRetry);
    }

    [Fact]
    public async Task Pdf_download_streams_the_api_bytes()
    {
        var api = new FakeApi
        {
            Document = _ => ApiResult<DownloadedDocument>.Ok(
                new DownloadedDocument("%PDF-1.4 fake"u8.ToArray(), "statement-efua-2026-12-02.pdf", "application/pdf", false))
        };
        var page = Pages.With(new StatementPage(api) { Id = "c1", From = "2026-11-01" }, BusinessRole.Owner);
        var file = Assert.IsType<Microsoft.AspNetCore.Mvc.FileContentResult>(await page.OnGetPdfAsync(default));
        Assert.Equal("statement-efua-2026-12-02.pdf", file.FileDownloadName);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Contains("document:api/customers/c1/statement.pdf?from=2026-11-01", api.Calls);
        Assert.Contains("handler=Pdf", page.PdfUrl());
        Assert.Contains("from=2026-11-01", page.PdfUrl());
    }

    [Fact]
    public async Task Pdf_gate_failure_redirects_back_to_the_page()
    {
        var api = new FakeApi
        {
            Document = _ => Data.Problem<DownloadedDocument>(HttpStatusCode.Forbidden, "OFFICE_TOOLS_NOT_ALLOWED")
        };
        var page = Pages.With(new StatementPage(api) { Id = "c1" }, BusinessRole.Owner);
        var redirect = Assert.IsType<RedirectResult>(await page.OnGetPdfAsync(default));
        Assert.Equal("/Customers/Statement/c1", redirect.Url);
    }

    [Fact]
    public async Task Unknown_customer_shows_the_api_error()
    {
        var api = new FakeApi
        {
            Statement = _ => Data.Problem<CustomerStatementDto>(HttpStatusCode.NotFound, "CUSTOMER_NOT_FOUND", "We couldn't find that customer. It may have been deleted.")
        };
        var page = Pages.With(new StatementPage(api) { Id = "nope" }, BusinessRole.Owner);
        await page.OnGetAsync(default);
        Assert.False(page.Loaded);
        Assert.False(page.NeedsUpgrade);
        Assert.Contains("couldn't find that customer", page.PageError);
        Assert.False(page.CanRetry);
    }
}

public class StatementRenderTests : IClassFixture<RenderTests.WebFactory>
{
    private readonly RenderTests.WebFactory _factory;

    public StatementRenderTests(RenderTests.WebFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string url, string role)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        using var response = await client.GetAsync(url);
        return (response.StatusCode, System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Statement_renders_lines_voided_closing_and_orders()
    {
        _factory.Api.Statement = _ => ApiResult<CustomerStatementDto>.Ok(Data.Statement());
        var (status, html) = await GetAsync("/Customers/Statement/c1", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Statement for Efua Mensah", html);
        Assert.Contains("Ama Stitches", html);
        Assert.Contains("+233 24 555 9999", html);
        Assert.Contains("Period: All time", html);
        Assert.Contains("Printed ", html);
        Assert.Contains("Order #ORD1 taken", html);
        Assert.Contains("Payment (Mobile Money)", html);
        Assert.Contains("Payment voided — not counted", html);
        Assert.Contains("nb-voided", html);
        Assert.Contains("Order #ORD2 cancelled", html);
        Assert.Contains("Opening balance", html);
        Assert.Contains("Closing balance", html);
        Assert.Contains("Balance owed GH₵ 200.00", html);
        Assert.Contains("GH₵ 200.00", html);
        Assert.Contains("Print statement", html);
        Assert.Contains("data-nb-print", html);
        Assert.Contains("Download PDF", html);
        Assert.Contains("handler=Pdf", html);
        Assert.Contains("Last 3 months", html);
        Assert.Contains("Thank you — Ama Stitches", html);
        Assert.DoesNotContain("onclick=", html);
    }

    [Fact]
    public async Task Owed_page_links_to_the_statement()
    {
        _factory.Api.Owed = _ => ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>.Ok(
            Data.OwedList([Data.OwedCustomer()]));
        _factory.Api.Subscription = () => ApiResult<NeedleBase.Application.Contracts.Licensing.SubscriptionStatusDto>.Ok(
            NeedleBase.Application.Contracts.Licensing.SubscriptionStatusDto.Unlocked with { CanOfficeTools = true });
        var (status, html) = await GetAsync("/Money/Owed", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Statement for Efua Mensah", html);
        Assert.Contains("/Customers/Statement/c1", html);
        Assert.Contains("Download CSV", html);
        Assert.Contains("handler=Csv", html);
    }

    [Fact]
    public async Task Starter_sees_the_upsell_not_the_statement()
    {
        _factory.Api.Statement = _ => Data.Problem<CustomerStatementDto>(HttpStatusCode.Forbidden, "OFFICE_TOOLS_NOT_ALLOWED");
        var (status, html) = await GetAsync("/Customers/Statement/c1", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Office tools aren't on your plan", html);
        Assert.Contains("come with the Workshop and Production plans", html);
        Assert.DoesNotContain("Order #ORD1 taken", html);
    }

    [Fact]
    public async Task Tailor_is_refused()
    {
        var (status, html) = await GetAsync("/Customers/Statement/c1", BusinessRole.Tailor);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(OwedRules.ForbiddenMessage, html);
    }
}
