using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Api.Controllers;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Contracts.WhatsApp;
using NeedleBase.Application.Customers;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

/// <summary>Regulars and not seen lately (C3): the 12-month count, the visit cutoff, and who may see the list.</summary>
public class CustomerInsightsApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private readonly HttpClient _client;

    public CustomerInsightsApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Regulars_are_three_orders_in_twelve_months_sorted_by_spend()
    {
        var (token, _) = await RegisterAsync("Reg");
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        var window = CustomerInsightRules.RegularWindowStart(today);

        var efua = await CreateCustomerAsync(token, "Efua Darko", Phone());
        var efuaOrders = await CreateOrdersAsync(token, efua, 3, 200m);
        await BackdateOrdersAsync(efuaOrders, window);
        await PayAsync(token, efuaOrders[0], 50m);
        var voided = await PayAsync(token, efuaOrders[0], 100m);
        using (var voiding = await SendAsync(HttpMethod.Post, $"/api/payments/{voided}/void", token, new VoidPaymentRequest { Reason = "typo" }))
        {
            Assert.Equal(HttpStatusCode.OK, voiding.StatusCode);
        }

        var ama = await CreateCustomerAsync(token, "Ama Mensah", Phone());
        var amaOrders = await CreateOrdersAsync(token, ama, 3, 40m);
        await PayAsync(token, amaOrders[0], 10m);

        var kojo = await CreateCustomerAsync(token, "Kojo Boateng", Phone());
        var kojoOrders = await CreateOrdersAsync(token, kojo, 3, 20m);
        using (var cancel = await SendAsync(HttpMethod.Patch, $"/api/orders/{kojoOrders[2]}/status", token, new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled }))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        var yaa = await CreateCustomerAsync(token, "Yaa Asante", Phone());
        var yaaOrders = await CreateOrdersAsync(token, yaa, 3, 15m);
        await BackdateOrdersAsync(yaaOrders, window.AddTicks(-1));

        var page = await InsightsAsync(token, "kind=regulars");
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(efua, page.Data[0].Id);
        Assert.Equal(3, page.Data[0].OrderCount);
        Assert.Equal(50m, page.Data[0].Spend);
        Assert.False(page.Data[0].WhatsAppAgreed);
        Assert.Equal(ama, page.Data[1].Id);
        Assert.Equal(10m, page.Data[1].Spend);
        Assert.DoesNotContain(page.Data, r => r.Id == kojo || r.Id == yaa);

        var list = await ListAsync(token);
        Assert.True(Assert.Single(list.Data, c => c.Id == efua).IsRegular);
        Assert.True(Assert.Single(list.Data, c => c.Id == ama).IsRegular);
        var kojoRow = Assert.Single(list.Data, c => c.Id == kojo);
        Assert.False(kojoRow.IsRegular);
        Assert.Equal(3, kojoRow.OrderCount);
        Assert.False(Assert.Single(list.Data, c => c.Id == yaa).IsRegular);

        var summary = await SummaryAsync(token, efua);
        Assert.True(summary.IsRegular);
        Assert.Equal(50m, summary.LifetimeSpend);
        Assert.False((await SummaryAsync(token, kojo)).IsRegular);

        var tailor = await AddStaffAsync(token, BusinessRole.Tailor, "Kofi", "Tailor");
        var tailorList = await ListAsync(tailor);
        Assert.True(Assert.Single(tailorList.Data, c => c.Id == efua).IsRegular);
        using var refused = await SendAsync(HttpMethod.Get, "/api/customers/insights", tailor);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(CustomerInsightRules.ForbiddenCode, await CodeAsync(refused));

        var (other, _) = await RegisterAsync("Other");
        var otherPage = await InsightsAsync(other, "kind=regulars");
        Assert.DoesNotContain(otherPage.Data, r => r.Id == efua);
    }

    [Fact]
    public async Task Not_seen_lately_is_a_visit_before_the_chosen_day()
    {
        var (token, _) = await RegisterAsync("Lap");
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        var cut = CustomerInsightRules.LapsedBefore(today, 90);

        var old = await CreateCustomerAsync(token, "Old Friend", Phone());
        var oldOrder = await CreateOrderAsync(token, old, 30m);
        await BackdateOrdersAsync([oldOrder], cut.AddTicks(-1));

        var cameBack = await CreateCustomerAsync(token, "Came Back", Phone());
        var cameOrder = await CreateOrderAsync(token, cameBack, 30m);
        await BackdateOrdersAsync([cameOrder], cut.AddDays(-10));
        await PayAsync(token, cameOrder, 5m);

        var boundary = await CreateCustomerAsync(token, "On The Day", Phone());
        var boundaryOrder = await CreateOrderAsync(token, boundary, 30m);
        await BackdateOrdersAsync([boundaryOrder], cut);

        var cancelled = await CreateCustomerAsync(token, "Only Cancelled", Phone());
        var cancelledOrder = await CreateOrderAsync(token, cancelled, 30m);
        using (var cancel = await SendAsync(HttpMethod.Patch, $"/api/orders/{cancelledOrder}/status", token, new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled }))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        await BackdateOrdersAsync([cancelledOrder], cut.AddDays(-30));

        var page = await InsightsAsync(token, "kind=lapsed");
        var row = Assert.Single(page.Data);
        Assert.Equal(old, row.Id);
        Assert.Equal(1, row.OrderCount);

        var halfYear = await InsightsAsync(token, "kind=lapsed&days=180");
        Assert.DoesNotContain(halfYear.Data, r => r.Id == old);

        using var badDays = await SendAsync(HttpMethod.Get, "/api/customers/insights?kind=lapsed&days=30", token);
        Assert.Equal(HttpStatusCode.BadRequest, badDays.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeAsync(badDays));

        using var badKind = await SendAsync(HttpMethod.Get, "/api/customers/insights?kind=nope", token);
        Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);

        using var csv = await SendAsync(HttpMethod.Get, "/api/customers/insights.csv?kind=lapsed&days=90", token);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Contains("text/csv", csv.Content.Headers.ContentType!.ToString());
        Assert.Contains("not-seen-lately", csv.Content.Headers.ContentDisposition!.FileName);
        var body = await csv.Content.ReadAsStringAsync();
        Assert.StartsWith("\uFEFFName,Phone,Orders,Spent,Last visit", body);
        Assert.Contains("Old Friend", body);
        Assert.Contains(row.LastVisitDate!.Value.ToString("yyyy-MM-dd"), body);
        Assert.DoesNotContain("wa.me", body);
        Assert.DoesNotContain("₵", body);
    }

    [Fact]
    public async Task Insights_need_an_owner_or_manager_and_office_tools_and_the_csv_is_plain()
    {
        var (token, businessId) = await RegisterAsync("Gate");
        var agreed = await CreateCustomerAsync(token, "Ama Agreed", Phone());
        var agreedOrders = await CreateOrdersAsync(token, agreed, 3, 40m);
        await PayAsync(token, agreedOrders[0], 25.50m);
        using (var consent = await SendAsync(HttpMethod.Put, $"/api/whatsapp/customers/{agreed}/consent", token, new SetWhatsAppConsentRequest { OptedIn = true }))
        {
            Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        }

        var quiet = await CreateCustomerAsync(token, "Kojo Quiet", Phone());
        await CreateOrdersAsync(token, quiet, 3, 10m);

        var page = await InsightsAsync(token, "kind=regulars");
        Assert.True(Assert.Single(page.Data, r => r.Id == agreed).WhatsAppAgreed);
        Assert.False(Assert.Single(page.Data, r => r.Id == quiet).WhatsAppAgreed);

        using var csv = await SendAsync(HttpMethod.Get, "/api/customers/insights.csv", token);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Contains("needlebase-regulars-", csv.Content.Headers.ContentDisposition!.FileName);
        var body = await csv.Content.ReadAsStringAsync();
        Assert.Contains("Ama Agreed", body);
        Assert.Contains("25.50", body);
        Assert.DoesNotContain("wa.me", body);
        Assert.DoesNotContain("₵", body);

        var manager = await AddStaffAsync(token, BusinessRole.Manager, "Esi", "Manager");
        using var managerPage = await SendAsync(HttpMethod.Get, "/api/customers/insights", manager);
        Assert.Equal(HttpStatusCode.OK, managerPage.StatusCode);

        var tailor = await AddStaffAsync(token, BusinessRole.Tailor, "Kofi", "Tailor");
        using var tailorCsv = await SendAsync(HttpMethod.Get, "/api/customers/insights.csv", tailor);
        Assert.Equal(HttpStatusCode.Forbidden, tailorCsv.StatusCode);
        Assert.Equal(CustomerInsightRules.ForbiddenCode, await CodeAsync(tailorCsv));

        await SetPlanAsync(businessId, PlanCodes.Starter);
        Assert.True((await SummaryAsync(token, agreed)).IsRegular);
        using var starter = await SendAsync(HttpMethod.Get, "/api/customers/insights", token);
        Assert.Equal(HttpStatusCode.Forbidden, starter.StatusCode);
        Assert.Equal(OfficeToolsRules.NotAllowedCode, await CodeAsync(starter));
        using var starterCsv = await SendAsync(HttpMethod.Get, "/api/customers/insights.csv", token);
        Assert.Equal(HttpStatusCode.Forbidden, starterCsv.StatusCode);
        Assert.Equal(OfficeToolsRules.NotAllowedCode, await CodeAsync(starterCsv));

        await SetPlanAsync(businessId, PlanCodes.Workshop);
        await LapseAsync(businessId);
        using var lapsed = await SendAsync(HttpMethod.Get, "/api/customers/insights.csv", token);
        Assert.Equal(HttpStatusCode.OK, lapsed.StatusCode);
    }

    [Fact]
    public async Task Csv_over_the_row_cap_sets_the_truncated_header()
    {
        var previous = CustomersController.CsvMaxRows;
        CustomersController.CsvMaxRows = 1;
        try
        {
            var (token, _) = await RegisterAsync("Cap");
            await CreateOrdersAsync(token, await CreateCustomerAsync(token, "Cap One", Phone()), 3, 10m);
            await CreateOrdersAsync(token, await CreateCustomerAsync(token, "Cap Two", Phone()), 3, 10m);

            using var csv = await SendAsync(HttpMethod.Get, "/api/customers/insights.csv", token);
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
            Assert.True(csv.Headers.TryGetValues(DocumentFiles.TruncatedHeader, out var values));
            Assert.Contains("true", values!);
            var lines = (await csv.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, lines.Length);
        }
        finally
        {
            CustomersController.CsvMaxRows = previous;
        }
    }

    private async Task<List<string>> CreateOrdersAsync(string token, string customerId, int count, decimal total)
    {
        var ids = new List<string>(count);
        for (var i = 0; i < count; i++)
        {
            ids.Add(await CreateOrderAsync(token, customerId, total));
        }

        return ids;
    }

    private async Task BackdateOrdersAsync(IReadOnlyList<string> orderIds, DateTimeOffset created)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var updated = await db.Orders.IgnoreQueryFilters()
            .Where(o => orderIds.Contains(o.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAtUtc, created));
        Assert.Equal(orderIds.Count, updated);
    }

    private async Task<string> CreateCustomerAsync(string token, string name, string phone)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/customers", token, new CreateCustomerRequest(name, phone, null, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!.Id;
    }

    private async Task<string> CreateOrderAsync(string token, string customerId, decimal total)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customerId,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Dress,
                    Quantity = 1,
                    UnitPrice = total,
                    Unit = MeasurementUnit.Centimetres,
                    MeasurementFields = new Dictionary<string, decimal?>()
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!.Id;
    }

    private async Task<string> PayAsync(string token, string orderId, decimal amount)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/orders/{orderId}/payments", token, new RecordPaymentRequest
        {
            Amount = amount,
            Method = PaymentMethod.Cash
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions))!.Id;
    }

    private async Task<PaginatedResponse<CustomerInsightRowDto>> InsightsAsync(string token, string query)
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/customers/insights?" + query, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaginatedResponse<CustomerInsightRowDto>>(JsonOptions))!;
    }

    private async Task<PaginatedResponse<CustomerListItemDto>> ListAsync(string token)
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/customers?page=1&pageSize=20", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaginatedResponse<CustomerListItemDto>>(JsonOptions))!;
    }

    private async Task<CustomerSummaryDto> SummaryAsync(string token, string id)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/api/customers/{id}/summary", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerSummaryDto>(JsonOptions))!;
    }

    private async Task<string> AddStaffAsync(string ownerToken, string role, string first, string surname)
    {
        var email = $"{first}{Guid.NewGuid():N}"[..20] + "@ama-stitches.test";
        using var inviteResponse = await SendAsync(HttpMethod.Post, "/api/staff/invitations", ownerToken,
            new CreateInvitationRequest { Email = email, Role = role, Name = first + " " + surname });
        Assert.Equal(HttpStatusCode.OK, inviteResponse.StatusCode);
        var invite = (await inviteResponse.Content.ReadFromJsonAsync<CreatedInvitationDto>(JsonOptions))!;
        using var accepted = await _client.PostAsJsonAsync("/api/auth/accept-invite",
            new AcceptInviteRequest { Code = invite.Code, FirstName = first, Surname = surname, Password = "Staff1234" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        return (await accepted.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!.AccessToken!;
    }

    private async Task SetPlanAsync(string businessId, string planCode)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
        business.AttachLicense("protected-test-key", "…TEST", new LicenseCheck(true, "ok", "lic-plan", planCode, false, false), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<LicenseService>().Invalidate(businessId);
    }

    private async Task LapseAsync(string businessId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var since = DateTimeOffset.UtcNow.AddDays(-30);
        var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
        business.RecordLicenseCheck(new LicenseCheck(false, "expired"), since);
        await db.SaveChangesAsync();
        await db.Businesses.Where(b => b.Id == businessId)
            .ExecuteUpdateAsync(u => u.SetProperty(b => b.LicenseInvalidSinceUtc, since).SetProperty(b => b.LicenseGraceUntilUtc, since));
        scope.ServiceProvider.GetRequiredService<LicenseService>().Invalidate(businessId);
    }

    private async Task<(string AccessToken, string BusinessId)> RegisterAsync(string label)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var response = await _client.PostAsJsonAsync(
            "/api/auth/register-business",
            new RegisterBusinessRequest(
                $"owner{label}{suffix}@ama-stitches.test",
                "Passw0rd!",
                "Ama",
                "Owusu",
                $"Ama Stitches {label} {suffix}",
                "+233200000000"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = (await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!;
        return (payload.AccessToken!, payload.User!.BusinessId);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        return await _client.SendAsync(request);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static string Phone() => "+23324" + Random.Shared.Next(0, 10_000_000).ToString("0000000");

    private sealed record AuthPayload(string? AccessToken, AuthUserDto? User);
}
