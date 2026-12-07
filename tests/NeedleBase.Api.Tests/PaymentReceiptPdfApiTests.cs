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
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Identity;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

/// <summary>
/// Web-plan WC4: GET api/payments/{id}/receipt.pdf — the A5 receipt (same as the phone share and the
/// receipt email). Owner/Manager only; PDF receipts come with Workshop and Production; another shop's
/// payment reads as not found.
/// </summary>
public class PaymentReceiptPdfApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private readonly HttpClient _client;

    public PaymentReceiptPdfApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Workshop_RendersPdfReceipt_WithAmounts()
    {
        var (token, businessId, _) = await RegisterAsync("Wk");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var (paymentId, _) = await SeedOrderWithPaymentAsync(token, 800m, 300m);

        using var response = await SendAsync(HttpMethod.Get, $"/api/payments/{paymentId}/receipt.pdf", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 4);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        var text = NeedleBase.TestSupport.PdfText.Extract(bytes);
        Assert.Contains("Payment receipt", text);
        Assert.Contains("GH₵ 300.00", text);
        Assert.Contains("GH₵ 500.00", text); // still left
        Assert.Contains("Efua Mensah", text);
    }

    [Fact]
    public async Task Starter_Gets403_WithPlanCode()
    {
        var (token, businessId, _) = await RegisterAsync("St");
        var (paymentId, _) = await SeedOrderWithPaymentAsync(token, 800m, 300m);
        await SetPlanAsync(businessId, PlanCodes.Starter);

        using var response = await SendAsync(HttpMethod.Get, $"/api/payments/{paymentId}/receipt.pdf", token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("PDF_RECEIPTS_NOT_ALLOWED", await CodeAsync(response));
    }

    [Fact]
    public async Task Tailor_Gets403_MissingAndOtherShopsPayment_404()
    {
        var (token, businessId, _) = await RegisterAsync("Tl");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var (paymentId, _) = await SeedOrderWithPaymentAsync(token, 800m, 300m);

        var tailor = await TokenWithRoleAsync(token, businessId, BusinessRole.Tailor);
        using var tailorResponse = await SendAsync(HttpMethod.Get, $"/api/payments/{paymentId}/receipt.pdf", tailor);
        Assert.Equal(HttpStatusCode.Forbidden, tailorResponse.StatusCode);
        Assert.Equal("PAYMENT_FORBIDDEN", await CodeAsync(tailorResponse));

        using var missingResponse = await SendAsync(HttpMethod.Get, $"/api/payments/{IdGenerator.NewId()}/receipt.pdf", token);
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);

        var (otherToken, otherBusinessId, _) = await RegisterAsync("Ot");
        await SetPlanAsync(otherBusinessId, PlanCodes.Workshop);
        using var otherResponse = await SendAsync(HttpMethod.Get, $"/api/payments/{paymentId}/receipt.pdf", otherToken);
        Assert.Equal(HttpStatusCode.NotFound, otherResponse.StatusCode);
    }

    [Fact]
    public async Task VoidedPayment_ReceiptShowsVoided()
    {
        var (token, businessId, _) = await RegisterAsync("Vd");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var (paymentId, orderId) = await SeedOrderWithPaymentAsync(token, 800m, 300m);
        using (var voidResponse = await SendAsync(HttpMethod.Post, $"/api/payments/{paymentId}/void", token, new VoidPaymentRequest { Reason = "Wrong amount" }))
        {
            Assert.Equal(HttpStatusCode.OK, voidResponse.StatusCode);
        }

        using var response = await SendAsync(HttpMethod.Get, $"/api/payments/{paymentId}/receipt.pdf", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = NeedleBase.TestSupport.PdfText.Extract(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("VOIDED", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GH₵ 800.00", text); // everything is left again
    }

    private async Task<(string PaymentId, string OrderId)> SeedOrderWithPaymentAsync(string token, decimal total, decimal pay)
    {
        using var customerResponse = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest("Efua Mensah", "+233245550201", null, null));
        Assert.Equal(HttpStatusCode.Created, customerResponse.StatusCode);
        var customerId = (await customerResponse.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!.Id;

        using var orderResponse = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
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
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);
        var orderId = (await orderResponse.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!.Id;

        using var payResponse = await SendAsync(HttpMethod.Post, $"/api/orders/{orderId}/payments", token,
            new RecordPaymentRequest { Amount = pay, Method = PaymentMethod.MoMo });
        Assert.Equal(HttpStatusCode.Created, payResponse.StatusCode);
        var paymentId = (await payResponse.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions))!.Id;
        return (paymentId, orderId);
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
            new RegisterBusinessRequest($"receipt{label}{suffix}@ama-stitches.test", "Passw0rd!", "Ama", "Owusu", $"Receipt {label} {suffix}", "+233200000000"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = (await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!;
        using var me = await SendAsync(HttpMethod.Get, "/api/me", payload.AccessToken!);
        using var doc = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        return (payload.AccessToken!, payload.User!.BusinessId!, doc.RootElement.GetProperty("userId").GetString()!);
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
