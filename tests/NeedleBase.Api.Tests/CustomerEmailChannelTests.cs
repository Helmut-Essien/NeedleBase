using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Sync;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Email;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

/// <summary>Customer transactional email channel: opt-in, status + receipt (PDF), SMTP-off honesty.</summary>
public class CustomerEmailChannelTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private HttpClient _client;

    public CustomerEmailChannelTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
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

    [Fact]
    public async Task StatusAndReceipt_WhenOptedIn_Queues_WithPdfAttachment()
    {
        var mail = UseEmail();
        var (token, businessId) = await RegisterAsync("ce1");
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245550201", "efua.ce1@example.com");
        await SetEmailConsentAsync(token, customerId, optedIn: true);

        var orderId = await CreateOrderAsync(token, customerId, 800m);
        using var statusReq = Authorized(
            HttpMethod.Patch,
            $"/api/orders/{orderId}/status",
            token,
            new UpdateOrderStatusRequest { Status = OrderStatus.Ready });
        using var statusRes = await _client.SendAsync(statusReq);
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);

        var statusMail = await mail.WaitForAsync("efua.ce1@example.com", "customer_order_status");
        Assert.Contains("Ready", statusMail.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.Null(statusMail.Attachments);

        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(token, orderId, 300m, PaymentMethod.Cash)).Status);
        var receipt = await mail.WaitForAsync("efua.ce1@example.com", "customer_payment_receipt");
        Assert.Contains("Payment receipt", receipt.TextBody);
        Assert.Contains("A PDF copy is attached.", receipt.TextBody);
        Assert.StartsWith("Hello Efua,", receipt.TextBody); // first name, like WhatsApp
        Assert.Contains("Garments:\n1× Shirt — GH₵ 800.00\n", receipt.TextBody);
        Assert.Contains("Thank you,\nAma Stitches ce1 ", receipt.TextBody); // signed by the shop
        Assert.EndsWith("--\nSent with NeedleBase", receipt.TextBody);
        Assert.StartsWith("Hello Efua,", statusMail.TextBody);
        Assert.Contains("Thank you,\nAma Stitches ce1 ", statusMail.TextBody);
        var pdfText = NeedleBase.TestSupport.PdfText.Extract(receipt.Attachments![0].Content);
        Assert.Contains("AMOUNT PAID\nGH₵ 300.00\n", pdfText);
        Assert.Contains("Shirt\n1\nGH₵ 800.00\nGH₵ 800.00\n", pdfText);
        Assert.Contains("+233 20 000 0000\n", pdfText); // keyless register → unlimited: shop phone + PDF
        Assert.NotNull(receipt.Attachments);
        Assert.Single(receipt.Attachments!);
        Assert.Equal("application/pdf", receipt.Attachments![0].ContentType);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(receipt.Attachments[0].Content, 0, 4));

        await using var scope = _factory.Services.CreateAsyncScope();
        // UseEmail rebuilt the host — resolve DB from the same factory root is fine (shared TestDatabase).
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.CurrentBusinessId = businessId;
        var sent = await db.CustomerEmailSents.AsNoTracking()
            .Where(s => s.BusinessId == businessId)
            .ToListAsync();
        Assert.Contains(sent, s => s.Kind == CustomerEmailSent.KindStatus);
        Assert.Contains(sent, s => s.Kind == CustomerEmailSent.KindReceipt);
    }

    [Fact]
    public async Task SmtpOff_DoesNotMarkSent_WhenPaymentRecorded()
    {
        // Default factory: Email not configured.
        _client = _factory.CreateClient();
        var (token, businessId) = await RegisterAsync("ceoff");
        var customerId = await CreateCustomerAsync(token, "Kojo Mensah", "+233245550202", "kojo.ceoff@example.com");
        await SetEmailConsentAsync(token, customerId, optedIn: true);
        var orderId = await CreateOrderAsync(token, customerId, 400m);
        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(token, orderId, 100m, PaymentMethod.Cash)).Status);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.CurrentBusinessId = businessId;
        Assert.Empty(await db.CustomerEmailSents.AsNoTracking()
            .Where(s => s.BusinessId == businessId)
            .ToListAsync());
    }

    [Fact]
    public async Task TwoPaymentsSameSave_PaidSoFarIncludesBoth()
    {
        var mail = UseEmail();
        var (token, businessId) = await RegisterAsync("ce2");
        var customerId = await CreateCustomerAsync(token, "Ama Boateng", "+233245550203", "ama.ce2@example.com");
        await SetEmailConsentAsync(token, customerId, optedIn: true);
        var orderId = await CreateOrderAsync(token, customerId, 500m);

        // Simulate a sync-style batch: two Added payments in one SaveChanges.
        await using (var scope = _factory.WithWebHostBuilder(b =>
                     {
                         b.UseSetting("Email:Host", "smtp.example.test");
                         b.UseSetting("Email:Username", "shop@example.test");
                         b.UseSetting("Email:Password", "not-a-real-password");
                         b.ConfigureTestServices(s => s.AddSingleton<IEmailTransport>(mail));
                     }).Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.CurrentBusinessId = businessId;
            var now = DateTimeOffset.UtcNow;
            db.Payments.Add(Payment.Create(
                IdGenerator.NewId(), businessId, orderId, customerId, 200m, PaymentMethod.Cash, null, now, now));
            db.Payments.Add(Payment.Create(
                IdGenerator.NewId(), businessId, orderId, customerId, 300m, PaymentMethod.MoMo, null, now, now));
            await db.SaveChangesAsync();
        }

        var receipts = new List<EmailMessage>();
        for (var i = 0; i < 40 && receipts.Count < 2; i++)
        {
            receipts = mail.Sent.Where(m => m.Kind == "customer_payment_receipt").ToList();
            if (receipts.Count < 2)
            {
                await Task.Delay(50);
            }
        }

        Assert.Equal(2, receipts.Count);
        Assert.All(receipts, r => Assert.Contains("Paid so far: GH₵ 500.00", r.TextBody));
        Assert.All(receipts, r => Assert.Contains("Paid in full", r.TextBody));
    }

    [Fact]
    public async Task VoidViaApi_SendsOneCorrection_WithVoidedPdf_EvenWhenVoidedTwice()
    {
        var mail = UseEmail();
        var (token, businessId) = await RegisterAsync("cev");
        var to = "efua.cev@example.com";
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245550204", to);
        await SetEmailConsentAsync(token, customerId, optedIn: true);
        var orderId = await CreateOrderAsync(token, customerId, 800m);
        var (_, payment) = await RecordAsync(token, orderId, 300m, PaymentMethod.MoMo);
        await mail.WaitForAsync(to, "customer_payment_receipt");

        await VoidAsync(token, payment!.Id);
        var correction = await mail.WaitForAsync(to, "customer_payment_voided");
        await VoidAsync(token, payment.Id); // second void is a no-op
        await Task.Delay(400);

        Assert.Single(mail.Sent, m => m.ToAddress == to && m.Kind == "customer_payment_voided");
        Assert.StartsWith("Hello Efua,\n\nThis is a correction to a receipt we sent you.", correction.TextBody);
        Assert.Contains("The payment of GH₵ 300.00 (Mobile Money) recorded on ", correction.TextBody);
        Assert.Contains("has been voided.", correction.TextBody);
        Assert.Contains("Paid so far: GH₵ 0.00\nBalance: GH₵ 800.00", correction.TextBody);
        Assert.DoesNotContain("customer typed", correction.TextBody); // the void reason stays private
        var pdf = Assert.Single(correction.Attachments!);
        Assert.EndsWith("-voided.pdf", pdf.FileName);
        Assert.Contains("VOIDED\n", NeedleBase.TestSupport.PdfText.Extract(pdf.Content));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.CurrentBusinessId = businessId;
        Assert.Single(await db.CustomerEmailSents.AsNoTracking()
            .Where(s => s.BusinessId == businessId && s.Kind == CustomerEmailSent.KindReceiptVoid && s.RefId == payment.Id)
            .ToListAsync());
    }

    [Fact]
    public async Task VoidViaSync_SendsOneCorrection_EvenWhenReplayed()
    {
        var mail = UseEmail();
        var (token, _) = await RegisterAsync("cevs");
        var to = "kofi.cevs@example.com";
        var customerId = await CreateCustomerAsync(token, "Kofi Asante", "+233245550205", to);
        await SetEmailConsentAsync(token, customerId, optedIn: true);
        var orderId = await CreateOrderAsync(token, customerId, 500m);

        var now = DateTimeOffset.UtcNow;
        var payment = new SyncPaymentDto(IdGenerator.NewId(), orderId, customerId, 200m, PaymentMethod.Cash, null, now, false, null, null, now, now);
        Assert.Equal(SyncOpStatus.Applied, (await PushAsync(token, PaymentOp(payment))).Status);
        await mail.WaitForAsync(to, "customer_payment_receipt");

        var voided = payment with { IsVoided = true, VoidedAtUtc = now.AddMinutes(1), VoidReason = "wrong order" };
        Assert.Equal(SyncOpStatus.Applied, (await PushAsync(token, PaymentOp(voided))).Status);
        var correction = await mail.WaitForAsync(to, "customer_payment_voided");
        Assert.Equal(SyncOpStatus.Applied, (await PushAsync(token, PaymentOp(voided))).Status); // replay
        await Task.Delay(400);

        Assert.Single(mail.Sent, m => m.ToAddress == to && m.Kind == "customer_payment_voided");
        Assert.StartsWith("Hello Kofi,", correction.TextBody);
        Assert.Contains("The payment of GH₵ 200.00 (Cash) recorded on ", correction.TextBody);
        Assert.Contains("Balance: GH₵ 500.00", correction.TextBody);
        Assert.DoesNotContain("wrong order", correction.TextBody);
    }

    [Fact]
    public async Task Void_WithoutAnEarlierReceiptEmail_SendsNoCorrection()
    {
        var mail = UseEmail();
        var (token, _) = await RegisterAsync("cevn");
        var to = "ama.cevn@example.com";
        var customerId = await CreateCustomerAsync(token, "Ama Boateng", "+233245550206", to);
        var orderId = await CreateOrderAsync(token, customerId, 400m);
        var (_, payment) = await RecordAsync(token, orderId, 100m, PaymentMethod.Cash); // not opted in: no receipt email

        await SetEmailConsentAsync(token, customerId, optedIn: true);
        await VoidAsync(token, payment!.Id);
        await Task.Delay(400);

        Assert.DoesNotContain(mail.Sent, m => m.ToAddress == to);
    }

    [Fact]
    public async Task StarterPlan_ReceiptEmail_HasNoPdfAttachment()
    {
        var mail = UseEmail();
        var (token, businessId) = await RegisterAsync("cest");
        await SetPlanAsync(businessId, PlanCodes.Starter);
        var to = "efua.cest@example.com";
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245550207", to);
        await SetEmailConsentAsync(token, customerId, optedIn: true);
        var orderId = await CreateOrderAsync(token, customerId, 800m);
        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(token, orderId, 300m, PaymentMethod.Cash)).Status);

        var receipt = await mail.WaitForAsync(to, "customer_payment_receipt");
        Assert.Contains("Payment receipt", receipt.TextBody);
        Assert.DoesNotContain("PDF", receipt.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.True(receipt.Attachments is null || receipt.Attachments.Count == 0);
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

    private async Task VoidAsync(string token, string paymentId)
    {
        using var request = Authorized(HttpMethod.Post, $"/api/payments/{paymentId}/void", token,
            new VoidPaymentRequest { Reason = "customer typed wrong amount" });
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static SyncPushOperation PaymentOp(SyncPaymentDto payment) => new()
    {
        OpId = IdGenerator.NewId(),
        EntityType = SyncEntityType.Payment,
        EntityId = payment.Id,
        Payment = payment
    };

    private async Task<SyncPushResult> PushAsync(string token, SyncPushOperation op)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = Authorized(HttpMethod.Post, "/api/sync/push", token, new SyncPushRequest { Operations = [op] });
            using var response = await _client.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < 5)
            {
                // Another test bumped the sync epoch (SYNC_MAINTENANCE): the real client retries too.
                await ApplicationDbContext.WaitForEpochBumpAsync().WaitAsync(TimeSpan.FromSeconds(60));
                await Task.Delay(50);
                continue;
            }

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<SyncPushResponse>(JsonOptions);
            return Assert.Single(body!.Results);
        }
    }

    private async Task<(string AccessToken, string BusinessId)> RegisterAsync(string label)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var register = new RegisterBusinessRequest(
            $"owner{label}{suffix}@ama-stitches.test",
            "Passw0rd!",
            "Ama",
            "Owusu",
            $"Ama Stitches {label} {suffix}",
            "+233200000000");

        using var response = await _client.PostAsJsonAsync("/api/auth/register-business", register, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions);
        Assert.NotNull(payload?.AccessToken);
        Assert.NotNull(payload.User?.BusinessId);
        return (payload.AccessToken, payload.User.BusinessId);
    }

    private async Task<string> CreateCustomerAsync(string token, string name, string phone, string email)
    {
        using var create = Authorized(
            HttpMethod.Post,
            "/api/customers",
            token,
            new CreateCustomerRequest(name, phone, null, null, email: email));
        using var createResponse = await _client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions);
        Assert.NotNull(created);
        return created.Id;
    }

    private async Task SetEmailConsentAsync(string token, string customerId, bool optedIn)
    {
        using var put = Authorized(
            HttpMethod.Put,
            $"/api/customers/{customerId}/email-consent",
            token,
            new SetCustomerEmailConsentRequest { OptedIn = optedIn });
        using var response = await _client.SendAsync(put);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<string> CreateOrderAsync(string token, string customerId, decimal total)
    {
        using var create = Authorized(
            HttpMethod.Post,
            "/api/orders",
            token,
            new CreateOrderRequest
            {
                CustomerId = customerId,
                Lines =
                [
                    new CreateOrderLineRequest
                    {
                        GarmentTemplate = GarmentTemplate.Shirt,
                        Quantity = 1,
                        UnitPrice = total,
                        Unit = MeasurementUnit.Centimetres,
                        MeasurementFields = new Dictionary<string, decimal?>()
                    }
                ]
            });
        using var response = await _client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions);
        Assert.NotNull(order);
        return order.Id;
    }

    private async Task<(HttpStatusCode Status, PaymentDto? Payment)> RecordAsync(
        string token, string orderId, decimal amount, string method)
    {
        using var request = Authorized(
            HttpMethod.Post,
            $"/api/orders/{orderId}/payments",
            token,
            new RecordPaymentRequest { Amount = amount, Method = method });
        using var response = await _client.SendAsync(request);
        var payment = response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions)
            : null;
        return (response.StatusCode, payment);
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

    private sealed record AuthPayload(string AccessToken, AuthUserDto? User);
}
