using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Reports;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;
using ReportsIndex = NeedleBase.Web.Pages.Reports.IndexModel;
using ReportsRange = NeedleBase.Web.Pages.Reports.RangeModel;

namespace NeedleBase.Web.Tests;

/// <summary>Plan step 7b: Reports page model (role + plan gating, month handling) and rendered HTML.</summary>
public class ReportsPageModelTests
{
    [Theory]
    [InlineData(BusinessRole.Owner)]
    [InlineData(BusinessRole.Manager)]
    public async Task Owner_and_manager_load_the_report(string role)
    {
        var api = new FakeApi();
        var page = Pages.With(new ReportsIndex(api) { Month = " 2026-11 " }, role);
        var result = await page.OnGetAsync(default);
        Assert.IsType<PageResult>(result);
        Assert.True(page.Loaded);
        Assert.Contains("report:2026-11", api.Calls);
        Assert.Equal(300m, page.Report!.MoneyReceived);
        Assert.False(page.NeedsUpgrade);
    }

    [Fact]
    public async Task Tailor_makes_no_call()
    {
        var api = new FakeApi();
        var page = Pages.With(new ReportsIndex(api), BusinessRole.Tailor);
        await page.OnGetAsync(default);
        Assert.Empty(api.Calls);
        Assert.Equal(ReportRules.ForbiddenMessage, page.PageError);
        Assert.False(page.CanRetry);
    }

    [Fact]
    public async Task Starter_shows_upgrade_not_error()
    {
        var api = new FakeApi { MonthlyReport = _ => Data.Problem<MonthlyReportDto>(HttpStatusCode.Forbidden, ReportRules.NotAllowedCode, ReportRules.NotAllowedMessage) };
        var page = Pages.With(new ReportsIndex(api), BusinessRole.Owner);
        await page.OnGetAsync(default);
        Assert.True(page.NeedsUpgrade);
        Assert.Null(page.PageError);
        Assert.Null(page.Report);
    }

    [Fact]
    public async Task Bad_month_goes_back_to_this_month()
    {
        var api = new FakeApi { MonthlyReport = _ => Data.Problem<MonthlyReportDto>(HttpStatusCode.BadRequest, ReportRules.MonthInvalidCode, ReportRules.MonthInvalidMessage) };
        var page = Pages.With(new ReportsIndex(api) { Month = "2099-01" }, BusinessRole.Owner);
        var result = await page.OnGetAsync(default);
        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("/Reports/Index", redirect.PageName);
    }

    [Fact]
    public async Task Offline_and_session_end_states()
    {
        var offline = Pages.With(new ReportsIndex(new FakeApi { MonthlyReport = _ => ApiResult<MonthlyReportDto>.Offline() }), BusinessRole.Owner);
        await offline.OnGetAsync(default);
        Assert.True(offline.IsOffline);
        Assert.True(offline.CanRetry);

        var expired = Pages.With(new ReportsIndex(new FakeApi { MonthlyReport = _ => Data.Problem<MonthlyReportDto>(HttpStatusCode.Unauthorized) }), BusinessRole.Owner);
        Assert.IsType<LocalRedirectResult>(await expired.OnGetAsync(default));
    }

    [Fact]
    public async Task Last_quarter_preset_asks_for_those_dates()
    {
        var api = new FakeApi();
        var page = Pages.With(new ReportsRange(api) { Preset = ReportPresets.LastQuarter }, BusinessRole.Owner);
        await page.OnGetAsync(default);
        Assert.True(ReportPresets.TryResolve(
            ReportPresets.LastQuarter,
            NeedleBase.Application.Common.BusinessTime.Today(DateTimeOffset.UtcNow),
            out var from,
            out var to));
        var fromText = from.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var toText = to.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains($"range:{fromText}:{toText}", api.Calls);
        Assert.NotNull(page.Chart);
    }

    [Fact]
    public async Task Bad_dates_make_no_call()
    {
        var api = new FakeApi();
        var page = Pages.With(new ReportsRange(api) { From = "2026-12-10", To = "2026-12-01" }, BusinessRole.Owner);
        await page.OnGetAsync(default);
        Assert.Empty(api.Calls);
        Assert.Equal(ReportRules.RangeInvalidMessage, page.RangeError);
        Assert.Null(page.Report);
    }

    [Fact]
    public async Task Tailor_makes_no_range_call()
    {
        var api = new FakeApi();
        var page = Pages.With(new ReportsRange(api), BusinessRole.Tailor);
        await page.OnGetAsync(default);
        Assert.Empty(api.Calls);
        Assert.Equal(ReportRules.ForbiddenMessage, page.PageError);
    }

    [Fact]
    public async Task Starter_range_shows_upgrade()
    {
        var api = new FakeApi
        {
            RangeReport = (_, _) => Data.Problem<RangeReportDto>(HttpStatusCode.Forbidden, ReportRules.NotAllowedCode, ReportRules.NotAllowedMessage)
        };
        var page = Pages.With(new ReportsRange(api), BusinessRole.Owner);
        await page.OnGetAsync(default);
        Assert.True(page.NeedsUpgrade);
        Assert.Null(page.PageError);
        Assert.Null(page.Report);
    }

    [Fact]
    public async Task Pdf_and_pack_request_the_documents()
    {
        var api = new FakeApi();
        var page = Pages.With(new ReportsRange(api) { From = "2026-11-01", To = "2026-11-30" }, BusinessRole.Owner);
        Assert.IsType<FileContentResult>(await page.OnGetPdfAsync(default));
        Assert.IsType<FileContentResult>(await page.OnGetPackAsync(default));
        Assert.Contains("document:api/reports/range.pdf?from=2026-11-01&to=2026-11-30", api.Calls);
        Assert.Contains("document:api/reports/accountant-pack?from=2026-11-01&to=2026-11-30", api.Calls);
    }
}

public class ReportsProfitTests
{
    [Fact]
    public void Spent_change_and_loss_come_from_the_report()
    {
        var r = Data.Report() with { Spent = 450m, PreviousSpent = 100m, ExpenseCount = 2 };
        Assert.Equal("GH₵ 350.00 more than October 2026", ReportsIndex.SpentChange(r));
        Assert.True(r.IsLoss); // 300 in − 450 spent
        Assert.Equal("Loss", r.ProfitLabel);
        Assert.Equal(ReportRules.ProfitNote, r.ProfitNote);
        Assert.Equal("Same as October 2026", ReportsIndex.SpentChange(Data.Report()));
    }
}

public class ReportsRenderTests : IClassFixture<RenderTests.WebFactory>
{
    private readonly RenderTests.WebFactory _factory;

    public ReportsRenderTests(RenderTests.WebFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string url, string role)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        using var response = await client.GetAsync(url);
        // Decoded so money (GH₵) and apostrophes read as the user sees them.
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Owner_sees_numbers_nav_link_and_profit_note_without_inline_styles()
    {
        var (status, html) = await GetAsync("/Reports", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(">Reports</a>", html);
        Assert.Contains("November 2026 (so far)", html);
        Assert.Contains("GH₵ 300.00", html); // money in
        Assert.Contains("GH₵ 500.00", html); // orders taken value (cancelled excluded)
        Assert.Contains("GH₵ 200.00", html); // still owed
        Assert.Contains("GH₵ 150.00 more than October 2026", html);
        Assert.Contains("Mobile Money (1)", html);
        Assert.Contains(ReportRules.NoExpensesNote, html); // the fixture month has no expenses
        Assert.Contains("Spent by category", html);
        Assert.Contains("No expenses recorded this month.", html);
        Assert.Contains("href=\"/Expenses?month=2026-11\"", html);
        Assert.Contains(">Profit<", html);
        Assert.Contains("nb-report-bar", html);
        Assert.DoesNotContain("style=\"", html);
        Assert.DoesNotContain("Later", html); // current month: nothing after it
        Assert.Contains(
            $"max=\"{ReportRules.Key(ReportRules.FirstOfMonth(NeedleBase.Application.Common.BusinessTime.Today(DateTimeOffset.UtcNow)))}\"",
            html);
        Assert.Contains(">Month</a>", html);
        Assert.Contains(">Any period</a>", html);
    }

    [Fact]
    public async Task Any_period_shows_the_chart_the_garment_and_the_pack_link()
    {
        var (status, html) = await GetAsync("/Reports/Range", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("nb-range-chart", html);
        Assert.Contains("preserveAspectRatio=\"none\"", html);
        Assert.Contains("is-profit\" points=\"8,", html);
        Assert.Contains("See the numbers", html);
        Assert.Contains("What sells", html);
        Assert.Contains("Slit & kaba", html);
        Assert.Contains("Accountant pack (ZIP)", html);
        Assert.Contains("Download PDF", html);
        Assert.DoesNotContain("No payments, expenses or orders in this period.", html);
        Assert.DoesNotContain("style=\"", html);
    }

    [Fact]
    public async Task Empty_period_says_so()
    {
        var before = _factory.Api.RangeReport;
        try
        {
            _factory.Api.RangeReport = (from, to) =>
            {
                var start = DateOnly.Parse(from);
                var end = DateOnly.Parse(to);
                return ApiResult<RangeReportDto>.Ok(RangeReportCalculator.Build(start, end, [], []));
            };
            var (status, html) = await GetAsync("/Reports/Range", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains("No payments, expenses or orders in this period.", html);
        }
        finally
        {
            _factory.Api.RangeReport = before;
        }
    }

    [Fact]
    public async Task Tailor_has_no_reports_link_or_numbers()
    {
        var (_, dash) = await GetAsync("/Dashboard", BusinessRole.Tailor);
        Assert.DoesNotContain(">Reports</a>", dash);
        var (status, html) = await GetAsync("/Reports", BusinessRole.Tailor);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(ReportRules.ForbiddenMessage, html);
        Assert.DoesNotContain("GH₵", html);
    }

    [Fact]
    public async Task Starter_owner_gets_upgrade_prompt_manager_is_told_to_ask_owner()
    {
        var before = _factory.Api.MonthlyReport;
        try
        {
            _factory.Api.MonthlyReport = _ => Data.Problem<MonthlyReportDto>(HttpStatusCode.Forbidden, ReportRules.NotAllowedCode, ReportRules.NotAllowedMessage);
            var (_, owner) = await GetAsync("/Reports", BusinessRole.Owner);
            Assert.Contains("Monthly reports aren't on your plan", owner);
            Assert.Contains("href=\"/Settings/License\"", owner);
            Assert.DoesNotContain("alert-danger", owner);
            var (_, manager) = await GetAsync("/Reports", BusinessRole.Manager);
            Assert.Contains("Ask the shop owner", manager);
        }
        finally
        {
            _factory.Api.MonthlyReport = before;
        }
    }
}
