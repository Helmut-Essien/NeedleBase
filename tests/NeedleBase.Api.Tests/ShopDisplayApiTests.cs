using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Production;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Identity;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;
using NeedleBase.TestSupport;

namespace NeedleBase.Api.Tests;

/// <summary>Shop display tokens and anonymous board (web-production P6).</summary>
public class ShopDisplayApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private readonly HttpClient _client;

    public ShopDisplayApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Create_board_revoke_and_plan_gates()
    {
        var (token, businessId, _) = await RegisterAsync("disp");
        await SetPlanAsync(businessId, PlanCodes.Production);

        var customer = await CreateCustomerAsync(token);
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        await CreateOrderAsync(token, customer, today, "Cutting");
        await CreateOrderAsync(token, customer, today.AddDays(-2), "Sewing");
        var ready = await CreateOrderAsync(token, customer, today.AddDays(3), "Ready");

        using (var created = await SendAsync(HttpMethod.Post, "/api/production/display-tokens", token,
                   new CreateDisplayTokenRequest { Name = "Front TV" }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var dto = (await created.Content.ReadFromJsonAsync<DisplayTokenCreatedDto>(JsonOptions))!;
            Assert.Equal("Front TV", dto.Name);
            Assert.False(string.IsNullOrWhiteSpace(dto.Token));
            Assert.StartsWith("/Production/Display?token=", dto.UrlPath, StringComparison.Ordinal);

            using var board = await _client.GetAsync("/api/production/display?token=" + Uri.EscapeDataString(dto.Token));
            Assert.Equal(HttpStatusCode.OK, board.StatusCode);
            var payload = (await board.Content.ReadFromJsonAsync<ShopDisplayBoardDto>(JsonOptions))!;
            Assert.Equal(1, payload.DueTodayTotal);
            Assert.Equal(1, payload.OverdueTotal);
            Assert.Equal(1, payload.ReadyTotal);
            Assert.All(payload.DueToday.Concat(payload.Overdue).Concat(payload.Ready),
                row => Assert.DoesNotContain("+233", row.CustomerFirstName, StringComparison.Ordinal));
            Assert.Contains(payload.Ready, r => r.DisplayRef == ready.DisplayRef);

            using var list = await SendAsync(HttpMethod.Get, "/api/production/display-tokens", token);
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            var listBody = await list.Content.ReadAsStringAsync();
            var tokens = JsonSerializer.Deserialize<List<DisplayTokenDto>>(listBody, JsonOptions)!;
            Assert.Contains(tokens, t => t.Id == dto.Id && t.LastUsedAtUtc is not null);
            Assert.DoesNotContain(dto.Token, listBody, StringComparison.Ordinal);

            using var revoked = await SendAsync(HttpMethod.Post, $"/api/production/display-tokens/{dto.Id}/revoke", token);
            Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);

            using var off = await _client.GetAsync("/api/production/display?token=" + Uri.EscapeDataString(dto.Token));
            Assert.Equal(HttpStatusCode.Unauthorized, off.StatusCode);
            Assert.Equal(ShopDisplayRules.SwitchedOffCode, await CodeAsync(off));
        }

        await SetPlanAsync(businessId, PlanCodes.Workshop);
        using var workshop = await SendAsync(HttpMethod.Post, "/api/production/display-tokens", token,
            new CreateDisplayTokenRequest());
        Assert.Equal(HttpStatusCode.Forbidden, workshop.StatusCode);
        Assert.Equal(OfficeToolsRules.ShopDisplayNotAllowedCode, await CodeAsync(workshop));
    }

    [Fact]
    public async Task Tailor_is_forbidden_and_other_shop_token_is_isolated()
    {
        var (owner, businessId, _) = await RegisterAsync("iso");
        await SetPlanAsync(businessId, PlanCodes.Production);
        var tailor = await TokenWithRoleAsync(owner, businessId, BusinessRole.Tailor);

        using (var forbidden = await SendAsync(HttpMethod.Get, "/api/production/display-tokens", tailor))
        {
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            Assert.Equal(ShopDisplayRules.ForbiddenCode, await CodeAsync(forbidden));
        }

        using var created = await SendAsync(HttpMethod.Post, "/api/production/display-tokens", owner,
            new CreateDisplayTokenRequest { Name = "Mine" });
        var dto = (await created.Content.ReadFromJsonAsync<DisplayTokenCreatedDto>(JsonOptions))!;

        var (other, otherBiz, _) = await RegisterAsync("other");
        await SetPlanAsync(otherBiz, PlanCodes.Production);
        using var otherList = await SendAsync(HttpMethod.Get, "/api/production/display-tokens", other);
        var tokens = (await otherList.Content.ReadFromJsonAsync<List<DisplayTokenDto>>(JsonOptions))!;
        Assert.DoesNotContain(tokens, t => t.Id == dto.Id);

        using var revokeOther = await SendAsync(HttpMethod.Post, $"/api/production/display-tokens/{dto.Id}/revoke", other);
        Assert.Equal(HttpStatusCode.NotFound, revokeOther.StatusCode);
    }

    [Fact]
    public async Task Bad_token_is_switched_off_without_auth()
    {
        using var response = await _client.GetAsync("/api/production/display?token=not-a-real-token");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(ShopDisplayRules.SwitchedOffCode, await CodeAsync(response));
    }

    [Fact]
    public async Task ReadOnly_shop_can_revoke_but_not_create()
    {
        var (token, businessId, _) = await RegisterAsync("ro");
        await SetPlanAsync(businessId, PlanCodes.Production);

        using var created = await SendAsync(HttpMethod.Post, "/api/production/display-tokens", token,
            new CreateDisplayTokenRequest { Name = "Lapse TV" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var dto = (await created.Content.ReadFromJsonAsync<DisplayTokenCreatedDto>(JsonOptions))!;

        await LapseAsync(businessId);

        using (var blocked = await SendAsync(HttpMethod.Post, "/api/production/display-tokens", token,
                   new CreateDisplayTokenRequest { Name = "Nope" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            Assert.Equal(LicenseErrors.ReadOnly, await CodeAsync(blocked));
        }

        using (var list = await SendAsync(HttpMethod.Get, "/api/production/display-tokens", token))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        }

        using var board = await _client.GetAsync("/api/production/display?token=" + Uri.EscapeDataString(dto.Token));
        Assert.Equal(HttpStatusCode.OK, board.StatusCode);

        using var revoked = await SendAsync(HttpMethod.Post, $"/api/production/display-tokens/{dto.Id}/revoke", token);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);

        using var off = await _client.GetAsync("/api/production/display?token=" + Uri.EscapeDataString(dto.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, off.StatusCode);
        Assert.Equal(ShopDisplayRules.SwitchedOffCode, await CodeAsync(off));
    }

    private async Task<(string Token, string BusinessId, string UserId)> RegisterAsync(string label)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var response = await _client.PostAsJsonAsync("/api/auth/register-business",
            new RegisterBusinessRequest($"disp{label}{suffix}@ama-stitches.test", "Passw0rd!", "Ama", "Owusu",
                $"Display {label} {suffix}", "+233200000000"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = (await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!;
        using var me = await SendAsync(HttpMethod.Get, "/api/me", payload.AccessToken!);
        using var doc = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        return (payload.AccessToken!, payload.User!.BusinessId!, doc.RootElement.GetProperty("userId").GetString()!);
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

    private async Task SetPlanAsync(string businessId, string planCode)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var licenses = scope.ServiceProvider.GetRequiredService<LicenseService>();
        var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
        // Protect so SubscriptionRules can lock the shop after LapseAsync (plain text never locks).
        business.AttachLicense(
            licenses.Protect("NB-TEST-KEY"),
            "…TEST",
            new LicenseCheck(true, "ok", "lic-plan", planCode, false, false),
            DateTimeOffset.UtcNow);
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
            .ExecuteUpdateAsync(u => u.SetProperty(b => b.LicenseInvalidSinceUtc, since)
                .SetProperty(b => b.LicenseGraceUntilUtc, since));
        scope.ServiceProvider.GetRequiredService<LicenseService>().Invalidate(businessId);
    }

    private async Task<string> CreateCustomerAsync(string token)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest("Efua Mensah", "+233245550123", null, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("id").GetString()!;
    }

    private async Task<(string Id, string DisplayRef)> CreateOrderAsync(
        string token, string customerId, DateOnly due, string status)
    {
        using var create = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customerId,
            DueDate = due,
            TotalAmount = 100m,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Dress,
                    Quantity = 1,
                    UnitPrice = 100m,
                    Unit = MeasurementUnit.Centimetres,
                    MeasurementFields = new Dictionary<string, decimal?>()
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var detail = (await create.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!;
        if (status != OrderStatus.New)
        {
            using var patch = await SendAsync(HttpMethod.Patch, $"/api/orders/{detail.Id}/status", token,
                new UpdateOrderStatusRequest { Status = status });
            Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        }

        return (detail.Id, detail.DisplayRef);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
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

    private sealed record AuthPayload(string? AccessToken, string? RefreshToken, AuthUserDto? User);
}
