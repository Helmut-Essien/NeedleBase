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
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Production;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Identity;
using NeedleBase.Infrastructure.Persistence;
using NeedleBase.TestSupport;

namespace NeedleBase.Api.Tests;

/// <summary>Production calendar, workload and job sheets (web-production P1–P5). Shop display is not covered.</summary>
public class ProductionApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly NeedleBaseApiFactory _factory;
    private readonly HttpClient _client;

    public ProductionApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Unassigned_and_pieces_filters()
    {
        var (token, _, userId) = await RegisterAsync("pieces");
        var loose = await CreateOrderAsync(token, assignee: null, quantity: 3);
        var mine = await CreateOrderAsync(token, assignee: userId, quantity: 1);

        using var unassigned = await SendAsync(HttpMethod.Get, "/api/orders?assignedTo=unassigned&includeLines=pieces", token);
        Assert.Equal(HttpStatusCode.OK, unassigned.StatusCode);
        var page = (await unassigned.Content.ReadFromJsonAsync<PaginatedResponse<OrderListItemDto>>(JsonOptions))!;
        var row = Assert.Single(page.Data);
        Assert.Equal(loose.Id, row.Id);
        Assert.Equal(3, row.Pieces);
        Assert.Equal(loose.FittingDate, row.FittingDate);
        Assert.DoesNotContain(page.Data, item => item.Id == mine.Id);

        using var bad = await SendAsync(HttpMethod.Get, "/api/orders?includeLines=notes", token);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(OrderErrorMessages.Validation, await CodeAsync(bad));
    }

    [Fact]
    public async Task Tailor_calendar_is_own_orders_and_another_shop_is_absent()
    {
        var (token, businessId, userId) = await RegisterAsync("cal");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var mine = await CreateOrderAsync(token, assignee: userId, quantity: 1);
        var loose = await CreateOrderAsync(token, assignee: null, quantity: 1);
        var (otherToken, _, _) = await RegisterAsync("cal-other");
        var other = await CreateOrderAsync(otherToken, assignee: null, quantity: 1);
        var tailor = await TokenWithRoleAsync(token, businessId, BusinessRole.Tailor);

        var from = Text(mine.DueDate);
        var to = Text(mine.FittingDate);
        using var response = await SendAsync(HttpMethod.Get, $"/api/production/calendar?from={from}&to={to}", tailor);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var calendar = (await response.Content.ReadFromJsonAsync<ProductionCalendarDto>(JsonOptions))!;
        var refs = calendar.Days.SelectMany(d => d.Entries).Select(e => e.DisplayRef).ToList();
        Assert.Contains(mine.DisplayRef, refs);
        Assert.DoesNotContain(loose.DisplayRef, refs);
        Assert.DoesNotContain(other.DisplayRef, refs);

        using var sheet = await SendAsync(HttpMethod.Get, $"/api/orders/{loose.Id}/job-sheet", tailor);
        Assert.Equal(HttpStatusCode.NotFound, sheet.StatusCode);
        using var otherSheet = await SendAsync(HttpMethod.Get, $"/api/orders/{other.Id}/job-sheet", token);
        Assert.Equal(HttpStatusCode.NotFound, otherSheet.StatusCode);
    }

    [Fact]
    public async Task Starter_is_forbidden_and_workshop_and_lapsed_can_read()
    {
        var (starterToken, starterId, _) = await RegisterAsync("starter");
        await SetPlanAsync(starterId, PlanCodes.Starter);
        var today = Text(BusinessTime.Today(DateTimeOffset.UtcNow));
        using var calendar = await SendAsync(HttpMethod.Get, $"/api/production/calendar?from={today}&to={today}", starterToken);
        Assert.Equal(HttpStatusCode.Forbidden, calendar.StatusCode);
        Assert.Equal(OfficeToolsRules.NotAllowedCode, await CodeAsync(calendar));
        using var workload = await SendAsync(HttpMethod.Get, $"/api/production/workload?from={today}&days=7", starterToken);
        Assert.Equal(HttpStatusCode.Forbidden, workload.StatusCode);
        Assert.Equal(OfficeToolsRules.NotAllowedCode, await CodeAsync(workload));

        var (owner, businessId, _) = await RegisterAsync("workshop");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        using var allowed = await SendAsync(HttpMethod.Get, $"/api/production/workload?from={today}&days=7", owner);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var tailor = await TokenWithRoleAsync(owner, businessId, BusinessRole.Tailor);
        using var tailorWorkload = await SendAsync(HttpMethod.Get, $"/api/production/workload?from={today}&days=7", tailor);
        Assert.Equal(HttpStatusCode.Forbidden, tailorWorkload.StatusCode);
        Assert.Equal(ProductionRules.WorkloadForbiddenCode, await CodeAsync(tailorWorkload));

        await LapseAsync(businessId);
        using var lapsed = await SendAsync(HttpMethod.Get, $"/api/production/calendar?from={today}&to={today}", owner);
        Assert.Equal(HttpStatusCode.OK, lapsed.StatusCode);
    }

    [Fact]
    public async Task Job_sheet_pdf_has_measurements_and_not_the_phone_or_the_price()
    {
        var (token, _, userId) = await RegisterAsync("sheet");
        var order = await CreateOrderAsync(token, assignee: userId, quantity: 2);
        using var response = await SendAsync(HttpMethod.Get, $"/api/orders/{order.Id}/job-sheet.pdf", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = PdfText.Extract(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains(order.DisplayRef, text);
        Assert.Contains("Customer: Efua", text);
        Assert.Contains("Bust: 92 cm", text);
        Assert.Contains("Notes", text);
        Assert.DoesNotContain("GH₵", text);
        Assert.DoesNotContain("240009999", text);
        Assert.DoesNotContain("180", text);

        var ids = string.Join("&", Enumerable.Range(0, 51).Select(i => "id=01HZZZZZZZZZZZZZZZZZZZZZ" + i.ToString("00")));
        using var tooMany = await SendAsync(HttpMethod.Get, "/api/orders/job-sheets.pdf?" + ids, token);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal(OrderErrorMessages.Validation, await CodeAsync(tooMany));
    }

    private async Task<MadeOrder> CreateOrderAsync(string token, string? assignee, int quantity)
    {
        using var customerResponse = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest("Efua Mensah", "+233240009999", null, null));
        Assert.Equal(HttpStatusCode.Created, customerResponse.StatusCode);
        var customer = (await customerResponse.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!;
        var due = BusinessTime.Today(DateTimeOffset.UtcNow);
        using var response = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customer.Id,
            TotalAmount = quantity * 90m,
            DueDate = due,
            FittingDate = due.AddDays(1),
            Notes = "Rush please",
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Dress,
                    Quantity = quantity,
                    UnitPrice = 90m,
                    Unit = MeasurementUnit.Centimetres,
                    MeasurementFields = new Dictionary<string, decimal?> { ["bust"] = 92m },
                    Notes = "Leave a hem"
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var detail = (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!;
        if (assignee is not null)
        {
            using var assign = await SendAsync(HttpMethod.Patch, $"/api/orders/{detail.Id}/assignee", token,
                new UpdateOrderAssigneeRequest { AssignedToUserId = assignee });
            Assert.Equal(HttpStatusCode.OK, assign.StatusCode);
        }

        return new MadeOrder(detail.Id, detail.DisplayRef, due, due.AddDays(1));
    }

    private async Task<(string Token, string BusinessId, string UserId)> RegisterAsync(string label)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var response = await _client.PostAsJsonAsync("/api/auth/register-business",
            new RegisterBusinessRequest($"prod{label}{suffix}@ama-stitches.test", "Passw0rd!", "Ama", "Owusu", $"Production {label} {suffix}", "+233200000000"), JsonOptions);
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
        var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
        business.AttachLicense(
            "protected-test-key",
            "…TEST",
            new LicenseCheck(true, "ok", "lic-plan", planCode, false, false),
            DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<NeedleBase.Infrastructure.Licensing.LicenseService>().Invalidate(businessId);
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
        scope.ServiceProvider.GetRequiredService<NeedleBase.Infrastructure.Licensing.LicenseService>().Invalidate(businessId);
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

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private sealed record MadeOrder(string Id, string DisplayRef, DateOnly DueDate, DateOnly FittingDate);

    private sealed record AuthPayload(string? AccessToken, string? RefreshToken, AuthUserDto? User);
}
