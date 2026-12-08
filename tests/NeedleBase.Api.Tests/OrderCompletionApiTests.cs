using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Sync;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

/// <summary>Staff S1: ReadyAtUtc / CollectedAtUtc / ReadyByUserId on status change (API + sync).</summary>
[Collection(SyncEpochCollection.Name)]
public class OrderCompletionApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private readonly HttpClient _client;

    public OrderCompletionApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Api_status_Ready_then_Collected_sets_completion_fields()
    {
        var (token, businessId, userId) = await RegisterWithUserAsync("Complete");
        var customer = await CreateCustomerAsync(token, "Ama Mensah");
        var body = OneLine(customer.Id, 200m);
        body.AssignedToUserId = userId;
        var order = await CreateOrderAsync(token, body);

        using (var ready = Authorized(HttpMethod.Patch, $"/api/orders/{order.Id}/status", token,
                   new UpdateOrderStatusRequest { Status = OrderStatus.Ready }))
        using (var readyResponse = await _client.SendAsync(ready))
        {
            Assert.Equal(HttpStatusCode.OK, readyResponse.StatusCode);
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = await db.Orders.IgnoreQueryFilters()
                .SingleAsync(o => o.Id == order.Id && o.BusinessId == businessId);
            Assert.NotNull(row.ReadyAtUtc);
            Assert.Equal(userId, row.ReadyByUserId);
            Assert.Null(row.CollectedAtUtc);
        }

        using (var collected = Authorized(HttpMethod.Patch, $"/api/orders/{order.Id}/status", token,
                   new UpdateOrderStatusRequest { Status = OrderStatus.Collected }))
        using (var collectedResponse = await _client.SendAsync(collected))
        {
            Assert.Equal(HttpStatusCode.OK, collectedResponse.StatusCode);
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = await db.Orders.IgnoreQueryFilters()
                .SingleAsync(o => o.Id == order.Id && o.BusinessId == businessId);
            Assert.NotNull(row.ReadyAtUtc);
            Assert.Equal(userId, row.ReadyByUserId);
            Assert.NotNull(row.CollectedAtUtc);
            Assert.True(row.CollectedAtUtc >= row.ReadyAtUtc);
        }
    }

    [Fact]
    public async Task Sync_push_Ready_sets_completion_and_pull_returns_them()
    {
        var (token, _, userId) = await RegisterWithUserAsync("SyncComplete");
        var customer = await CreateCustomerAsync(token, "Kofi Mensah");
        var orderId = IdGenerator.NewId();
        var now = DateTimeOffset.UtcNow;
        var lineId = IdGenerator.NewId();
        var dto = new SyncOrderDto(
            orderId,
            customer.Id,
            orderId[^8..].ToUpperInvariant(),
            OrderStatus.Ready,
            null,
            null,
            userId,
            150m,
            null,
            now,
            now,
            [new SyncOrderLineDto(lineId, GarmentTemplate.Shirt, 1, 150m, null, MeasurementUnit.Centimetres, "{}", null, 0)]);

        using var push = Authorized(HttpMethod.Post, "/api/sync/push", token, new SyncPushRequest
        {
            Operations =
            [
                new SyncPushOperation
                {
                    OpId = IdGenerator.NewId(),
                    EntityType = SyncEntityType.Order,
                    EntityId = orderId,
                    Order = dto
                }
            ]
        });
        using var pushResponse = await _client.SendAsync(push);
        Assert.Equal(HttpStatusCode.OK, pushResponse.StatusCode);
        var pushBody = await pushResponse.Content.ReadFromJsonAsync<SyncPushResponse>(JsonOptions);
        var applied = Assert.Single(pushBody!.Results);
        Assert.Equal(SyncOpStatus.Applied, applied.Status);
        Assert.NotNull(applied.Order!.ReadyAtUtc);
        Assert.Equal(userId, applied.Order.ReadyByUserId);
        Assert.Null(applied.Order.CollectedAtUtc);

        using var pull = Authorized(HttpMethod.Post, "/api/sync/pull", token, new SyncPullRequest { Limit = 50 });
        using var pullResponse = await _client.SendAsync(pull);
        Assert.Equal(HttpStatusCode.OK, pullResponse.StatusCode);
        var pullBody = await pullResponse.Content.ReadFromJsonAsync<SyncPullResponse>(JsonOptions);
        var pulled = Assert.Single(pullBody!.Orders, o => o.Id == orderId);
        Assert.NotNull(pulled.ReadyAtUtc);
        Assert.Equal(userId, pulled.ReadyByUserId);
    }

    [Fact]
    public async Task Api_status_back_from_Ready_clears_completion()
    {
        var (token, businessId, userId) = await RegisterWithUserAsync("ClearComplete");
        var customer = await CreateCustomerAsync(token, "Akua Mensah");
        var body = OneLine(customer.Id, 100m);
        body.AssignedToUserId = userId;
        var order = await CreateOrderAsync(token, body);

        using (var ready = Authorized(HttpMethod.Patch, $"/api/orders/{order.Id}/status", token,
                   new UpdateOrderStatusRequest { Status = OrderStatus.Ready }))
        using (var readyResponse = await _client.SendAsync(ready))
        {
            Assert.Equal(HttpStatusCode.OK, readyResponse.StatusCode);
        }

        using (var sewing = Authorized(HttpMethod.Patch, $"/api/orders/{order.Id}/status", token,
                   new UpdateOrderStatusRequest { Status = OrderStatus.Sewing }))
        using (var sewingResponse = await _client.SendAsync(sewing))
        {
            Assert.Equal(HttpStatusCode.OK, sewingResponse.StatusCode);
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = await db.Orders.IgnoreQueryFilters()
            .SingleAsync(o => o.Id == order.Id && o.BusinessId == businessId);
        Assert.Null(row.ReadyAtUtc);
        Assert.Null(row.ReadyByUserId);
        Assert.Null(row.CollectedAtUtc);
    }

    private static CreateOrderRequest OneLine(string customerId, decimal unitPrice) => new()
    {
        CustomerId = customerId,
        TotalAmount = unitPrice,
        Lines =
        [
            new CreateOrderLineRequest
            {
                GarmentTemplate = GarmentTemplate.Shirt,
                Quantity = 1,
                UnitPrice = unitPrice,
                Unit = MeasurementUnit.Centimetres,
                MeasurementFields = new Dictionary<string, decimal?>()
            }
        ]
    };

    private async Task<OrderDetailDto> CreateOrderAsync(string token, CreateOrderRequest body)
    {
        using var request = Authorized(HttpMethod.Post, "/api/orders", token, body);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!;
    }

    private async Task<CustomerDetailDto> CreateCustomerAsync(string token, string name)
    {
        using var request = Authorized(
            HttpMethod.Post,
            "/api/customers",
            token,
            new CreateCustomerRequest(name, "+233245550123", null, null));
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!;
    }

    private async Task<(string AccessToken, string BusinessId, string UserId)> RegisterWithUserAsync(string label)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var register = new RegisterBusinessRequest(
            $"complete{label}{suffix}@ama-stitches.test",
            "Passw0rd!",
            "Ama",
            "Owusu",
            $"Complete Biz {label} {suffix}",
            "+233200000000");
        using var response = await _client.PostAsJsonAsync("/api/auth/register-business", register, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions);
        return (payload!.AccessToken!, payload.User!.BusinessId!, payload.User.UserId);
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        return request;
    }

    private sealed record AuthPayload(string? AccessToken, string? RefreshToken, AuthUserDto? User);
}
