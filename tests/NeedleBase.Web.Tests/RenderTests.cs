using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>Renders the real Razor pages (layout, partials, role-aware nav) against an in-memory Api. No network, no data.</summary>
public class RenderTests : IClassFixture<RenderTests.WebFactory>
{
    public sealed class WebFactory : WebApplicationFactory<Program>
    {
        public FakeApi Api { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Api:BaseUrl", "http://127.0.0.1:1/");
            builder.ConfigureLogging(l => l.ClearProviders());
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<INeedleBaseApi>();
                services.AddSingleton<INeedleBaseApi>(Api);
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAuth>(TestAuth.SchemeName, _ => { });
                services.PostConfigure<AuthenticationOptions>(o =>
                {
                    o.DefaultScheme = TestAuth.SchemeName;
                    o.DefaultAuthenticateScheme = TestAuth.SchemeName;
                    o.DefaultChallengeScheme = TestAuth.SchemeName;
                });
            });
        }
    }

    private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e)
        : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        public const string SchemeName = "Test";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Role", out var role))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Name, "ama@test.invalid"),
                new Claim(ClaimTypes.Role, role.ToString()), new Claim("BusinessName", "Test Stitches"),
                new Claim("FirstName", "Ama"), new Claim("Surname", "Owusu"), new Claim("AccessToken", "x")
            };
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName)));
        }
    }

    private readonly WebFactory _factory;

    public RenderTests(WebFactory factory)
    {
        _factory = factory;
        factory.Api.Orders = q => ApiResult<PaginatedResponse<OrderListItemDto>>.Ok(Data.Page<OrderListItemDto>(
            q.Status is null or "open" or "Sewing" ? [Data.Item("o1", "Sewing", "u2")] : []));
        factory.Api.Staff = () => ApiResult<IReadOnlyList<StaffNameDto>>.Ok([new StaffNameDto("u2", "Kofi Boateng", "Tailor")]);
        factory.Api.Payments = () => ApiResult<PaginatedResponse<PaymentListItemDto>>.Ok(Data.Page<PaymentListItemDto>(
            [new PaymentListItemDto("p1", "o1", "ORD-1", "c1", "Ama Mensah", 1234.5m, PaymentMethod.MoMo, Data.Modified, false, Data.Modified)]));
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string url, string role)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        using var response = await client.GetAsync(url);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task New_order_form_posts_to_clean_url_so_mode_switch_cannot_hijack_save()
    {
        // The form mixes handler buttons (Mode/Find/AddLine) with the default Save submit.
        // Without an explicit action it would post to the current URL — after a mode switch
        // that URL carries ?handler=Mode and the save would be swallowed by the Mode handler.
        // (Found by journey J8b: the plain form also rendered without an antiforgery token,
        // so a real browser submit got the friendly 400. asp-page fixes both.)
        var (status, html) = await GetAsync("/Orders/New", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("action=\"/Orders/New\"", html);
        var formStart = html.IndexOf("id=\"order-form\"", StringComparison.Ordinal);
        Assert.True(formStart >= 0, "order form not rendered");
        var formEnd = html.IndexOf("</form>", formStart, StringComparison.Ordinal);
        Assert.Contains("__RequestVerificationToken", html[formStart..formEnd]);
    }

    [Fact]
    public async Task Posting_the_mode_switch_sticks_and_stays_submittable()
    {
        // End-to-end through the real pipeline (antiforgery included): GET the form,
        // switch to "New customer" exactly as a browser would, and check the re-rendered
        // form still carries its token and now posts back CustomerMode=new. (J8b found
        // both the missing token and the ModelState echo that reset the hidden field.)
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", BusinessRole.Owner);
        using var getResponse = await client.GetAsync("/Orders/New");
        var html = await getResponse.Content.ReadAsStringAsync();
        var token = System.Text.RegularExpressions.Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(token), "no antiforgery token on the page");

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["CustomerMode"] = "pick",
            ["__RequestVerificationToken"] = token
        });
        using var response = await client.PostAsync("/Orders/New?handler=Mode&mode=new", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var switched = await response.Content.ReadAsStringAsync();
        Assert.Contains("name=\"NewCustomerName\"", switched);
        Assert.Matches("name=\"CustomerMode\"[^>]*value=\"new\"", switched);
        var formStart = switched.IndexOf("id=\"order-form\"", StringComparison.Ordinal);
        var formEnd = switched.IndexOf("</form>", formStart, StringComparison.Ordinal);
        Assert.Contains("__RequestVerificationToken", switched[formStart..formEnd]);
    }

    [Theory]
    [InlineData("/Orders/New")]
    [InlineData("/Orders/Details/o1")]
    [InlineData("/Customers/New")]
    [InlineData("/Customers/Details/c1")]
    [InlineData("/Payments/Record?orderId=o1")]
    [InlineData("/Payments/Void?paymentId=p1&orderId=o1")]
    [InlineData("/Expenses/Create")]
    [InlineData("/Settings/License")]
    [InlineData("/Customers/Import")]
    public async Task Every_post_form_carries_an_antiforgery_token(string url)
    {
        // A post form rendered without its token fails only in a real browser (400);
        // page-model tests and GET-only checks can't see it — assert it in the HTML.
        var (status, html) = await GetAsync(url, BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        var i = 0;
        var forms = 0;
        while ((i = html.IndexOf("<form", i, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var tagEnd = html.IndexOf('>', i);
            var tag = html[i..tagEnd];
            if (tag.Contains("method=\"post\"", StringComparison.OrdinalIgnoreCase))
            {
                forms++;
                var end = html.IndexOf("</form>", tagEnd, StringComparison.Ordinal);
                Assert.True(end > tagEnd, $"unclosed form on {url}");
                Assert.Contains("__RequestVerificationToken", html[tagEnd..end]);
            }
            i = tagEnd;
        }
        Assert.True(forms >= 1, $"expected at least the shell logout form on {url}, found {forms}");
    }

    [Fact]
    public async Task Orders_page_renders_the_o2_filter_controls()
    {
        var (status, html) = await GetAsync("/Orders", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("name=\"status\"", html);
        Assert.Contains("value=\"Sewing\"", html);
        Assert.Contains("name=\"dueFrom\"", html);
        Assert.Contains("name=\"createdTo\"", html);
        Assert.Contains("name=\"minTotal\"", html);
        Assert.Contains("name=\"hasBalance\"", html);
        Assert.Contains("name=\"overdue\"", html);
        Assert.Contains("name=\"sort\"", html);
        Assert.Contains("Apply filters", html);
        Assert.Contains("More filters", html);
        Assert.Contains("class=\"nb-filters__more\"", html);
        Assert.DoesNotContain("class=\"nb-filters__more\" open", html);
        Assert.Contains(">Assigned</th>", html);
        Assert.Contains("New order", html);
        Assert.Contains("Download CSV", html);
        Assert.Contains("handler=Csv", html);
        Assert.True(html.IndexOf("handler=Csv", StringComparison.Ordinal) < html.IndexOf("id=\"order-bulk\"", StringComparison.Ordinal));

        // Workshop office tools (the render shop is unlimited): tick boxes and a bulk bar, with its own token.
        Assert.Contains("id=\"order-bulk\"", html);
        Assert.Contains("Change status", html);
        Assert.Contains("data-bulk-id", html);
        Assert.Contains("/js/order-bulk", html);
        var bulkStart = html.IndexOf("id=\"order-bulk\"", StringComparison.Ordinal);
        var bulkEnd = html.IndexOf("</form>", bulkStart, StringComparison.Ordinal);
        Assert.Contains("__RequestVerificationToken", html[bulkStart..bulkEnd]);
        // The table sits inside this form. nb-no-print on the form would hide it when printing
        // (print.css sets .nb-no-print { display: none }). Only the toolbar opts out.
        var formTagEnd = html.IndexOf('>', bulkStart);
        Assert.DoesNotContain("nb-no-print", html[bulkStart..formTagEnd]);
        Assert.Contains("nb-print-clean", html[bulkStart..bulkEnd]);
        var bar = html.IndexOf("data-bulk-count", bulkStart, StringComparison.Ordinal);
        Assert.Contains("nb-no-print", html[formTagEnd..bar]);

        // Tailors never see the money filter or the bulk bar. The CSV link stays (no Paid or Balance columns).
        var (_, tailorHtml) = await GetAsync("/Orders", BusinessRole.Tailor);
        Assert.DoesNotContain("name=\"hasBalance\"", tailorHtml);
        Assert.DoesNotContain("id=\"order-bulk\"", tailorHtml);
        Assert.DoesNotContain("data-bulk-id", tailorHtml);
        Assert.Contains("Download CSV", tailorHtml);
        Assert.Contains("handler=Csv", tailorHtml);
    }

    [Fact]
    public async Task Orders_query_string_binds_the_o2_filters()
    {
        // Through the real pipeline: repeated status values, the overdue flag and a due date
        // in the URL must reach the Api query (a binding-name mismatch would drop them silently).
        var (status, html) = await GetAsync("/Orders?status=New&status=Sewing&overdue=true&dueFrom=2026-12-01", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("class=\"nb-filters__more\" open", html);
        var q = _factory.Api.OrderQueries.Last();
        Assert.Equal("New,Sewing", q.Status);
        Assert.True(q.Overdue);
        Assert.Equal("2026-12-01", q.DueFrom);
    }

    [Fact]
    public async Task Customer_list_renders_sort_and_hides_money_from_a_tailor()
    {
        var previous = _factory.Api.Customers;
        _factory.Api.Customers = () => ApiResult<PaginatedResponse<NeedleBase.Application.Contracts.Customers.CustomerListItemDto>>.Ok(
            Data.Page([new NeedleBase.Application.Contracts.Customers.CustomerListItemDto("c1", "Efua Mensah", "+233245550123", Data.Modified, LastVisitDate: new DateOnly(2026, 12, 1), OrderCount: 2, Owes: 150m, IsRegular: true)]));
        try
        {
            var (ownerStatus, owner) = await GetAsync("/Customers?owes=true", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, ownerStatus);
            Assert.Contains("name=\"sort\"", owner);
            Assert.Contains("Amount spent", owner);
            Assert.Contains("Amount owed", owner);
            Assert.Contains(">Owes money<", owner);
            Assert.Contains(">Has an active order<", owner);
            Assert.Contains("class=\"nb-filters__more\" open", owner);
            Assert.Contains("/Customers/Details/c1", owner);
            Assert.Contains("/Customers/Insights", owner);
            Assert.Contains(">Regulars<", owner);
            Assert.Contains("/Customers/Import", owner);
            Assert.Contains(">Import<", owner);
            Assert.Contains("01 Dec 2026", owner);
            Assert.Contains(">Regular<", owner);
            Assert.Contains("150.00", WebUtility.HtmlDecode(owner));

            var (tailorStatus, tailor) = await GetAsync("/Customers?sort=spend&owes=true", BusinessRole.Tailor);
            Assert.Equal(HttpStatusCode.OK, tailorStatus);
            Assert.Contains("Last visit", tailor);
            Assert.DoesNotContain("Owes money", tailor);
            Assert.DoesNotContain("/Customers/Insights", tailor);
            Assert.DoesNotContain(">Regulars<", tailor);
            Assert.DoesNotContain("/Customers/Import", tailor);
            Assert.DoesNotContain(">Import<", tailor);
            Assert.DoesNotContain("Amount spent", tailor);
            Assert.DoesNotContain("Amount owed", tailor);
            Assert.Contains(">Regular<", tailor);
            Assert.DoesNotContain("GH₵", WebUtility.HtmlDecode(tailor));
            Assert.DoesNotContain("150.00", tailor);
        }
        finally
        {
            _factory.Api.Customers = previous;
        }
    }

    [Fact]
    public async Task Customer_page_renders_figures_for_an_owner_and_hides_them_from_a_tailor()
    {
        var (ownerStatus, owner) = await GetAsync("/Customers/Details/c1", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, ownerStatus);
        Assert.Contains("Customer since", owner);
        Assert.Contains("Last visit 01 Dec 2026", owner);
        Assert.Contains("Spent with you", owner);
        Assert.Contains("Owes ", owner);
        Assert.Contains("150.00", WebUtility.HtmlDecode(owner));
        Assert.Contains(">Statement<", owner);
        Assert.Contains(">Record payment<", owner);
        Assert.Contains("/Payments/Record?orderId=o1", owner);
        Assert.Contains(">New order<", owner);
        Assert.Contains(">Edit customer<", owner);
        Assert.Contains("WhatsApp messages: not agreed", owner);
        Assert.Contains("Email updates: not agreed", owner);
        Assert.Contains("Taken in the app.", owner);
        Assert.Contains("Kaba and slit", owner);
        Assert.Contains("nb-customer", owner);

        var (tailorStatus, tailor) = await GetAsync("/Customers/Details/c1", BusinessRole.Tailor);
        Assert.Equal(HttpStatusCode.OK, tailorStatus);
        Assert.Contains("Efua Mensah", tailor);
        Assert.Contains("#ABCD1234", tailor);
        Assert.DoesNotContain("Spent with you", tailor);
        Assert.DoesNotContain("Statement", tailor);
        Assert.DoesNotContain("Record payment", tailor);
        Assert.DoesNotContain("efua@example.test", tailor);
        Assert.DoesNotContain("GH₵", WebUtility.HtmlDecode(tailor));
        Assert.DoesNotContain("150.00", tailor);
    }

    [Fact]
    public async Task Import_page_renders_for_an_owner_and_refuses_a_tailor()
    {
        var (ownerStatus, owner) = await GetAsync("/Customers/Import", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, ownerStatus);
        Assert.Contains("<h1 class=\"nb-page-title mb-0\">Import customers</h1>", owner);
        Assert.Contains("Step 1 of 4: Upload", owner);
        Assert.Contains("Download the template", owner);
        Assert.Contains("name and phone are needed", owner);
        Assert.Contains("enctype=\"multipart/form-data\"", owner);
        Assert.Contains("Back to customers", owner);

        var (tailorStatus, tailor) = await GetAsync("/Customers/Import", BusinessRole.Tailor);
        Assert.Equal(HttpStatusCode.OK, tailorStatus);
        Assert.Contains("Only the owner or a manager can import customers.", tailor);
        Assert.DoesNotContain("multipart/form-data", tailor);
        Assert.DoesNotContain("Download the template", tailor);
    }

    [Fact]
    public async Task Regulars_page_renders_for_an_owner_and_refuses_a_tailor()
    {
        var (ownerStatus, owner) = await GetAsync("/Customers/Insights", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, ownerStatus);
        Assert.Contains("<h1 class=\"nb-page-title mb-0\">Regulars</h1>", owner);
        Assert.Contains("No regulars yet", owner);
        Assert.Contains("Not seen lately", owner);
        Assert.Contains("Back to customers", owner);
        Assert.DoesNotContain("Download CSV", owner);

        var (lapsedStatus, lapsed) = await GetAsync("/Customers/Insights?kind=lapsed&days=30", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, lapsedStatus);
        Assert.Contains("Everyone has been back in the last 90 days.", lapsed);
        Assert.Contains("name=\"days\"", lapsed);
        Assert.Contains(">Apply<", lapsed);

        var (tailorStatus, tailor) = await GetAsync("/Customers/Insights", BusinessRole.Tailor);
        Assert.Equal(HttpStatusCode.OK, tailorStatus);
        Assert.Contains("Only the owner or a manager can see regulars.", tailor);
        Assert.DoesNotContain("Not seen lately", tailor);
        Assert.DoesNotContain("Office tools aren't on your plan", tailor);

        var previous = _factory.Api.CustomerSummary;
        _factory.Api.CustomerSummary = id => ApiResult<NeedleBase.Application.Contracts.Customers.CustomerSummaryDto>.Ok(
            Data.CustomerSummary(id) with { IsRegular = true });
        try
        {
            var (detailStatus, detail) = await GetAsync("/Customers/Details/c1", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, detailStatus);
            Assert.Contains(">Regular<", detail);
        }
        finally
        {
            _factory.Api.CustomerSummary = previous;
        }
    }

    [Fact]
    public async Task Orders_owed_and_payments_link_to_the_customer_page()
    {
        var previous = _factory.Api.Owed;
        _factory.Api.Owed = _ => ApiResult<NeedleBase.Application.Contracts.Owed.OwedListResponse>.Ok(
            Data.OwedList([Data.OwedCustomer()]));
        try
        {
            var (orderStatus, order) = await GetAsync("/Orders/Details/o1", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, orderStatus);
            Assert.Contains("/Customers/Details/c1", order);
            Assert.Contains(">View customer<", order);

            var (owedStatus, owed) = await GetAsync("/Money/Owed", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, owedStatus);
            Assert.Contains("/Customers/Details/c1", owed);

            var (payStatus, payments) = await GetAsync("/Payments", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, payStatus);
            Assert.Contains("/Customers/Details/c1\">Ama Mensah<", payments);
        }
        finally
        {
            _factory.Api.Owed = previous;
        }
    }

    [Fact]
    public async Task Signed_in_home_redirects_to_dashboard()
    {
        var (status, _) = await GetAsync("/", BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.Redirect, status);
    }

    [Theory]
    [InlineData("/Dashboard")]
    [InlineData("/Production")]
    [InlineData("/Orders")]
    [InlineData("/Orders?status=open&search=ama&p=2")]
    [InlineData("/Orders/Details/o1")]
    [InlineData("/Orders/New")]
    [InlineData("/Payments/Record")]
    [InlineData("/Payments/Record?orderId=o1")]
    [InlineData("/Payments/Void")]
    [InlineData("/Payments/Void?paymentId=p1&orderId=o1")]
    [InlineData("/Customers")]
    [InlineData("/Customers/New")]
    [InlineData("/Customers/Details/c1")]
    [InlineData("/Payments")]
    public async Task Owner_pages_render_with_shell(string url)
    {
        var (status, html) = await GetAsync(url, BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("nb-sidebar", html);
        Assert.Contains("Test Stitches", html);
        Assert.Contains(">Payments</a>", html);
        Assert.Contains("Privacy Policy", html);
        Assert.DoesNotContain("notification", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(">Staff</a>", html);
    }

    [Fact]
    public async Task License_banner_owner_only_task_shows_to_owner_not_tailor_and_link_is_owner_only()
    {
        var cache = _factory.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
        var before = _factory.Api.Subscription;
        try
        {
            _factory.Api.Subscription = () => ApiResult<NeedleBase.Application.Contracts.Licensing.SubscriptionStatusDto>.Ok(new()
            {
                State = NeedleBase.Application.Licensing.SubscriptionStates.NotAttached, OwnerOnly = true,
                Message = "Add your NeedleBase license key to keep using the shop."
            });
            cache.Remove("nb-sub:u1");
            var (_, owner) = await GetAsync("/Dashboard", BusinessRole.Owner);
            Assert.Contains("nb-license-banner", owner);
            Assert.Contains("/Settings/License", owner);
            Assert.Contains("Open the Licence page", owner);
            Assert.DoesNotContain(">License<", owner); // nav shows UK "Licence"; the route stays /Settings/License
            var (_, tailor) = await GetAsync("/Dashboard", BusinessRole.Tailor);
            Assert.DoesNotContain("nb-license-banner", tailor);
            Assert.DoesNotContain("/Settings/License", tailor);
            var (status, page) = await GetAsync("/Settings/License", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains("Add your licence key", page);
            Assert.Contains("<h1 class=\"nb-page-title\">Licence</h1>", page);
            Assert.Contains("href=\"/#pricing\"", page); // no key yet: See plans
        }
        finally
        {
            _factory.Api.Subscription = before;
            cache.Remove("nb-sub:u1");
        }
    }

    [Fact]
    public async Task Tailor_has_no_staff_link()
    {
        var (_, html) = await GetAsync("/Dashboard", BusinessRole.Tailor);
        Assert.DoesNotContain(">Staff</a>", html);
    }

    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/ForgotPassword")]
    [InlineData("/Account/ResetPassword?email=ama%40shop.gh&sent=true")]
    public async Task Password_reset_pages_render_without_inline_styles_and_no_forgot_link_when_email_is_off(string url)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var response = await client.GetAsync(url);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("style=\"", html);
        Assert.DoesNotContain("Forgot password?", html); // the test Api is unreachable, so email counts as off
    }

    [Theory]
    [InlineData("/Staff")]
    [InlineData("/Profile/Password")]
    public async Task Staff_and_password_pages_render(string url)
    {
        var (status, html) = await GetAsync(url, BusinessRole.Owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("nb-sidebar", html);
        Assert.DoesNotContain("style=\"", html);
    }

    [Fact]
    public async Task Team_overview_renders_for_owner_and_refuses_a_tailor()
    {
        var previousNow = _factory.Api.StaffNow;
        _factory.Api.StaffNow = () => ApiResult<StaffNowOverviewDto>.Ok(new StaffNowOverviewDto(
        [
            new StaffNowPersonDto(null, "Unassigned", string.Empty, 1, 2, 0, 1, new DateOnly(2026, 12, 10)),
            new StaffNowPersonDto("u2", "Kofi Boateng", BusinessRole.Tailor, 2, 10, 1, 1, new DateOnly(2026, 12, 9), IsBusy: true)
        ], JustYou: false, AveragePieces: 6));
        try
        {
            var (ownerStatus, owner) = await GetAsync("/Staff/Overview", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, ownerStatus);
            var ownerText = WebUtility.HtmlDecode(owner);
            Assert.Contains("<h1 class=\"nb-page-title mb-0\">Team overview</h1>", owner);
            Assert.Contains("Right now", owner);
            Assert.Contains("Who can do what", owner);
            Assert.Contains("Back to staff", owner);
            Assert.Contains("Kofi Boateng", owner);
            Assert.Contains("Unassigned", owner);
            Assert.Contains("nb-team-cards", owner);
            Assert.Contains("nb-team-balance", owner);
            Assert.Contains(">Workload<", owner);
            Assert.Contains("Team average: 6 pieces.", ownerText);
            Assert.Contains("More than one and a half times the team's average.", ownerText);
            Assert.Contains(">Busy<", owner);
            Assert.Contains("Reassign…", ownerText);
            Assert.Contains("nb-team-bar", owner);
            Assert.Contains("assigned=u2", owner);
            Assert.Contains("assigned=unassigned", owner);
            Assert.DoesNotContain("style=\"", owner);

            var (staffStatus, staff) = await GetAsync("/Staff", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, staffStatus);
            Assert.Contains("/Staff/Overview", staff);
            Assert.Contains(">Team overview<", staff);

            var (permStatus, perm) = await GetAsync("/Staff/Overview?view=permissions", BusinessRole.Owner);
            Assert.Equal(HttpStatusCode.OK, permStatus);
            Assert.Contains("Invite people and change roles", perm);
            Assert.Contains(">Owner<", perm);

            var previousFinished = _factory.Api.StaffFinished;
            _factory.Api.StaffFinished = (from, to) => ApiResult<StaffFinishedOverviewDto>.Ok(new StaffFinishedOverviewDto(
            [
                new StaffFinishedPersonDto("u2", "Kofi Boateng", BusinessRole.Tailor, false, 2, 1, 3, 1, 2, 4.5),
                new StaffFinishedPersonDto("u3", "Akua Mensah", BusinessRole.Tailor, true, 1, 1, 1, 1, 1, 2)
            ], from, to, new DateOnly(2026, 10, 22)));
            try
            {
                var (finishedStatus, finished) = await GetAsync("/Staff/Overview?view=finished", BusinessRole.Owner);
                Assert.Equal(HttpStatusCode.OK, finishedStatus);
                Assert.Contains("Download CSV", finished);
                Assert.Contains("Kofi Boateng", finished);
                Assert.Contains("(no longer on the team)", finished);
                Assert.Contains("Counts orders by the person they were assigned to when they became Ready.", finished);
                Assert.Contains("Figures start from 22 Oct 2026.", finished);
                Assert.Contains("name=\"preset\"", finished);
                Assert.Contains("nb-print-clean", finished);
                Assert.Contains("nb-section-title", finished);
                Assert.DoesNotContain("Finished figures come next", finished);
            }
            finally
            {
                _factory.Api.StaffFinished = previousFinished;
            }

            var previousSub = _factory.Api.Subscription;
            var cache = _factory.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
            _factory.Api.Subscription = () => ApiResult<NeedleBase.Application.Contracts.Licensing.SubscriptionStatusDto>.Ok(new()
            {
                State = NeedleBase.Application.Licensing.SubscriptionStates.Active,
                PlanCode = NeedleBase.Application.Licensing.PlanCodes.Starter,
                PlanDisplayName = "Starter",
                CanOfficeTools = false
            });
            try
            {
                cache.Remove("nb-sub:u1");
                var (starterStatus, starter) = await GetAsync("/Staff/Overview?view=finished", BusinessRole.Owner);
                Assert.Equal(HttpStatusCode.OK, starterStatus);
                var starterText = WebUtility.HtmlDecode(starter);
                Assert.Contains("Office tools aren't on your plan", starterText);
                Assert.DoesNotContain("Download CSV", starterText);

                var (starterNowStatus, starterNow) = await GetAsync("/Staff/Overview", BusinessRole.Owner);
                Assert.Equal(HttpStatusCode.OK, starterNowStatus);
                Assert.Contains("nb-team-cards", starterNow);
                Assert.DoesNotContain("nb-team-balance", starterNow);
                Assert.DoesNotContain(">Workload<", starterNow);
                Assert.DoesNotContain(">Reassign…<", starterNow);
            }
            finally
            {
                _factory.Api.Subscription = previousSub;
                cache.Remove("nb-sub:u1");
            }

            var (tailorStatus, tailor) = await GetAsync("/Staff/Overview", BusinessRole.Tailor);
            Assert.Equal(HttpStatusCode.OK, tailorStatus);
            Assert.Contains("Only the owner or a manager can see the team overview.", tailor);
            Assert.DoesNotContain("Who can do what", tailor);
            Assert.DoesNotContain("nb-team-cards", tailor);
        }
        finally
        {
            _factory.Api.StaffNow = previousNow;
        }
    }

    [Theory]
    [InlineData("/Dashboard")]
    [InlineData("/Production")]
    [InlineData("/Orders/Details/o1")]
    public async Task Tailor_sees_no_payments_anywhere(string url)
    {
        var (status, html) = await GetAsync(url, BusinessRole.Tailor);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain(">Payments</a>", html);
        Assert.DoesNotContain("Received", html);
        Assert.DoesNotContain("Balance", html);
        Assert.DoesNotContain("Outstanding", html);
        Assert.DoesNotContain("Left to collect", html);
        Assert.DoesNotContain("Recent payments", html);
        Assert.DoesNotContain("nb-hero", html);
    }

    [Fact]
    public async Task Board_shows_assignee_and_columns()
    {
        var (_, html) = await GetAsync("/Production?show=all", BusinessRole.Owner);
        Assert.Contains("Kofi Boateng", html);
        foreach (var col in new[] { "New", "Cutting", "Sewing", "Fitting", "Ready" })
        {
            Assert.Contains(col, html);
        }
    }

    [Fact]
    public async Task Payments_render_in_cedis()
    {
        var (_, html) = await GetAsync("/Payments", BusinessRole.Manager);
        Assert.Contains(Money.Format(1234.5m), WebUtility.HtmlDecode(html));
    }

    [Fact]
    public async Task Signed_in_pages_are_not_cached_but_css_is()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", BusinessRole.Owner);
        using var page = await client.GetAsync("/Orders");
        Assert.Contains("no-store", page.Headers.CacheControl!.ToString());
        using var css = await client.GetAsync("/css/site.css");
        Assert.DoesNotContain("no-store", css.Headers.CacheControl?.ToString() ?? string.Empty);
    }

    [Fact]
    public async Task Expired_antiforgery_post_shows_friendly_page()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Role", BusinessRole.Owner);
        using var r = await client.PostAsync("/Orders/Details/o1?handler=Status",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["NewStatus"] = "Ready" }));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("That form has expired", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Board_see_all_keeps_mine_filter()
    {
        _factory.Api.Orders = q => ApiResult<PaginatedResponse<OrderListItemDto>>.Ok(Data.Page<OrderListItemDto>([Data.Item("o1", q.Status ?? "New")], total: 40, size: 30));
        var (_, html) = await GetAsync("/Production?show=me", BusinessRole.Tailor);
        Assert.Contains("assigned=me", WebUtility.HtmlDecode(html));
    }

    [Fact]
    public async Task Board_shows_pieces_and_fitting()
    {
        var previous = _factory.Api.Orders;
        _factory.Api.Orders = _ => ApiResult<PaginatedResponse<OrderListItemDto>>.Ok(Data.Page<OrderListItemDto>(
            [Data.Item("o1", "Sewing") with { Pieces = 2, FittingDate = new DateOnly(2026, 12, 8) }]));
        try
        {
            var (_, html) = await GetAsync("/Production?show=all", BusinessRole.Owner);
            Assert.Contains("2 pieces", html);
            Assert.Contains("Fitting 08 Dec 2026", html);
            Assert.Contains("New order", html);
        }
        finally
        {
            _factory.Api.Orders = previous;
        }
    }

    [Fact]
    public async Task Calendar_upsell_workload_and_job_sheet()
    {
        var previous = _factory.Api.Calendar;
        _factory.Api.Calendar = (_, _, _) => Data.Problem<NeedleBase.Application.Contracts.Production.ProductionCalendarDto>(
            HttpStatusCode.Forbidden, NeedleBase.Application.Licensing.OfficeToolsRules.NotAllowedCode);
        try
        {
            var (_, upsell) = await GetAsync("/Production/Calendar", BusinessRole.Owner);
            Assert.Contains("Calendar, workload and job sheets come with the Workshop plan.", upsell);
        }
        finally
        {
            _factory.Api.Calendar = previous;
        }

        var (_, legend) = await GetAsync("/Production/Calendar", BusinessRole.Owner);
        Assert.Contains("Due, Fitting, Overdue", legend);
        Assert.Contains("This week's job sheets", legend);

        var previousWorkload = _factory.Api.Workload;
        var start = new DateOnly(2026, 12, 7);
        _factory.Api.Workload = (_, days) => ApiResult<NeedleBase.Application.Contracts.Production.ProductionWorkloadDto>.Ok(
            new(start, days, 5,
            [
                new("u1", "Kofi", [new(start, 2, 6, true)], 0, 0)
            ]));
        try
        {
            var (_, workload) = await GetAsync("/Production/Workload?from=2026-12-07", BusinessRole.Owner);
            Assert.Contains("Busy", workload);
            Assert.Contains("Kofi", workload);
        }
        finally
        {
            _factory.Api.Workload = previousWorkload;
        }

        var (_, tailor) = await GetAsync("/Production/Workload", BusinessRole.Tailor);
        Assert.Contains("Only the owner or a manager can see the workload.", tailor);

        var (_, sheet) = await GetAsync("/Orders/JobSheet/o1", BusinessRole.Owner);
        var text = WebUtility.HtmlDecode(sheet);
        Assert.Contains("Job sheet · Order #ABCD1234", text);
        Assert.Contains("Customer: Efua", text);
        Assert.Contains("Bust: 92 cm", text);
        Assert.Contains("Measurements (cm)", text);
        Assert.DoesNotContain("GH₵", text);
        Assert.DoesNotContain("+233", text);
        Assert.DoesNotContain("245550123", text);
    }

    [Fact]
    public async Task Customer_names_are_html_encoded()
    {
        _factory.Api.Orders = _ => ApiResult<PaginatedResponse<OrderListItemDto>>.Ok(Data.Page<OrderListItemDto>(
            [Data.Item("o1") with { CustomerName = "<script>alert(1)</script>" }]));
        var (_, html) = await GetAsync("/Orders", BusinessRole.Owner);
        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public async Task Details_shows_spaced_phone_and_opens_the_customer_page()
    {
        var (_, html) = await GetAsync("/Orders/Details/o1", BusinessRole.Owner);
        Assert.Contains("&#x2B;233 24 555 0123", html); // code-gaps G15b (Razor encodes "+")
        Assert.Contains("/Customers/Details/c1", html);
    }

    [Fact]
    public async Task Details_has_antiforgery_and_base_modified()
    {
        var (_, html) = await GetAsync("/Orders/Details/o1", BusinessRole.Tailor);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.Contains("name=\"BaseModified\"", html);
    }

    private static NeedleBase.Application.Contracts.Audit.AuditEventDto Activity(string action, string summary) =>
        new("e1", Data.Modified, "u2", "Kofi Boateng", "Manager", action, "order", "o1", "o1", "c1", summary,
            [new NeedleBase.Application.Contracts.Audit.AuditChangeDto("Status", "New", "Cutting")], "web", null, null, null);

    [Fact]
    public async Task Activity_page_lists_entries_with_filters_and_nav_for_managers()
    {
        _factory.Api.Activity = _ => ApiResult<PaginatedResponse<NeedleBase.Application.Contracts.Audit.AuditEventDto>>.Ok(
            Data.Page([Activity("order.status_changed", "Order #ORD-1: New → Cutting")]));
        var (status, html) = await GetAsync("/Activity?kind=order.", BusinessRole.Manager);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Order #ORD-1: New", html);
        Assert.Contains("Kofi Boateng (Manager)", html);
        Assert.Contains("20 Oct 2026, 09:30", html); // Accra time
        Assert.Contains("<summary>Details</summary>", html);
        Assert.Contains("href=\"/Activity\"", html); // nav link
        Assert.Contains("<label for=\"who\"", html);
        Assert.Contains(">status</th>", html); // plain field labels
    }

    [Fact]
    public async Task Activity_keeps_a_former_members_filter_visible()
    {
        _factory.Api.Activity = _ => ApiResult<PaginatedResponse<NeedleBase.Application.Contracts.Audit.AuditEventDto>>.Ok(
            Data.Page<NeedleBase.Application.Contracts.Audit.AuditEventDto>([]));
        var (_, html) = await GetAsync("/Activity?who=gone-user", BusinessRole.Owner);
        Assert.Contains("value=\"gone-user\" selected", html);
        Assert.Contains("Nothing matches these filters.", html);
    }

    [Fact]
    public async Task Activity_is_hidden_from_tailors()
    {
        var (_, html) = await GetAsync("/Activity", BusinessRole.Tailor);
        Assert.Contains("only shown to the owner and managers", html);
        Assert.DoesNotContain(">Activity</a>", html); // no nav link
    }

    [Fact]
    public async Task Access_denied_has_no_pointless_try_again()
    {
        var (_, html) = await GetAsync("/Payments", BusinessRole.Tailor);
        Assert.Contains("only shown to the owner and managers", html);
        Assert.DoesNotContain("Try again", html);
    }

    [Theory]
    [InlineData("/Dashboard")]
    [InlineData("/Orders")]
    [InlineData("/Orders/Details/o1")]
    public async Task Shell_has_accessible_drawer_and_no_inline_styles_or_bootstrap_js(string url)
    {
        var (_, html) = await GetAsync(url, BusinessRole.Owner);
        Assert.Contains("id=\"nb-drawer\"", html);
        Assert.Contains("aria-controls=\"nb-drawer\"", html);
        Assert.Contains("aria-expanded=\"false\"", html);
        Assert.Contains("href=\"#nb-drawer\"", html); // works without JS (:target)
        Assert.DoesNotContain("style=\"", html);       // CSP: style-src 'self'
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("bootstrap.bundle", html);
        Assert.DoesNotContain("data-bs-", html);
        Assert.Contains("rel=\"apple-touch-icon\"", html);
        Assert.DoesNotContain("needlebase-logo.png", html);
    }
}
