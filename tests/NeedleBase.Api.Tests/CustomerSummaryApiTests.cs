using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Measurements;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

public class CustomerSummaryApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private readonly HttpClient _client;

    public CustomerSummaryApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task List_and_summary_match_orders_and_payments()
    {
        var (token, _) = await RegisterAsync("Fig");
        var ama = await CreateCustomerAsync(token, "Ama Mensah", "+233241110001");
        var kojo = await CreateCustomerAsync(token, "Kojo Boateng", "+233241110002");
        var abena = await CreateCustomerAsync(token, "Abena Owusu", "+233241110003");
        var yaa = await CreateCustomerAsync(token, "Yaa Asante", "+233241110004");

        var amaOrder = await CreateOrderAsync(token, ama, 200m);
        var abenaOrder = await CreateOrderAsync(token, abena, 80m);
        var yaaOrder = await CreateOrderAsync(token, yaa, 40m);
        await PayAsync(token, amaOrder, 50m);
        var voided = await PayAsync(token, amaOrder, 10m);
        using (var voiding = await SendAsync(HttpMethod.Post, $"/api/payments/{voided}/void", token, new VoidPaymentRequest { Reason = "typo" }))
        {
            Assert.Equal(HttpStatusCode.OK, voiding.StatusCode);
        }

        await PayAsync(token, abenaOrder, 80m);
        await PayAsync(token, yaaOrder, 15m);
        using (var cancel = await SendAsync(HttpMethod.Patch, $"/api/orders/{yaaOrder}/status", token, new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled }))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        using (var measured = await SendAsync(HttpMethod.Post, $"/api/customers/{ama}/measurements", token, new CreateMeasurementRequest
        {
            GarmentTemplate = GarmentTemplate.Dress,
            Unit = MeasurementUnit.Centimetres,
            Fields = new Dictionary<string, decimal?> { ["bust"] = 92m, ["waist"] = 70m, ["hip"] = 98m, ["shoulder"] = 38m }
        }))
        {
            Assert.Equal(HttpStatusCode.Created, measured.StatusCode);
        }

        var page = await ListAsync(token, "");
        var amaRow = Assert.Single(page.Data, c => c.Id == ama);
        Assert.Equal(1, amaRow.OrderCount);
        Assert.Equal(150m, amaRow.Owes);
        Assert.NotNull(amaRow.LastVisitDate);
        Assert.Contains("150", amaRow.OwesDisplay);
        var kojoRow = Assert.Single(page.Data, c => c.Id == kojo);
        Assert.Equal(0, kojoRow.OrderCount);
        Assert.Equal(0m, kojoRow.Owes);
        Assert.Null(kojoRow.LastVisitDate);

        var owing = await ListAsync(token, "owes=true");
        Assert.Equal(ama, Assert.Single(owing.Data).Id);

        var active = await ListAsync(token, "activeOrder=true");
        Assert.Contains(active.Data, c => c.Id == ama);
        Assert.Contains(active.Data, c => c.Id == abena);
        Assert.DoesNotContain(active.Data, c => c.Id == kojo);
        Assert.DoesNotContain(active.Data, c => c.Id == yaa);

        var bySpend = await ListAsync(token, "sort=spend");
        Assert.Equal(abena, bySpend.Data[0].Id);
        Assert.Equal(ama, bySpend.Data[1].Id);

        var byVisit = await ListAsync(token, "sort=lastVisit");
        Assert.Equal(kojo, byVisit.Data[^1].Id);

        using (var bad = await SendAsync(HttpMethod.Get, "/api/customers?sort=nope", token))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            Assert.Contains("VALIDATION_FAILED", await bad.Content.ReadAsStringAsync());
        }

        var summary = await SummaryAsync(token, ama);
        Assert.Equal(150m, summary.Balance);
        Assert.Equal(50m, summary.LifetimeSpend);
        Assert.Equal(1, summary.OrderCount);
        Assert.Equal("Owes GH₵ 150.00", summary.BalanceDisplay);
        Assert.Contains("50", summary.LifetimeSpendDisplay);
        Assert.Equal(2, summary.PaymentTotal);
        Assert.Contains(summary.Payments, p => p.IsVoided);
        Assert.Equal(GarmentTemplate.Dress, Assert.Single(summary.Measurements).GarmentTemplate);

        var yaaSummary = await SummaryAsync(token, yaa);
        Assert.Equal(0m, yaaSummary.Balance);
        Assert.Equal(15m, yaaSummary.LifetimeSpend);
        Assert.Equal("Owes nothing", yaaSummary.BalanceDisplay);

        var tailor = await AddTailorAsync(token);
        var tailorPage = await ListAsync(tailor, "");
        var tailorAma = Assert.Single(tailorPage.Data, c => c.Id == ama);
        Assert.Equal(1, tailorAma.OrderCount);
        Assert.Null(tailorAma.Owes);
        Assert.Null(tailorAma.OwesDisplay);
        var tailorSummary = await SummaryAsync(tailor, ama);
        Assert.Null(tailorSummary.Balance);
        Assert.Null(tailorSummary.LifetimeSpend);
        Assert.Empty(tailorSummary.Payments);
        Assert.NotEmpty(tailorSummary.Orders);
        Assert.Null(Assert.Single(tailorSummary.Orders).Total);

        var (otherToken, _) = await RegisterAsync("Other");
        using var missing = await SendAsync(HttpMethod.Get, $"/api/customers/{ama}/summary", otherToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Spend_sort_needs_office_tools()
    {
        var (token, businessId) = await RegisterAsync("Starter");
        await SetPlanAsync(businessId, PlanCodes.Starter);
        using var response = await SendAsync(HttpMethod.Get, "/api/customers?sort=spend", token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("OFFICE_TOOLS_NOT_ALLOWED", await response.Content.ReadAsStringAsync());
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

    private async Task<PaginatedResponse<CustomerListItemDto>> ListAsync(string token, string query)
    {
        var url = string.IsNullOrEmpty(query) ? "/api/customers?page=1&pageSize=20" : $"/api/customers?page=1&pageSize=20&{query}";
        using var response = await SendAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaginatedResponse<CustomerListItemDto>>(JsonOptions))!;
    }

    private async Task<CustomerSummaryDto> SummaryAsync(string token, string id)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/api/customers/{id}/summary", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerSummaryDto>(JsonOptions))!;
    }

    private async Task<string> AddTailorAsync(string ownerToken)
    {
        var email = $"t{Guid.NewGuid():N}"[..16] + "@ama-stitches.test";
        using var inviteResponse = await SendAsync(HttpMethod.Post, "/api/staff/invitations", ownerToken,
            new CreateInvitationRequest { Email = email, Role = BusinessRole.Tailor, Name = "Kofi Tailor" });
        Assert.Equal(HttpStatusCode.OK, inviteResponse.StatusCode);
        var invite = (await inviteResponse.Content.ReadFromJsonAsync<CreatedInvitationDto>(JsonOptions))!;
        using var accepted = await _client.PostAsJsonAsync("/api/auth/accept-invite",
            new AcceptInviteRequest { Code = invite.Code, FirstName = "Kofi", Surname = "Tailor", Password = "Kofi1234" },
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

    private sealed record AuthPayload(string? AccessToken, AuthUserDto? User);
}
