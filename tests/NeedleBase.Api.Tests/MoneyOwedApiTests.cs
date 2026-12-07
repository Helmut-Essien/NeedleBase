using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Audit;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Owed;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Owed;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Identity;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

/// <summary>Web-owes OW1: GET api/money/owed — balances, filters, sort, role gate, overpaid, read-only.</summary>
public class MoneyOwedApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private readonly HttpClient _client;

    public MoneyOwedApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static DateOnly Today => BusinessTime.Today(DateTimeOffset.UtcNow);

    [Fact]
    public async Task List_BalancesMatchOrderPayments_AndExcludesCancelled_SeparatesOverpaid()
    {
        var (token, businessId, _) = await RegisterAsync("Bal");
        var unpaid = await CreateOrderAsync(token, "Aba Mensah", "+233245550101", 500m, Today.AddDays(-5));
        var partial = await CreateOrderAsync(token, "Efua Boateng", "+233245550102", 800m, Today.AddDays(-40));
        var (payOk, payment, _) = await RecordAsync(token, partial, 300m);
        Assert.Equal(HttpStatusCode.Created, payOk);
        var voidedOrder = await CreateOrderAsync(token, "Kofi Owusu", "+233245550103", 200m, Today.AddDays(-2));
        var (voidPayOk, voidPay, _) = await RecordAsync(token, voidedOrder, 50m);
        Assert.Equal(HttpStatusCode.Created, voidPayOk);
        await VoidAsync(token, voidPay!.Id, "Wrong amount");
        var collected = await CreateOrderAsync(token, "Ama Darko", "+233245550104", 150m, Today.AddDays(-3));
        await SetStatusAsync(token, collected, OrderStatus.Collected);
        var cancelled = await CreateOrderAsync(token, "Yaw Asare", "+233245550105", 999m, Today.AddDays(-1));
        await SetStatusAsync(token, cancelled, OrderStatus.Cancelled);
        var overpaid = await CreateOrderAsync(token, "Serwaa Adjei", "+233245550106", 100m, Today.AddDays(-1));
        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(token, overpaid, 100m)).Status);
        await InsertPaymentAsync(businessId, overpaid, 25m);

        var list = await OwedAsync(token, "");
        Assert.Equal(500m + 500m + 200m + 150m, list.TotalOwed);
        Assert.Equal(4, list.CustomerCount);
        Assert.Equal(4, list.OrderCount);
        Assert.Single(list.Overpaid);
        Assert.Equal(25m, list.Overpaid[0].Overpaid);
        Assert.Equal(overpaid, list.Overpaid[0].OrderId);
        Assert.DoesNotContain(list.Items.Data, c => c.Orders.Any(o => o.OrderId == cancelled));

        foreach (var customer in list.Items.Data)
        {
            foreach (var order in customer.Orders)
            {
                var payments = await GetOrderPaymentsAsync(token, order.OrderId);
                Assert.Equal(payments.TotalAmount - payments.PaidAmount, order.Balance);
                Assert.Equal(order.Balance, order.TotalAmount - order.PaidAmount);
            }
        }

        var collectedRow = list.Items.Data.Single(c => c.Orders.Any(o => o.OrderId == collected));
        Assert.True(collectedRow.HasCollectedUnpaid);
        Assert.Contains(collectedRow.Orders, o => o.IsCollectedUnpaid);

        _ = payment;
        _ = unpaid;
    }

    [Fact]
    public async Task Filters_Sort_AndPaging()
    {
        var (token, _, _) = await RegisterAsync("Flt");
        var oldBig = await CreateOrderAsync(token, "Zizi Mensah", "+233245550201", 900m, Today.AddDays(-100));
        var mid = await CreateOrderAsync(token, "Aba Boateng", "+233245550202", 200m, Today.AddDays(-20));
        var collected = await CreateOrderAsync(token, "Efua Owusu", "+233245550203", 100m, Today.AddDays(-10));
        await SetStatusAsync(token, collected, OrderStatus.Collected);
        var future = await CreateOrderAsync(token, "Kofi Adjei", "+233245550204", 50m, Today.AddDays(14));

        var oldest = await OwedAsync(token, "sort=oldest");
        Assert.Equal(["Zizi Mensah", "Aba Boateng", "Efua Owusu", "Kofi Adjei"], oldest.Items.Data.Select(c => c.Name).ToList());

        var biggest = await OwedAsync(token, "sort=biggest");
        Assert.Equal(900m, biggest.Items.Data[0].TotalOwed);

        var byName = await OwedAsync(token, "sort=name");
        Assert.Equal("Aba Boateng", byName.Items.Data[0].Name);

        var collectedOnly = await OwedAsync(token, "collectedOnly=true");
        Assert.Equal(100m, collectedOnly.TotalOwed);
        Assert.All(collectedOnly.Items.Data, c => Assert.True(c.HasCollectedUnpaid));

        var ageOver90 = await OwedAsync(token, $"age={OwedAge.Over90}");
        Assert.Equal(oldBig, Assert.Single(ageOver90.Items.Data.SelectMany(c => c.Orders)).OrderId);

        var notDue = await OwedAsync(token, $"age={OwedAge.NotDueYet}");
        Assert.Equal(future, Assert.Single(notDue.Items.Data.SelectMany(c => c.Orders)).OrderId);

        var minAmount = await OwedAsync(token, "minAmount=500");
        Assert.Equal(900m, minAmount.TotalOwed);

        var statusCollected = await OwedAsync(token, "status=collected");
        Assert.Equal(collected, Assert.Single(statusCollected.Items.Data.SelectMany(c => c.Orders)).OrderId);

        var search = await OwedAsync(token, "customer=Zizi");
        Assert.Equal("Zizi Mensah", Assert.Single(search.Items.Data).Name);

        var page1 = await OwedAsync(token, "sort=name&page=1&pageSize=2");
        Assert.Equal(2, page1.Items.Data.Count);
        Assert.Equal(4, page1.Items.TotalCount);
        Assert.True(page1.Items.HasNext);
        var page2 = await OwedAsync(token, "sort=name&page=2&pageSize=2");
        Assert.Equal(2, page2.Items.Data.Count);
        Assert.False(page2.Items.HasNext);
        Assert.Empty(page1.Items.Data.Select(c => c.CustomerId).Intersect(page2.Items.Data.Select(c => c.CustomerId)));

        Assert.Equal(OwedAge.All.Count, page1.ByAge.Count);
        Assert.Contains(page1.ByAge, b => b.Bucket == OwedAge.Over90 && b.CustomerCount == 1);

        _ = mid;
    }

    [Fact]
    public async Task BadFilters_Are400_MoneyFilterInvalid()
    {
        var (token, _, _) = await RegisterAsync("Bad");
        await AssertCodeAsync(token, "age=nope", HttpStatusCode.BadRequest, "MONEY_FILTER_INVALID");
        await AssertCodeAsync(token, "status=sewing", HttpStatusCode.BadRequest, "MONEY_FILTER_INVALID");
        await AssertCodeAsync(token, "sort=random", HttpStatusCode.BadRequest, "MONEY_FILTER_INVALID");
        await AssertCodeAsync(token, "minAmount=-1", HttpStatusCode.BadRequest, "MONEY_FILTER_INVALID");
        await AssertCodeAsync(token, "minAmount=100&maxAmount=50", HttpStatusCode.BadRequest, "MONEY_FILTER_INVALID");
    }

    [Fact]
    public async Task Tailor_Is403_ManagerOk()
    {
        var (owner, businessId, _) = await RegisterAsync("Role");
        await CreateOrderAsync(owner, "Efua Mensah", "+233245550301", 100m, null);
        var tailor = await TokenWithRoleAsync(owner, businessId, BusinessRole.Tailor);
        await AssertCodeAsync(tailor, "", HttpStatusCode.Forbidden, "MONEY_FORBIDDEN");

        var manager = await TokenWithRoleAsync(owner, businessId, BusinessRole.Manager);
        var list = await OwedAsync(manager, "");
        Assert.Equal(100m, list.TotalOwed);
    }

    [Fact]
    public async Task ReadOnlyShop_CanStillList()
    {
        var fake = new FakeLicensePlatform
        {
            Answer = _ => LicensePlatformOutcome.Judged(new LicenseCheck(true, "ok", "lic-1", PlanCodes.Workshop, false, false,
                DateTimeOffset.UtcNow.AddDays(200), DateTimeOffset.UtcNow.AddHours(12), DateTimeOffset.UtcNow.AddDays(3), "header.payload.sig"), true)
        };
        using var factory = _factory.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Platform:RequireLicenseKey"] = "true",
                ["Platform:LockGraceDays"] = "7"
            }));
            b.ConfigureTestServices(s =>
            {
                s.AddSingleton<ILicensePlatform>(fake);
                foreach (var d in s.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(LicenseRecheckWorker)).ToList())
                {
                    s.Remove(d);
                }
            });
        });
        var client = factory.CreateClient();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var register = await client.PostAsJsonAsync("/api/auth/register-business",
            new RegisterBusinessRequest($"owedro{suffix}@ama-stitches.test", "Passw0rd!", "Ama", "Owusu", $"Owed RO {suffix}", "+233200000000", "NB-KEY-OWED-RO"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        var payload = (await register.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!;
        var token = payload.AccessToken!;
        var businessId = payload.User!.BusinessId!;

        var customer = await PostAsync<CustomerDetailDto>(client, token, "/api/customers",
            new CreateCustomerRequest("Efua Mensah", "+233245550401", null, null));
        var order = await PostAsync<OrderDetailDto>(client, token, "/api/orders", new CreateOrderRequest
        {
            CustomerId = customer.Id,
            TotalAmount = 120m,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Dress, Quantity = 1, UnitPrice = 120m,
                    Unit = MeasurementUnit.Centimetres, MeasurementFields = new Dictionary<string, decimal?>()
                }
            ]
        });

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
            var since = DateTimeOffset.UtcNow.AddDays(-30);
            business.RecordLicenseCheck(new LicenseCheck(false, "expired"), since);
            await db.SaveChangesAsync();
            await db.Businesses.Where(b => b.Id == businessId)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.LicenseInvalidSinceUtc, since).SetProperty(b => b.LicenseGraceUntilUtc, since));
            scope.ServiceProvider.GetRequiredService<LicenseService>().Invalidate(businessId);
        }

        using var owed = await SendWith(client, HttpMethod.Get, "/api/money/owed", token);
        Assert.Equal(HttpStatusCode.OK, owed.StatusCode);
        var list = (await owed.Content.ReadFromJsonAsync<OwedListResponse>(JsonOptions))!;
        Assert.Equal(120m, list.TotalOwed);
        Assert.Equal(order.Id, Assert.Single(list.Items.Data.SelectMany(c => c.Orders)).OrderId);
    }

    [Fact]
    public async Task Reminder_RecordsAudit_AndListShowsRemindedToday()
    {
        var (token, businessId, _) = await RegisterAsync("Rem");
        var orderId = await CreateOrderAsync(token, "Efua Mensah", "+233245550501", 300m, Today.AddDays(-5));
        var before = await OwedAsync(token, "");
        var customer = Assert.Single(before.Items.Data);
        Assert.Null(customer.LastReminderAt);
        Assert.Equal("Not reminded yet", customer.LastReminderDisplay);
        Assert.Contains("GH₵ 300.00 is still to be paid for order #", customer.ReminderText);
        Assert.Contains(" If you have already paid, please ignore this message.", customer.EmailBody);
        Assert.EndsWith("payment reminder for order #" + customer.Orders[0].DisplayRef, customer.EmailSubject);

        using var post = await SendAsync(HttpMethod.Post, "/api/money/reminders", token,
            new RecordReminderRequest { CustomerId = customer.CustomerId, Channel = "whatsapp" });
        Assert.Equal(HttpStatusCode.NoContent, post.StatusCode);

        var after = await OwedAsync(token, "");
        var reminded = Assert.Single(after.Items.Data);
        Assert.NotNull(reminded.LastReminderAt);
        Assert.Equal("Reminded today", reminded.LastReminderDisplay);
        Assert.Equal(orderId, reminded.Orders[0].OrderId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.CurrentBusinessId = businessId;
        var row = Assert.Single(await db.AuditEvents.Where(e => e.Action == AuditActions.ReminderOpened).ToListAsync());
        Assert.Equal(customer.CustomerId, row.CustomerId);
        Assert.Equal(customer.CustomerId, row.EntityId);
    }

    [Fact]
    public async Task Reminder_AppearsInActivity_ByGroupAndCustomer()
    {
        var (token, _, _) = await RegisterAsync("RemAct");
        await CreateOrderAsync(token, "Efua Mensah", "+233245550701", 100m, null);
        var customerId = Assert.Single((await OwedAsync(token, "")).Items.Data).CustomerId;

        using var post = await SendAsync(HttpMethod.Post, "/api/money/reminders", token,
            new RecordReminderRequest { CustomerId = customerId, Channel = "email" });
        Assert.Equal(HttpStatusCode.NoContent, post.StatusCode);

        using var groupResponse = await SendAsync(HttpMethod.Get, "/api/audit?action=money.", token);
        Assert.Equal(HttpStatusCode.OK, groupResponse.StatusCode);
        var group = (await groupResponse.Content.ReadFromJsonAsync<PaginatedResponse<AuditEventDto>>(JsonOptions))!;
        var row = Assert.Single(group.Data);
        Assert.Equal(AuditActions.ReminderOpened, row.Action);
        Assert.Equal("Payment reminder opened", row.ActionDisplay);
        Assert.Equal(customerId, row.CustomerId);
        Assert.Equal("Opened an email payment reminder", row.Summary);

        using var exactResponse = await SendAsync(HttpMethod.Get, $"/api/audit?customerId={customerId}&action={AuditActions.ReminderOpened}", token);
        Assert.Equal(HttpStatusCode.OK, exactResponse.StatusCode);
        var exact = (await exactResponse.Content.ReadFromJsonAsync<PaginatedResponse<AuditEventDto>>(JsonOptions))!;
        Assert.Single(exact.Data);
    }

    [Fact]
    public async Task Reminder_BadChannel400_UnknownCustomer404_Tailor403()
    {
        var (token, businessId, _) = await RegisterAsync("RemBad");
        await CreateOrderAsync(token, "Efua Mensah", "+233245550601", 100m, null);
        var customerId = Assert.Single((await OwedAsync(token, "")).Items.Data).CustomerId;

        using var badChannel = await SendAsync(HttpMethod.Post, "/api/money/reminders", token,
            new RecordReminderRequest { CustomerId = customerId, Channel = "sms" });
        Assert.Equal(HttpStatusCode.BadRequest, badChannel.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeAsync(badChannel));

        using var unknown = await SendAsync(HttpMethod.Post, "/api/money/reminders", token,
            new RecordReminderRequest { CustomerId = "01JUNKJUNKJUNKJUNKJUNKJUNK", Channel = "email" });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("CUSTOMER_NOT_FOUND", await CodeAsync(unknown));

        var tailor = await TokenWithRoleAsync(token, businessId, BusinessRole.Tailor);
        using var tailorPost = await SendAsync(HttpMethod.Post, "/api/money/reminders", tailor,
            new RecordReminderRequest { CustomerId = customerId, Channel = "email" });
        Assert.Equal(HttpStatusCode.Forbidden, tailorPost.StatusCode);
        Assert.Equal("MONEY_FORBIDDEN", await CodeAsync(tailorPost));
    }

    [Fact]
    public async Task Statement_HandWorkedExample_VoidedShownNotCounted_CancelledRemoved()
    {
        var (token, businessId, _) = await RegisterAsync("Stmt");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245550801");
        var orderA = await CreateOrderForAsync(token, customerId, 300m);
        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(token, orderA, 100m)).Status);
        var (_, voidMe, _) = await RecordAsync(token, orderA, 50m);
        await VoidAsync(token, voidMe!.Id, "Wrong amount");
        var orderB = await CreateOrderForAsync(token, customerId, 200m);
        await SetStatusAsync(token, orderB, OrderStatus.Cancelled);

        var statement = await StatementAsync(token, customerId, "");
        Assert.Equal("Efua Mensah", statement.CustomerName);
        Assert.Equal("All time", statement.PeriodLabel);
        Assert.Equal(0m, statement.OpeningBalance);
        Assert.Equal(200m, statement.ClosingBalance);
        Assert.Equal("Balance owed GH₵ 200.00", statement.ClosingLabel);
        // Chronological: order A taken, GH₵ 100 paid, GH₵ 50 voided, order B taken, order B cancelled.
        Assert.Equal(
            [CustomerStatement.KindOrderTaken, CustomerStatement.KindPayment, CustomerStatement.KindPaymentVoided,
             CustomerStatement.KindOrderTaken, CustomerStatement.KindOrderCancelled],
            statement.Lines.Select(l => l.Kind).ToList());
        Assert.Equal([300m, 200m, 200m, 400m, 200m], statement.Lines.Select(l => l.RunningBalance).ToList());
        Assert.True(statement.Lines.Single(l => l.IsVoided).IsVoided);
        Assert.Equal(2, statement.Orders.Count);
        Assert.Equal(100m, statement.Orders.Single(o => o.OrderId == orderA).PaidAmount);
        Assert.Equal("Cancelled", statement.Orders.Single(o => o.OrderId == orderB).Status);

        // Period starting tomorrow: everything folds into the opening balance.
        var tomorrow = Today.AddDays(1).ToString("yyyy-MM-dd");
        var later = await StatementAsync(token, customerId, $"from={tomorrow}");
        Assert.Equal(200m, later.OpeningBalance);
        Assert.Empty(later.Lines);
        Assert.Equal(200m, later.ClosingBalance);

        // Today only: opening 0, every line shown.
        var today = Today.ToString("yyyy-MM-dd");
        var only = await StatementAsync(token, customerId, $"from={today}&to={today}");
        Assert.Equal(0m, only.OpeningBalance);
        Assert.Equal(5, only.Lines.Count);
        var day = Today.ToString("dd MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GH"));
        Assert.Equal($"{day} to {day}", only.PeriodLabel);

        using var badRange = await SendAsync(HttpMethod.Get,
            $"/api/customers/{customerId}/statement?from={tomorrow}&to={today}", token);
        Assert.Equal(HttpStatusCode.BadRequest, badRange.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeAsync(badRange));
    }

    [Fact]
    public async Task Statement_Starter403_Tailor403_OtherShop404()
    {
        var (token, businessId, _) = await RegisterAsync("StmtGate");
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245550802");
        await CreateOrderForAsync(token, customerId, 100m);

        await SetPlanAsync(businessId, PlanCodes.Starter);
        using var starter = await SendAsync(HttpMethod.Get, $"/api/customers/{customerId}/statement", token);
        Assert.Equal(HttpStatusCode.Forbidden, starter.StatusCode);
        Assert.Equal("OFFICE_TOOLS_NOT_ALLOWED", await CodeAsync(starter));

        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var tailor = await TokenWithRoleAsync(token, businessId, BusinessRole.Tailor);
        using var tailorGet = await SendAsync(HttpMethod.Get, $"/api/customers/{customerId}/statement", tailor);
        Assert.Equal(HttpStatusCode.Forbidden, tailorGet.StatusCode);
        Assert.Equal("MONEY_FORBIDDEN", await CodeAsync(tailorGet));

        var (otherToken, _, _) = await RegisterAsync("StmtOther");
        using var other = await SendAsync(HttpMethod.Get, $"/api/customers/{customerId}/statement", otherToken);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Equal("CUSTOMER_NOT_FOUND", await CodeAsync(other));
    }

    [Fact]
    public async Task Statement_LapsedWorkshopShop_CanStillView()
    {
        var (token, businessId, _) = await RegisterAsync("StmtRO");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245550803");
        await CreateOrderForAsync(token, customerId, 120m);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
            var since = DateTimeOffset.UtcNow.AddDays(-30);
            business.RecordLicenseCheck(new LicenseCheck(false, "expired"), since);
            await db.SaveChangesAsync();
            await db.Businesses.Where(b => b.Id == businessId)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.LicenseInvalidSinceUtc, since).SetProperty(b => b.LicenseGraceUntilUtc, since));
            scope.ServiceProvider.GetRequiredService<LicenseService>().Invalidate(businessId);
        }

        var statement = await StatementAsync(token, customerId, "");
        Assert.Equal(120m, statement.ClosingBalance);
    }

    [Fact]
    public async Task StatementPdf_ReturnsPdfWithText_AndWritesAudit()
    {
        var (token, businessId, _) = await RegisterAsync("StmtPdf");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var customerId = await CreateCustomerAsync(token, "Efua Mensah", "+233245550901");
        var orderId = await CreateOrderForAsync(token, customerId, 300m);
        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(token, orderId, 100m)).Status);
        var (_, voidMe, _) = await RecordAsync(token, orderId, 50m);
        await VoidAsync(token, voidMe!.Id, "Wrong amount");

        using var response = await SendAsync(HttpMethod.Get, $"/api/customers/{customerId}/statement.pdf", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        var disposition = response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty;
        Assert.Contains("statement-efua-", disposition);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-1.4", System.Text.Encoding.ASCII.GetString(bytes));
        var text = NeedleBase.TestSupport.PdfText.Extract(bytes);
        Assert.Contains("Statement for Efua Mensah", text);
        Assert.Contains("Payment voided — not counted", text);
        Assert.Contains("Balance owed GH₵ 200.00", text);

        using var auditResponse = await SendAsync(HttpMethod.Get, "/api/audit?action=document.pdf_downloaded", token);
        Assert.Equal(HttpStatusCode.OK, auditResponse.StatusCode);
        var audit = (await auditResponse.Content.ReadFromJsonAsync<PaginatedResponse<AuditEventDto>>(JsonOptions))!;
        var row = Assert.Single(audit.Data);
        Assert.Equal("Downloaded customer statement (PDF)", row.Summary);
    }

    [Fact]
    public async Task OwedCsv_OneRowPerOwingOrder_FiltersApply_GatesHold()
    {
        var (token, businessId, _) = await RegisterAsync("Csv");
        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var owing = await CreateOrderAsync(token, "Efua Mensah", "+233245550902", 300m, Today.AddDays(-5));
        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(token, owing, 100m)).Status);
        var collected = await CreateOrderAsync(token, "Ama Darko", "+233245550903", 150m, Today.AddDays(-3));
        await SetStatusAsync(token, collected, OrderStatus.Collected);

        using var csv = await SendAsync(HttpMethod.Get, "/api/money/owed.csv", token);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var body = await csv.Content.ReadAsStringAsync();
        Assert.StartsWith("\uFEFFCustomer,Phone,Order,Status,Created,Due,Total,Paid,Balance,Days,Collected", body);
        Assert.Contains("Efua Mensah", body);
        Assert.Contains("300.00,100.00,200.00", body);
        Assert.Contains("Ama Darko", body);

        using var collectedOnly = await SendAsync(HttpMethod.Get, "/api/money/owed.csv?collectedOnly=true", token);
        var filtered = await collectedOnly.Content.ReadAsStringAsync();
        Assert.Contains("Ama Darko", filtered);
        Assert.DoesNotContain("Efua Mensah", filtered);
        Assert.Contains(",Yes", filtered);

        var customerId = (await OwedAsync(token, "")).Items.Data
            .Single(c => c.Orders.Any(o => o.OrderId == owing)).CustomerId;
        await SetPlanAsync(businessId, PlanCodes.Starter);
        using var starterCsv = await SendAsync(HttpMethod.Get, "/api/money/owed.csv", token);
        Assert.Equal(HttpStatusCode.Forbidden, starterCsv.StatusCode);
        Assert.Equal("OFFICE_TOOLS_NOT_ALLOWED", await CodeAsync(starterCsv));
        using var starterPdf = await SendAsync(HttpMethod.Get, $"/api/customers/{customerId}/statement.pdf", token);
        Assert.Equal(HttpStatusCode.Forbidden, starterPdf.StatusCode);
        Assert.Equal("OFFICE_TOOLS_NOT_ALLOWED", await CodeAsync(starterPdf));

        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var tailor = await TokenWithRoleAsync(token, businessId, BusinessRole.Tailor);
        using var tailorCsv = await SendAsync(HttpMethod.Get, "/api/money/owed.csv", tailor);
        Assert.Equal(HttpStatusCode.Forbidden, tailorCsv.StatusCode);
        Assert.Equal("MONEY_FORBIDDEN", await CodeAsync(tailorCsv));
    }

    [Fact]
    public async Task TopOwing_FirstFiveOldestFirst_MatchesList_Tailor403_StarterOk()
    {
        var (token, businessId, _) = await RegisterAsync("Top");
        // Six customers owing, ages 60, 50, 40, 30, 20, 10 days (due dates in the past).
        var names = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            var name = $"Top{i} Customer";
            names.Add(name);
            await CreateOrderAsync(token, name, $"+2332455510{i:00}", 100m + i, Today.AddDays(-(60 - i * 10)));
        }

        using var topResponse = await SendAsync(HttpMethod.Get, "/api/money/owed/top", token);
        Assert.Equal(HttpStatusCode.OK, topResponse.StatusCode);
        var top = (await topResponse.Content.ReadFromJsonAsync<List<TopOwingCustomerDto>>(JsonOptions))!;
        Assert.Equal(5, top.Count);
        var list = await OwedAsync(token, "pageSize=5");
        Assert.Equal(
            list.Items.Data.Select(c => c.CustomerId).ToList(),
            top.Select(t => t.CustomerId).ToList());
        Assert.Equal(list.Items.Data[0].TotalOwed, top[0].TotalOwed);
        Assert.Equal("Top0 Customer", top[0].Name);

        using var twoResponse = await SendAsync(HttpMethod.Get, "/api/money/owed/top?take=2", token);
        var two = (await twoResponse.Content.ReadFromJsonAsync<List<TopOwingCustomerDto>>(JsonOptions))!;
        Assert.Equal(2, two.Count);

        // No plan gate on the feed: a Starter shop still sees who owes them.
        await SetPlanAsync(businessId, PlanCodes.Starter);
        using var starterResponse = await SendAsync(HttpMethod.Get, "/api/money/owed/top", token);
        Assert.Equal(HttpStatusCode.OK, starterResponse.StatusCode);

        await SetPlanAsync(businessId, PlanCodes.Workshop);
        var tailor = await TokenWithRoleAsync(token, businessId, BusinessRole.Tailor);
        using var tailorResponse = await SendAsync(HttpMethod.Get, "/api/money/owed/top", tailor);
        Assert.Equal(HttpStatusCode.Forbidden, tailorResponse.StatusCode);
        Assert.Equal("MONEY_FORBIDDEN", await CodeAsync(tailorResponse));
    }

    private async Task<CustomerStatementDto> StatementAsync(string token, string customerId, string query)
    {
        var url = string.IsNullOrEmpty(query)
            ? $"/api/customers/{customerId}/statement"
            : $"/api/customers/{customerId}/statement?{query}";
        using var response = await SendAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerStatementDto>(JsonOptions))!;
    }

    private async Task<string> CreateCustomerAsync(string token, string name, string phone)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest(name, phone, null, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!.Id;
    }

    private async Task<string> CreateOrderForAsync(string token, string customerId, decimal total)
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

    private async Task SetPlanAsync(string businessId, string planCode)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var business = await db.Businesses.SingleAsync(b => b.Id == businessId);
        business.AttachLicense("protected-test-key", "…TEST", new LicenseCheck(true, "ok", "lic-plan", planCode, false, false), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<LicenseService>().Invalidate(businessId);
    }

    [Fact]
    public async Task EmptyShop_ReturnsZeros()
    {
        var (token, _, _) = await RegisterAsync("Emp");
        var list = await OwedAsync(token, "");
        Assert.Equal(0m, list.TotalOwed);
        Assert.Equal(0, list.CustomerCount);
        Assert.Equal(0, list.OrderCount);
        Assert.Empty(list.Items.Data);
        Assert.Empty(list.Overpaid);
        Assert.Equal(OwedAge.All.Count, list.ByAge.Count);
        Assert.All(list.ByAge, b => Assert.Equal(0, b.CustomerCount));
    }

    private async Task AssertCodeAsync(string token, string query, HttpStatusCode status, string code)
    {
        var url = string.IsNullOrEmpty(query) ? "/api/money/owed" : "/api/money/owed?" + query;
        using var response = await SendAsync(HttpMethod.Get, url, token);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, await CodeAsync(response));
    }

    private async Task<OwedListResponse> OwedAsync(string token, string query)
    {
        var url = string.IsNullOrEmpty(query) ? "/api/money/owed" : "/api/money/owed?" + query;
        using var response = await SendAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OwedListResponse>(JsonOptions))!;
    }

    private async Task InsertPaymentAsync(string businessId, string orderId, decimal amount)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.CurrentBusinessId = businessId;
        var order = db.Orders.Single(o => o.Id == orderId);
        var now = DateTimeOffset.UtcNow;
        db.Payments.Add(Payment.Create(IdGenerator.NewId(), businessId, orderId, order.CustomerId, amount, PaymentMethod.Cash, null, now, now));
        await db.SaveChangesAsync();
    }

    private async Task<(HttpStatusCode Status, PaymentDto? Payment, string? Code)> RecordAsync(string token, string orderId, decimal amount)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/orders/{orderId}/payments", token,
            new RecordPaymentRequest { Amount = amount, Method = PaymentMethod.Cash });
        if (response.StatusCode == HttpStatusCode.Created)
        {
            return (response.StatusCode, await response.Content.ReadFromJsonAsync<PaymentDto>(JsonOptions), null);
        }

        return (response.StatusCode, null, await CodeAsync(response));
    }

    private async Task VoidAsync(string token, string paymentId, string reason)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/payments/{paymentId}/void", token, new VoidPaymentRequest { Reason = reason });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<OrderPaymentsDto> GetOrderPaymentsAsync(string token, string orderId)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/api/orders/{orderId}/payments", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderPaymentsDto>(JsonOptions))!;
    }

    private async Task SetStatusAsync(string token, string orderId, string status)
    {
        using var response = await SendAsync(HttpMethod.Patch, $"/api/orders/{orderId}/status", token, new UpdateOrderStatusRequest { Status = status });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<string> CreateOrderAsync(string token, string customerName, string phone, decimal total, DateOnly? due)
    {
        using var customerResponse = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest(customerName, phone, null, null));
        Assert.Equal(HttpStatusCode.Created, customerResponse.StatusCode);
        var customer = (await customerResponse.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!;
        using var response = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customer.Id,
            TotalAmount = total,
            DueDate = due,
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
            new RegisterBusinessRequest($"owed{label}{suffix}@ama-stitches.test", "Passw0rd!", "Ama", "Owusu", $"Owed {label} {suffix}", "+233200000000"), JsonOptions);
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

    private static async Task<HttpResponseMessage> SendWith(HttpClient client, HttpMethod method, string url, string token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        return await client.SendAsync(request);
    }

    private static async Task<T> PostAsync<T>(HttpClient client, string token, string url, object body)
    {
        using var response = await SendWith(client, HttpMethod.Post, url, token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private sealed record AuthPayload(string? AccessToken, string? RefreshToken, AuthUserDto? User);
}
