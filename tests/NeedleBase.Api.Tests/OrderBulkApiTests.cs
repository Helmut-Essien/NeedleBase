using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Email;
using NeedleBase.Infrastructure.Identity;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

/// <summary>Web-plan O3: bulk status and assign. Each changed order uses the single-order path.</summary>
public class OrderBulkApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private HttpClient _client;

    public OrderBulkApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Status_UpdatesOpenOrders_SkipsCollectedAndCancelled_AndDoesNotTouchAnotherShop()
    {
        var (token, businessId, userId) = await RegisterAsync("bulk");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var open = await CreateOrderAsync(token, "Aba Mensah", "+233245551001");
        var sewing = await CreateOrderAsync(token, "Efua Boateng", "+233245551002");
        await SetStatusAsync(token, sewing, OrderStatus.Sewing);
        var collected = await CreateOrderAsync(token, "Kofi Owusu", "+233245551003");
        await SetStatusAsync(token, collected, OrderStatus.Collected);
        var cancelled = await CreateOrderAsync(token, "Ama Darko", "+233245551004");
        await SetStatusAsync(token, cancelled, OrderStatus.Cancelled);

        var (otherToken, otherBusiness, _) = await RegisterAsync("bulk-other");
        await SetPlanAsync(otherBusiness, PlanCodes.Workshop);
        var otherOrder = await CreateOrderAsync(otherToken, "Yaw Asare", "+233245551005");
        var collectedChangesBefore = (await ActionsAsync(businessId))
            .Count(a => a.Action == AuditActions.OrderStatusChanged && a.OrderId == collected);

        using var response = await SendAsync(HttpMethod.Post, "/api/orders/bulk/status", token, new BulkOrderStatusRequest
        {
            Ids = [open, sewing, sewing, collected, cancelled, otherOrder, "missing-order-id"],
            Status = OrderStatus.Sewing
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<BulkOrdersResult>(JsonOptions))!;
        Assert.Equal(1, body.Updated);
        Assert.Equal(3, body.Skipped);
        Assert.Equal(2, body.Failed);
        Assert.Contains(body.Items, i => i.Id == open && i.Outcome == BulkItemOutcome.Updated);
        Assert.Contains(body.Items, i => i.Id == sewing && i.Outcome == BulkItemOutcome.Skipped && i.Reason == BulkItemReason.AlreadyStatus);
        Assert.Contains(body.Items, i => i.Id == collected && i.Reason == BulkItemReason.AlreadyCollected);
        Assert.Contains(body.Items, i => i.Id == cancelled && i.Reason == BulkItemReason.AlreadyCancelled);
        Assert.Contains(body.Items, i => i.Id == otherOrder && i.Reason == BulkItemReason.NotFound);
        Assert.Equal(6, body.Items.Count); // the repeated sewing id is applied once

        Assert.Equal(OrderStatus.Sewing, await StatusOfAsync(token, open));
        Assert.Equal(OrderStatus.Sewing, await StatusOfAsync(token, sewing));
        Assert.Equal(OrderStatus.Collected, await StatusOfAsync(token, collected));
        Assert.Equal(OrderStatus.New, await StatusOfAsync(otherToken, otherOrder));

        var actions = await ActionsAsync(businessId);
        Assert.Single(actions, a => a.Action == AuditActions.OrderStatusChanged && a.OrderId == open);
        Assert.Equal(collectedChangesBefore, actions.Count(a => a.Action == AuditActions.OrderStatusChanged && a.OrderId == collected));
        Assert.Single(actions, a => a.Action == AuditActions.OrderBulkChanged);
        var summary = actions.Single(a => a.Action == AuditActions.OrderBulkChanged);
        Assert.Contains("1 updated, 3 skipped, 2 failed", summary.Summary);
        Assert.Equal(userId, summary.ActorUserId);
    }

    [Fact]
    public async Task Status_ForAnOptedInCustomer_QueuesTheSameEmailAsASingleChange()
    {
        UseEmail();
        var (token, businessId, _) = await RegisterAsync("bulk-mail");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245551010", "efua.bulk@example.com");
        await SetEmailConsentAsync(token, customerId, optedIn: true);
        var open = await CreateOrderForAsync(token, customerId);
        var collected = await CreateOrderForAsync(token, customerId);
        await SetStatusAsync(token, collected, OrderStatus.Collected);

        using var response = await SendAsync(HttpMethod.Post, "/api/orders/bulk/status", token, new BulkOrderStatusRequest
        {
            Ids = [open, collected],
            Status = OrderStatus.Ready
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sent = await db.CustomerEmailSents.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.BusinessId == businessId && s.Kind == CustomerEmailSent.KindStatus)
            .Select(s => new { s.RefId, s.StatusKey })
            .ToListAsync();
        Assert.Contains(sent, s => s.RefId == open && s.StatusKey == OrderStatus.Ready);
        Assert.DoesNotContain(sent, s => s.RefId == collected && s.StatusKey == OrderStatus.Ready);
    }

    [Fact]
    public async Task Status_Starter_Tailor_BadStatus_TooMany_AndReadOnly_ChangeNothing()
    {
        var (token, businessId, _) = await RegisterAsync("bulk-gate");
        var orderId = await CreateOrderAsync(token, "Aba Mensah", "+233245551020");

        await SetPlanAsync(businessId, PlanCodes.Starter);
        using var starter = await SendAsync(HttpMethod.Post, "/api/orders/bulk/status", token, new BulkOrderStatusRequest
        {
            Ids = [orderId],
            Status = OrderStatus.Sewing
        });
        Assert.Equal(HttpStatusCode.Forbidden, starter.StatusCode);
        Assert.Equal("OFFICE_TOOLS_NOT_ALLOWED", await CodeAsync(starter));

        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var tailor = await TokenWithRoleAsync(token, businessId, BusinessRole.Tailor);
        using var tailorResponse = await SendAsync(HttpMethod.Post, "/api/orders/bulk/status", tailor, new BulkOrderStatusRequest
        {
            Ids = [orderId],
            Status = OrderStatus.Sewing
        });
        Assert.Equal(HttpStatusCode.Forbidden, tailorResponse.StatusCode);
        Assert.Equal("ORDER_BULK_FORBIDDEN", await CodeAsync(tailorResponse));

        using var bad = await SendAsync(HttpMethod.Post, "/api/orders/bulk/status", token, new BulkOrderStatusRequest
        {
            Ids = [orderId],
            Status = "Hemming"
        });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("ORDER_STATUS_INVALID", await CodeAsync(bad));

        using var many = await SendAsync(HttpMethod.Post, "/api/orders/bulk/status", token, new BulkOrderStatusRequest
        {
            Ids = Enumerable.Repeat(orderId, 101).ToList(),
            Status = OrderStatus.Sewing
        });
        Assert.Equal(HttpStatusCode.BadRequest, many.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeAsync(many));

        await LapseAsync(businessId);
        using var lapsed = await SendAsync(HttpMethod.Post, "/api/orders/bulk/status", token, new BulkOrderStatusRequest
        {
            Ids = [orderId],
            Status = OrderStatus.Sewing
        });
        Assert.Equal(HttpStatusCode.Forbidden, lapsed.StatusCode);
        Assert.Equal("SUBSCRIPTION_READ_ONLY", await CodeAsync(lapsed));

        Assert.Equal(OrderStatus.New, await StatusOfAsync(token, orderId));
        var actions = await ActionsAsync(businessId);
        Assert.DoesNotContain(actions, a => a.Action == AuditActions.OrderBulkChanged);
        Assert.DoesNotContain(actions, a => a.Action == AuditActions.OrderStatusChanged && a.OrderId == orderId);
    }

    [Fact]
    public async Task Assignee_AssignsOpenOrders_SkipsCollected_AndRefusesSomeoneOffTheTeam()
    {
        var (token, businessId, userId) = await RegisterAsync("bulk-assign");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var open = await CreateOrderAsync(token, "Aba Mensah", "+233245551030");
        var same = await CreateOrderAsync(token, "Efua Boateng", "+233245551031");
        using (var first = await SendAsync(HttpMethod.Patch, $"/api/orders/{same}/assignee", token,
                   new UpdateOrderAssigneeRequest { AssignedToUserId = userId }))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        }

        var collected = await CreateOrderAsync(token, "Kofi Owusu", "+233245551032");
        await SetStatusAsync(token, collected, OrderStatus.Collected);

        using var bad = await SendAsync(HttpMethod.Post, "/api/orders/bulk/assignee", token, new BulkOrderAssigneeRequest
        {
            Ids = [open],
            AssignedToUserId = "not-on-the-team"
        });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("ASSIGNEE_INVALID", await CodeAsync(bad));
        Assert.Null(await AssigneeOfAsync(token, open));

        using var response = await SendAsync(HttpMethod.Post, "/api/orders/bulk/assignee", token, new BulkOrderAssigneeRequest
        {
            Ids = [open, same, collected, "missing-order"],
            AssignedToUserId = userId
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<BulkOrdersResult>(JsonOptions))!;
        Assert.Equal(1, body.Updated);
        Assert.Contains(body.Items, i => i.Id == same && i.Reason == BulkItemReason.AlreadyAssigned);
        Assert.Contains(body.Items, i => i.Id == collected && i.Reason == BulkItemReason.AlreadyCollected);
        Assert.Contains(body.Items, i => i.Id == "missing-order" && i.Reason == BulkItemReason.NotFound);
        Assert.Equal(userId, await AssigneeOfAsync(token, open));
        Assert.Null(await AssigneeOfAsync(token, collected));

        using var clear = await SendAsync(HttpMethod.Post, "/api/orders/bulk/assignee", token, new BulkOrderAssigneeRequest
        {
            Ids = [open],
            AssignedToUserId = "  "
        });
        Assert.Equal(HttpStatusCode.OK, clear.StatusCode);
        Assert.Null(await AssigneeOfAsync(token, open));

        var actions = await ActionsAsync(businessId);
        Assert.Single(actions, a => a.Action == AuditActions.OrderAssigned && a.OrderId == open && a.Summary.Contains("unassigned", StringComparison.OrdinalIgnoreCase) == false);
        Assert.Contains(actions, a => a.Action == AuditActions.OrderAssigned && a.OrderId == open && a.Summary.Contains("unassigned", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, actions.Count(a => a.Action == AuditActions.OrderBulkChanged));
    }

    private CapturingTransport UseEmail()
    {
        var capture = new CapturingTransport();
        var factory = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Email:Host", "smtp.example.test");
            b.UseSetting("Email:Username", "shop@example.test");
            b.UseSetting("Email:Password", "not-a-real-password");
            b.UseSetting("Email:AppBaseUrl", "https://app.example.test");
            b.ConfigureTestServices(s => s.AddSingleton<IEmailTransport>(capture));
        });
        _client = factory.CreateClient();
        return capture;
    }

    private async Task SetPlanAsync(string businessId, string planCode)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var licenses = scope.ServiceProvider.GetRequiredService<LicenseService>();
        var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
        // A key this process can unprotect, so a later lapse can actually turn the shop read-only.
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
            new RegisterBusinessRequest($"bulk{label}{suffix}@ama-stitches.test", "Passw0rd!", "Ama", "Owusu", $"Bulk {label} {suffix}", "+233200000000"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = (await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!;
        using var me = await SendAsync(HttpMethod.Get, "/api/me", payload.AccessToken!);
        using var doc = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        return (payload.AccessToken!, payload.User!.BusinessId!, doc.RootElement.GetProperty("userId").GetString()!);
    }

    private async Task<string> CreateOrderAsync(string token, string name, string phone)
    {
        var customerId = await CreateCustomerAsync(token, name, phone, null);
        return await CreateOrderForAsync(token, customerId);
    }

    private async Task<string> CreateCustomerAsync(string token, string name, string phone, string? email)
    {
        using var create = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest(name, phone, null, null, email: email));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        return (await create.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!.Id;
    }

    private async Task SetEmailConsentAsync(string token, string customerId, bool optedIn)
    {
        using var response = await SendAsync(HttpMethod.Put, $"/api/customers/{customerId}/email-consent", token,
            new SetCustomerEmailConsentRequest { OptedIn = optedIn });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<string> CreateOrderForAsync(string token, string customerId)
    {
        using var create = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customerId,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Shirt,
                    Quantity = 1,
                    UnitPrice = 150m,
                    Unit = MeasurementUnit.Centimetres
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        return (await create.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!.Id;
    }

    private async Task SetStatusAsync(string token, string orderId, string status)
    {
        using var response = await SendAsync(HttpMethod.Patch, $"/api/orders/{orderId}/status", token,
            new UpdateOrderStatusRequest { Status = status });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<string> StatusOfAsync(string token, string orderId)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/api/orders/{orderId}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!.Status;
    }

    private async Task<string?> AssigneeOfAsync(string token, string orderId)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/api/orders/{orderId}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!.AssignedToUserId;
    }

    private async Task<List<AuditEvent>> ActionsAsync(string businessId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.AuditEvents.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.BusinessId == businessId)
            .ToListAsync();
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
