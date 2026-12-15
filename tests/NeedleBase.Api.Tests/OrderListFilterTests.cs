using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Identity;

namespace NeedleBase.Api.Tests;

/// <summary>Web-plan O1: the <c>GET api/orders</c> filter set (dates, totals, balance, overdue, multi-status, sorts).</summary>
public partial class OrderEndpointTests
{
    private async Task<List<string>> ListIdsAsync(string token, string query)
    {
        using var request = Authorized(HttpMethod.Get, "/api/orders?" + query, token);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PaginatedResponse<OrderListItemDto>>(JsonOptions);
        return page!.Data.Select(o => o.Id).ToList();
    }

    private async Task PayAsync(string token, string orderId, decimal amount)
    {
        using var request = Authorized(
            HttpMethod.Post, $"/api/orders/{orderId}/payments", token,
            new RecordPaymentRequest { Amount = amount, Method = PaymentMethod.Cash });
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private async Task SetOrderStatusAsync(string token, string orderId, string status)
    {
        using var request = Authorized(
            HttpMethod.Patch, $"/api/orders/{orderId}/status", token,
            new UpdateOrderStatusRequest { Status = status });
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// A: 200, due yesterday, unpaid. B: 500, due tomorrow, paid in full. C: 900, due next week, 100 paid.
    /// D: 50, cancelled (never owes). All created today for one customer.
    /// </summary>
    private async Task<(string A, string B, string C, string D, DateOnly Today)> FilterShopAsync(string token)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var customer = await CreateCustomerAsync(token, "Efua Mensah");

        var bodyA = OneLine(customer.Id, 200m);
        bodyA.DueDate = today.AddDays(-1);
        var a = await CreateOrderAsync(token, bodyA);

        var bodyB = OneLine(customer.Id, 500m);
        bodyB.DueDate = today.AddDays(1);
        var b = await CreateOrderAsync(token, bodyB);
        await PayAsync(token, b.Id, 500m);

        var bodyC = OneLine(customer.Id, 900m);
        bodyC.DueDate = today.AddDays(7);
        var c = await CreateOrderAsync(token, bodyC);
        await PayAsync(token, c.Id, 100m);

        var bodyD = OneLine(customer.Id, 50m);
        bodyD.DueDate = today.AddDays(7);
        var d = await CreateOrderAsync(token, bodyD);
        await SetOrderStatusAsync(token, d.Id, OrderStatus.Cancelled);

        return (a.Id, b.Id, c.Id, d.Id, today);
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A token for the same (active) member with another role claim, as a staff invite would issue.</summary>
    private async Task<string> TokenWithRoleForOrdersAsync(string ownerToken, string businessId, string role)
    {
        using var me = Authorized(HttpMethod.Get, "/api/me", ownerToken);
        using var meResponse = await _client.SendAsync(me);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        using var doc = JsonDocument.Parse(await meResponse.Content.ReadAsStringAsync());
        var userId = doc.RootElement.GetProperty("userId").GetString()!;
        using var scope = _factory.Services.CreateScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId))!;
        return scope.ServiceProvider.GetRequiredService<ITokenService>()
            .CreateAccessToken(user.Id, user.Email!, user.UserName!, user.SecurityStamp ?? string.Empty, true, businessId, role);
    }

    [Fact]
    public async Task OrderList_DueCreatedTotalAndOverdueFilters()
    {
        var (token, _) = await RegisterAsync("O1Dates");
        var (a, b, c, _, today) = await FilterShopAsync(token);

        var dueWindow = await ListIdsAsync(token, $"dueFrom={Day(today)}&dueTo={Day(today.AddDays(1))}");
        Assert.Contains(b, dueWindow);
        Assert.DoesNotContain(a, dueWindow);
        Assert.DoesNotContain(c, dueWindow);

        var overdue = await ListIdsAsync(token, "overdue=true");
        Assert.Contains(a, overdue);
        Assert.DoesNotContain(b, overdue);
        Assert.DoesNotContain(c, overdue);

        var notOverdueFlagOff = await ListIdsAsync(token, "overdue=false");
        Assert.Contains(b, notOverdueFlagOff);

        var totals = await ListIdsAsync(token, "minTotal=400&maxTotal=600");
        Assert.Equal([b], totals);

        var createdToday = await ListIdsAsync(token, $"createdFrom={Day(today)}&createdTo={Day(today)}");
        Assert.Contains(a, createdToday);
        Assert.Contains(c, createdToday);

        var createdTomorrow = await ListIdsAsync(token, $"createdFrom={Day(today.AddDays(1))}");
        Assert.Empty(createdTomorrow);
    }

    [Fact]
    public async Task OrderList_HasBalance_OwnerSeesOwingOnly_TailorIgnoresIt()
    {
        var (token, businessId) = await RegisterAsync("O1Balance");
        var (a, b, c, d, _) = await FilterShopAsync(token);

        var owing = await ListIdsAsync(token, "hasBalance=true");
        Assert.Contains(a, owing);
        Assert.Contains(c, owing);
        Assert.DoesNotContain(b, owing);
        Assert.DoesNotContain(d, owing);

        var unfiltered = await ListIdsAsync(token, "hasBalance=false");
        Assert.Contains(b, unfiltered);

        // Tailors never see money: the flag must not narrow (or widen) their list, and never 403.
        var tailorToken = await TokenWithRoleForOrdersAsync(token, businessId, BusinessRole.Tailor);
        var tailorList = await ListIdsAsync(tailorToken, "hasBalance=true");
        Assert.Contains(b, tailorList);
        Assert.Contains(a, tailorList);
    }

    [Fact]
    public async Task OrderList_MultiStatusAndSorts()
    {
        var (token, _) = await RegisterAsync("O1Sort");
        var (a, b, c, d, _) = await FilterShopAsync(token);
        await SetOrderStatusAsync(token, b, OrderStatus.Cutting);
        await SetOrderStatusAsync(token, c, OrderStatus.Sewing);

        var multi = await ListIdsAsync(token, "status=New,Sewing");
        Assert.Contains(a, multi);
        Assert.Contains(c, multi);
        Assert.DoesNotContain(b, multi);
        Assert.DoesNotContain(d, multi);

        var open = await ListIdsAsync(token, "status=open");
        Assert.DoesNotContain(d, open);
        Assert.Contains(a, open);

        Assert.Equal([c, b, a, d], await ListIdsAsync(token, "sort=total"));
        Assert.Equal([a, b, c, d], await ListIdsAsync(token, "sort=old"));
    }

    [Fact]
    public async Task OrderList_SortByCustomerName()
    {
        var (token, _) = await RegisterAsync("O1CustSort");
        var zoe = await CreateCustomerAsync(token, "Zoe Appiah");
        var ama = await CreateCustomerAsync(token, "Ama Serwaa");
        var zoeOrder = await CreateOrderAsync(token, OneLine(zoe.Id, 100m));
        var amaOrder = await CreateOrderAsync(token, OneLine(ama.Id, 100m));

        var sorted = await ListIdsAsync(token, "sort=customer");
        Assert.Equal([amaOrder.Id, zoeOrder.Id], sorted);
    }

    [Theory]
    [InlineData("dueFrom=2026-13-03")]
    [InlineData("dueFrom=03-12-2026")]
    [InlineData("dueFrom=2019-12-31")]
    [InlineData("dueTo=2026-02-30")]
    [InlineData("dueFrom=2026-12-10&dueTo=2026-12-03")]
    [InlineData("createdFrom=2026-12-10&createdTo=2026-12-03")]
    [InlineData("fittingFrom=2026-13-03")]
    [InlineData("fittingFrom=2026-12-10&fittingTo=2026-12-03")]
    [InlineData("minTotal=600&maxTotal=500")]
    [InlineData("minTotal=-1")]
    [InlineData("maxTotal=-5")]
    public async Task OrderList_BadFilters_Return400ValidationFailed(string query)
    {
        var (token, _) = await RegisterAsync("O1Bad");
        using var request = Authorized(HttpMethod.Get, "/api/orders?" + query, token);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await ReadCodeAsync(response));
    }

    [Fact]
    public async Task OrderList_Filters_StayInTheCallersShop()
    {
        var (tokenA, _) = await RegisterAsync("O1TenantA");
        var (tokenB, _) = await RegisterAsync("O1TenantB");
        var (a, _, _, _, _) = await FilterShopAsync(tokenA);

        var otherShop = await ListIdsAsync(tokenB, "overdue=true&hasBalance=true&minTotal=1");
        Assert.DoesNotContain(a, otherShop);
    }
}
