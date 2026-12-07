using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Api.Controllers;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Audit;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Documents;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Identity;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

/// <summary>Web-plan O4: orders CSV for the current filter. Workshop office tools; money columns are Owner/Manager only.</summary>
public class OrderCsvApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private HttpClient _client;

    public OrderCsvApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Csv_MatchesTheFilter_FormatsCells_AndHidesMoneyFromTailors()
    {
        var (token, businessId, userId) = await RegisterAsync("csv");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var owing = await CreateOrderAsync(token, "Efua Mensah", "+233245550111", 200m, new DateOnly(2026, 12, 20), userId);
        var live = await RecordAsync(token, owing, 50m);
        var voided = await RecordAsync(token, owing, 20m);
        await VoidAsync(token, voided, "Wrong amount");
        await CreateOrderAsync(token, "=cmd", "+233245550112", 100m, new DateOnly(2026, 12, 21), null, OrderStatus.Ready);
        var paidOff = await CreateOrderAsync(token, "Paid Full", "+233245550113", 80m, null, null, OrderStatus.Sewing);
        await RecordAsync(token, paidOff, 80m);
        var cancelled = await CreateOrderAsync(token, "Cancelled Person", "+233245550114", 90m, null, null);
        await RecordAsync(token, cancelled, 40m);
        await SetStatusAsync(token, cancelled, OrderStatus.Cancelled);

        var (otherToken, otherBusiness, _) = await RegisterAsync("csv-other");
        await SetPlanAsync(otherBusiness, PlanCodes.Workshop);
        await CreateOrderAsync(otherToken, "Yaw Secret", "+233245550115", 10m, null, null);

        using var csv = await SendAsync(HttpMethod.Get, "/api/orders.csv", token);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var name = csv.Content.Headers.ContentDisposition?.FileNameStar
            ?? csv.Content.Headers.ContentDisposition?.FileName?.Trim('"');
        Assert.StartsWith("needlebase-orders-", name);
        Assert.EndsWith(".csv", name);
        Assert.False(csv.Headers.Contains(DocumentFiles.TruncatedHeader));
        var body = await csv.Content.ReadAsStringAsync();
        Assert.StartsWith("\uFEFFOrder,Customer,Phone,Status,Created,Due,Total,Paid,Balance,Assigned to", body);
        Assert.Contains("Efua Mensah", body);
        Assert.Contains("'+233 24 555 0111", body);
        Assert.Contains("2026-12-20", body);
        Assert.Contains("200.00,50.00,150.00", body);
        Assert.Contains("Ama Owusu", body);
        Assert.Contains("'=cmd", body);
        Assert.Contains("Ready to collect", body);
        Assert.Contains("80.00,80.00,0.00", body);
        Assert.Contains("90.00,40.00,50.00", body);
        Assert.DoesNotContain("Yaw Secret", body);
        _ = live;

        using var owingOnly = await SendAsync(HttpMethod.Get, "/api/orders.csv?hasBalance=true&status=Ready", token);
        var filtered = await owingOnly.Content.ReadAsStringAsync();
        Assert.Contains("'=cmd", filtered);
        Assert.DoesNotContain("Efua Mensah", filtered);
        Assert.DoesNotContain("Paid Full", filtered);

        using var auditResponse = await SendAsync(HttpMethod.Get, "/api/audit?action=export.csv_downloaded", token);
        Assert.Equal(HttpStatusCode.OK, auditResponse.StatusCode);
        var audit = (await auditResponse.Content.ReadFromJsonAsync<PaginatedResponse<AuditEventDto>>(JsonOptions))!;
        // The second download is inside the one-hour throttle, so only the first (no filters) is stored.
        var entry = Assert.Single(audit.Data);
        Assert.Equal("Downloaded orders (CSV)", entry.Summary);

        var tailor = await TokenWithRoleAsync(token, businessId, BusinessRole.Tailor);
        using var tailorCsv = await SendAsync(HttpMethod.Get, "/api/orders.csv?hasBalance=true", tailor);
        Assert.Equal(HttpStatusCode.OK, tailorCsv.StatusCode);
        var tailorBody = await tailorCsv.Content.ReadAsStringAsync();
        Assert.StartsWith("\uFEFFOrder,Customer,Phone,Status,Created,Due,Total,Assigned to", tailorBody);
        Assert.DoesNotContain(",Paid,", tailorBody);
        Assert.DoesNotContain("Balance", tailorBody);
        Assert.Contains("Paid Full", tailorBody);
        Assert.Contains("Efua Mensah", tailorBody);
        Assert.DoesNotContain("50.00", tailorBody);
        Assert.DoesNotContain("Yaw Secret", tailorBody);

        await SetPlanAsync(businessId, PlanCodes.Starter);
        using var starter = await SendAsync(HttpMethod.Get, "/api/orders.csv", token);
        Assert.Equal(HttpStatusCode.Forbidden, starter.StatusCode);
        Assert.Equal(OfficeToolsRules.NotAllowedCode, await CodeAsync(starter));

        await SetPlanAsync(businessId, PlanCodes.Workshop);
        await LapseAsync(businessId);
        using var lapsed = await SendAsync(HttpMethod.Get, "/api/orders.csv", token);
        Assert.Equal(HttpStatusCode.OK, lapsed.StatusCode);

        using var bad = await SendAsync(HttpMethod.Get, "/api/orders.csv?dueFrom=not-a-date", token);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeAsync(bad));
    }

    [Fact]
    public async Task Csv_OverTheRowCap_SetsTheTruncatedHeader()
    {
        // The real cap is 10,000. Lower it for this test only, so a parallel sync pull is not
        // blocked by a long insert of thousands of orders.
        var previous = OrdersController.CsvMaxRows;
        OrdersController.CsvMaxRows = 2;
        try
        {
            var (token, businessId, _) = await RegisterAsync("csv-cap");
            await SetPlanAsync(businessId, PlanCodes.Workshop);
            await CreateOrderAsync(token, "Cap One", "+233245550191", 10m, null, null);
            await CreateOrderAsync(token, "Cap Two", "+233245550192", 10m, null, null);
            await CreateOrderAsync(token, "Cap Three", "+233245550193", 10m, null, null);

            using var csv = await SendAsync(HttpMethod.Get, "/api/orders.csv", token);
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
            Assert.True(csv.Headers.TryGetValues(DocumentFiles.TruncatedHeader, out var values));
            Assert.Contains("true", values!);
            var body = await csv.Content.ReadAsStringAsync();
            var lines = body.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(3, lines.Length);
        }
        finally
        {
            OrdersController.CsvMaxRows = previous;
        }
    }

    private async Task SetPlanAsync(string businessId, string planCode)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var licenses = scope.ServiceProvider.GetRequiredService<LicenseService>();
        var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
        business.AttachLicense(licenses.Protect("NB-TEST-KEY"), "…TEST", new LicenseCheck(true, "ok", "lic-plan", planCode, false, false), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        licenses.Invalidate(businessId);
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

    private async Task<string> TokenWithRoleAsync(string ownerToken, string businessId, string role)
    {
        using var me = await SendAsync(HttpMethod.Get, "/api/me", ownerToken);
        using var doc = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        var userId = doc.RootElement.GetProperty("userId").GetString()!;
        using var scope = _factory.Services.CreateScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId))!;
        return scope.ServiceProvider.GetRequiredService<ITokenService>()
            .CreateAccessToken(user.Id, user.Email!, user.UserName!, user.SecurityStamp ?? string.Empty, true, businessId, role);
    }

    private async Task<(string Token, string BusinessId, string UserId)> RegisterAsync(string label)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var response = await _client.PostAsJsonAsync("/api/auth/register-business",
            new RegisterBusinessRequest($"csv{label}{suffix}@ama-stitches.test", "Passw0rd!", "Ama", "Owusu", $"Csv {label} {suffix}", "+233200000000"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = (await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!;
        using var me = await SendAsync(HttpMethod.Get, "/api/me", payload.AccessToken!);
        using var doc = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        return (payload.AccessToken!, payload.User!.BusinessId!, doc.RootElement.GetProperty("userId").GetString()!);
    }

    private async Task<string> CreateOrderAsync(
        string token, string name, string phone, decimal price, DateOnly? due, string? assignedTo, string? thenStatus = null)
    {
        var customerId = await CreateCustomerAsync(token, name, phone, null);
        using var create = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customerId,
            DueDate = due,
            AssignedToUserId = assignedTo,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Shirt,
                    Quantity = 1,
                    UnitPrice = price,
                    Unit = MeasurementUnit.Centimetres
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!.Id;
        if (thenStatus is not null)
        {
            await SetStatusAsync(token, id, thenStatus);
        }

        return id;
    }

    private async Task<string> CreateCustomerAsync(string token, string name, string phone, string? email)
    {
        using var create = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest(name, phone, null, null, email: email));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        return (await create.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!.Id;
    }

    private async Task SetStatusAsync(string token, string orderId, string status)
    {
        using var response = await SendAsync(HttpMethod.Patch, $"/api/orders/{orderId}/status", token,
            new UpdateOrderStatusRequest { Status = status });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<string> RecordAsync(string token, string orderId, decimal amount)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/orders/{orderId}/payments", token,
            new RecordPaymentRequest { Amount = amount, Method = PaymentMethod.Cash });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions))!.Id;
    }

    private async Task VoidAsync(string token, string paymentId, string reason)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/payments/{paymentId}/void", token,
            new VoidPaymentRequest { Reason = reason });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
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

    private sealed record AuthPayload(string? AccessToken, string? RefreshToken, AuthUserDto? User);
}
