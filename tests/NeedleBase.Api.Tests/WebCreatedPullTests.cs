using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Sync;
using NeedleBase.Application.Sync;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Api.Tests;

/// <summary>
/// Web-plan WC6: work created through the plain REST endpoints — exactly what the website calls —
/// must arrive intact on a phone's sync pull (customers, orders, payments phases and tombstones),
/// because the phone is where the customer is served. Serialized with the epoch tests.
/// </summary>
[Collection(SyncEpochCollection.Name)]
public class WebCreatedPullTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly HttpClient _client;

    public WebCreatedPullTests(NeedleBaseApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task WebCreated_CustomerOrderPayment_ArriveOnPull()
    {
        var (token, _) = await RegisterAsync("Pull");
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245550301", "efua.pull@example.com");
        var orderId = await CreateOrderAsync(token, customerId, 800m);
        var paymentId = await RecordPaymentAsync(token, orderId, 300m);

        var pulled = await PullAllAsync(token);

        var customer = Assert.Single(pulled.Customers, c => c.Id == customerId);
        Assert.Equal("Efua Mensah", customer.Name);
        Assert.Equal("efua.pull@example.com", customer.Email);

        var order = Assert.Single(pulled.Orders, o => o.Id == orderId);
        Assert.Equal(customerId, order.CustomerId);
        Assert.False(string.IsNullOrWhiteSpace(order.DisplayRef));
        Assert.Equal("New", order.Status);
        Assert.Equal(800m, order.TotalAmount);
        Assert.Single(order.Lines);

        var payment = Assert.Single(pulled.Payments!, p => p.Id == paymentId);
        Assert.Equal(orderId, payment.OrderId);
        Assert.Equal(300m, payment.Amount);
        Assert.Equal(PaymentMethod.MoMo, payment.Method);
        Assert.False(payment.IsVoided);
    }

    [Fact]
    public async Task WebVoidAndCancel_ArriveOnPull()
    {
        var (token, _) = await RegisterAsync("Void");
        var customerId = await CreateCustomerAsync(token, "Ama Serwaa", "+233245550302", null);
        var orderId = await CreateOrderAsync(token, customerId, 800m);
        var paymentId = await RecordPaymentAsync(token, orderId, 300m);
        var first = await PullAllAsync(token); // phone has the originals

        using (var voidRes = await SendAsync(HttpMethod.Post, $"/api/payments/{paymentId}/void", token,
                   new VoidPaymentRequest { Reason = "Wrong amount" }))
        {
            Assert.Equal(HttpStatusCode.OK, voidRes.StatusCode);
        }

        var order = await GetOrderAsync(token, orderId);
        using (var cancelRes = await SendAsync(HttpMethod.Patch, $"/api/orders/{orderId}/status", token,
                   new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled, BaseModifiedUtc = order.DateModifiedUtc }))
        {
            Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);
        }

        var second = await PullAllAsync(token, first.Cursor);
        var payment = Assert.Single(second.Payments!, p => p.Id == paymentId);
        Assert.True(payment.IsVoided);
        Assert.Equal("Wrong amount", payment.VoidReason);
        var cancelled = Assert.Single(second.Orders, o => o.Id == orderId);
        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
    }

    [Fact]
    public async Task WebDeletedCustomer_ArrivesAsTombstone()
    {
        var (token, _) = await RegisterAsync("Del");
        var customerId = await CreateCustomerAsync(token, "Kofi Boateng", "+233245550303", null);
        var first = await PullAllAsync(token);
        Assert.Contains(first.Customers, c => c.Id == customerId);

        using var deleteRes = await SendAsync(HttpMethod.Delete, $"/api/customers/{customerId}", token);
        Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);

        var second = await PullAllAsync(token, first.Cursor);
        Assert.Contains(second.Deleted, d => d.EntityType == SyncEntityType.Customer && d.EntityId == customerId);
    }

    /// <summary>One merged pull (all pages) from a cursor, waiting out any epoch re-stamp like a device would.</summary>
    private async Task<SyncPullResponse> PullAllAsync(string token, string? cursor = null)
    {
        var customers = new List<SyncCustomerDto>();
        var orders = new List<SyncOrderDto>();
        var payments = new List<SyncPaymentDto>();
        var deleted = new List<SyncDeletedItemDto>();
        SyncPullResponse page;
        do
        {
            page = await PullPageAsync(token, cursor);
            customers.AddRange(page.Customers);
            orders.AddRange(page.Orders);
            payments.AddRange(page.Payments ?? []);
            deleted.AddRange(page.Deleted);
            cursor = page.Cursor;
        } while (page.HasMore);

        return new SyncPullResponse(customers, [], orders, deleted, cursor!, false, page.ServerTimeUtc)
        {
            Payments = payments
        };
    }

    private async Task<SyncPullResponse> PullPageAsync(string token, string? cursor)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var response = await SendAsync(HttpMethod.Post, "/api/sync/pull", token,
                new SyncPullRequest { Cursor = cursor, Limit = 200 });
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < 50)
            {
                await NeedleBase.Infrastructure.Persistence.ApplicationDbContext.WaitForEpochBumpAsync()
                    .WaitAsync(TimeSpan.FromSeconds(60));
                await Task.Delay(50);
                continue;
            }

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<SyncPullResponse>(JsonOptions))!;
        }
    }

    private async Task<string> CreateCustomerAsync(string token, string name, string phone, string? email)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest(name, phone, null, null, email: email));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!.Id;
    }

    private async Task<string> CreateOrderAsync(string token, string customerId, decimal total)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customerId,
            TotalAmount = total,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Dress, Quantity = 1, UnitPrice = total,
                    Unit = MeasurementUnit.Centimetres, MeasurementFields = new Dictionary<string, decimal?>()
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!.Id;
    }

    private async Task<string> RecordPaymentAsync(string token, string orderId, decimal amount)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/orders/{orderId}/payments", token,
            new RecordPaymentRequest { Amount = amount, Method = PaymentMethod.MoMo });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions))!.Id;
    }

    private async Task<OrderDetailDto> GetOrderAsync(string token, string orderId)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/api/orders/{orderId}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!;
    }

    private async Task<(string Token, string BusinessId)> RegisterAsync(string label)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var response = await _client.PostAsJsonAsync("/api/auth/register-business",
            new RegisterBusinessRequest($"pull{label}{suffix}@ama-stitches.test", "Passw0rd!", "Ama", "Owusu", $"Pull {label} {suffix}", "+233200000000"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = (await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!;
        return (payload.AccessToken!, payload.User!.BusinessId!);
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
