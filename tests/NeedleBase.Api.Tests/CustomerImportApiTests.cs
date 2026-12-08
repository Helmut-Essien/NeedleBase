using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Contracts.Sync;
using NeedleBase.Application.Customers;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Infrastructure.Licensing;
using NeedleBase.Infrastructure.Persistence;

namespace NeedleBase.Api.Tests;

/// <summary>Spreadsheet import (C4): preview, validate, commit, undo, gating and sync pull.</summary>
[Collection(SyncEpochCollection.Name)]
public class CustomerImportApiTests : IClassFixture<NeedleBaseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NeedleBaseApiFactory _factory;
    private readonly HttpClient _client;

    public CustomerImportApiTests(NeedleBaseApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Template_is_utf8_bom_with_example_rows()
    {
        var (token, _) = await RegisterAsync("Tpl");
        using var response = await SendAsync(HttpMethod.Get, "/api/customers/imports/template.csv", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("Ama Mensah,024 555 0123,ama@example.com,Prefers Saturday", text, StringComparison.Ordinal);
        Assert.Contains("Kojo Boateng,020 111 2233,,", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_validate_commit_undo_round_trip()
    {
        var (token, businessId) = await RegisterAsync("Imp");
        await CreateCustomerAsync(token, "Efua Mensah", "020 111 2233");

        var csv = """
            Name,Phone,Email,Notes
            Ama Mensah,024 555 0123,ama@example.com,Prefers Saturday
            Efua Copy,020 111 2233,,
            Bad,,
            Ama Again,024 555 0123,,
            """;
        var preview = await PreviewAsync(token, csv, "shop.csv");
        Assert.Equal(4, preview.Stats.RowCount);
        Assert.Equal(0, preview.Suggested.Name);
        Assert.Equal(1, preview.Suggested.Phone);

        var check = await ValidateAsync(token, preview.ImportId, new ImportMappingRequest { Name = 0, Phone = 1, Email = 2, Notes = 3 });
        Assert.Equal(1, check.NewCount);
        Assert.Equal(1, check.AlreadyCount);
        Assert.Equal(2, check.ProblemCount);
        Assert.Contains(check.Rows, r => r.Result == CustomerImportRules.NewResult);
        Assert.Contains(check.Rows, r => r.Result.StartsWith("Duplicate (same phone as Efua Mensah)", StringComparison.Ordinal));
        Assert.Contains(check.Rows, r => r.Result == CustomerImportRules.PhoneInvalid || r.Result == CustomerImportRules.NameMissing);
        Assert.Contains(check.Rows, r => r.Result.StartsWith("Duplicate in file", StringComparison.Ordinal));

        var commit = await CommitAsync(token, preview.ImportId);
        Assert.Equal(1, commit.Added);
        Assert.Equal(1, commit.Skipped);
        Assert.Equal(0, commit.Filled);
        Assert.Equal(2, commit.Problems);
        Assert.Contains("1 customer added", commit.Summary, StringComparison.Ordinal);

        var again = await CommitAsync(token, preview.ImportId);
        Assert.Equal(commit.Added, again.Added);
        Assert.Equal(commit.Summary, again.Summary);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var customers = await db.Customers.IgnoreQueryFilters().Where(c => c.BusinessId == businessId).ToListAsync();
            Assert.Equal(2, customers.Count);
            var ama = Assert.Single(customers, c => c.Name == "Ama Mensah");
            Assert.Null(await db.WhatsAppConsents.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == ama.Id));
            Assert.Null(await db.CustomerEmailConsents.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.CustomerId == ama.Id));
            Assert.Equal("ama@example.com", ama.Email);
            Assert.Equal("Prefers Saturday", ama.Notes);
        }

        var undo = await UndoAsync(token, preview.ImportId);
        Assert.Equal(1, undo.Removed);
        Assert.Equal(0, undo.Kept);
        Assert.Contains("1 customer removed", undo.Summary, StringComparison.Ordinal);

        var undoAgain = await UndoAsync(token, preview.ImportId);
        Assert.Equal(1, undoAgain.Removed);
        Assert.Equal(0, undoAgain.Kept);
    }

    [Fact]
    public async Task Fill_updates_empty_email_or_notes_only()
    {
        var (token, businessId) = await RegisterAsync("Fill");
        await CreateCustomerAsync(token, "Efua Mensah", "024 555 0123");

        var csv = "Name,Phone,Email,Notes\nEfua Mensah,024 555 0123,efua@example.com,Likes green\n";
        var preview = await PreviewAsync(token, csv, "fill.csv");
        await ValidateAsync(token, preview.ImportId, new ImportMappingRequest { Name = 0, Phone = 1, Email = 2, Notes = 3 });
        var commit = await CommitAsync(token, preview.ImportId, "fill");
        Assert.Equal(0, commit.Added);
        Assert.Equal(1, commit.Filled);
        Assert.Equal(0, commit.Skipped);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var efua = await db.Customers.IgnoreQueryFilters().SingleAsync(c => c.BusinessId == businessId && c.Name == "Efua Mensah");
        Assert.Equal("efua@example.com", efua.Email);
        Assert.Equal("Likes green", efua.Notes);
        Assert.Equal("Efua Mensah", efua.Name);
    }

    [Fact]
    public async Task Undo_keeps_customers_with_orders()
    {
        var (token, businessId) = await RegisterAsync("Keep");
        var csv = "Name,Phone\nAma Mensah,024 555 0123\nKojo Boateng,020 111 2233\n";
        var preview = await PreviewAsync(token, csv, "keep.csv");
        await ValidateAsync(token, preview.ImportId, new ImportMappingRequest { Name = 0, Phone = 1 });
        var commit = await CommitAsync(token, preview.ImportId);
        Assert.Equal(2, commit.Added);

        string amaId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            amaId = await db.Customers.IgnoreQueryFilters()
                .Where(c => c.BusinessId == businessId && c.Name == "Ama Mensah")
                .Select(c => c.Id)
                .SingleAsync();
        }

        await CreateOrderAsync(token, amaId, 100m);
        var undo = await UndoAsync(token, preview.ImportId);
        Assert.Equal(1, undo.Removed);
        Assert.Equal(1, undo.Kept);

        using var list = await SendAsync(HttpMethod.Get, "/api/customers?page=1&pageSize=20", token);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var page = (await list.Content.ReadFromJsonAsync<NeedleBase.Application.Common.PaginatedResponse<CustomerListItemDto>>(JsonOptions))!;
        Assert.Contains(page.Data, c => c.Name == "Ama Mensah");
        Assert.DoesNotContain(page.Data, c => c.Name == "Kojo Boateng");
    }

    [Fact]
    public async Task Tailor_is_forbidden_and_other_shop_is_not_found()
    {
        var (owner, _) = await RegisterAsync("Own");
        var preview = await PreviewAsync(owner, "Name,Phone\nAma,024 555 0123\n", "a.csv");
        var tailor = await AddStaffAsync(owner, BusinessRole.Tailor, "Kofi", "Tailor");
        using (var response = await UploadAsync(HttpMethod.Post, "/api/customers/imports", tailor, "Name,Phone\nAma,024 555 0123\n", "t.csv"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(CustomerImportRules.ForbiddenCode, await CodeAsync(response));
        }

        var (other, _) = await RegisterAsync("Oth");
        using (var response = await SendAsync(HttpMethod.Post, $"/api/customers/imports/{preview.ImportId}/validate", other,
                   new ImportMappingRequest { Name = 0, Phone = 1 }))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(CustomerImportRules.NotFoundCode, await CodeAsync(response));
        }
    }

    [Fact]
    public async Task Read_only_blocks_post_but_template_still_downloads()
    {
        var (token, businessId) = await RegisterAsync("Ro");
        await AttachPlanAsync(businessId, PlanCodes.Starter);
        await LapseAsync(businessId);
        using (var response = await SendAsync(HttpMethod.Get, "/api/customers/imports/template.csv", token))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await UploadAsync(HttpMethod.Post, "/api/customers/imports", token, "Name,Phone\nAma,024 555 0123\n", "r.csv"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(LicenseErrors.ReadOnly, await CodeAsync(response));
        }
    }

    [Fact]
    public async Task Imported_customers_appear_on_sync_pull()
    {
        var (token, _) = await RegisterAsync("Pull");
        var csv = "Name,Phone,Email\nAma Pull,024 555 0199,ama.pull@example.com\n";
        var preview = await PreviewAsync(token, csv, "pull.csv");
        await ValidateAsync(token, preview.ImportId, new ImportMappingRequest { Name = 0, Phone = 1, Email = 2 });
        var commit = await CommitAsync(token, preview.ImportId);
        Assert.Equal(1, commit.Added);

        var pulled = await PullAllAsync(token);
        var ama = Assert.Single(pulled.Customers, c => c.Name == "Ama Pull");
        Assert.Equal("ama.pull@example.com", ama.Email);
        Assert.Equal(PhoneNumbersNormalize("024 555 0199"), ama.Phone);
    }

    [Fact]
    public async Task Five_thousand_row_commit_finishes_under_thirty_seconds()
    {
        var (token, businessId) = await RegisterAsync("Big");
        var sb = new StringBuilder("Name,Phone\n", capacity: 180_000);
        for (var i = 0; i < 5_000; i++)
        {
            sb.Append("Customer ").Append(i).Append(",024")
                .Append(i.ToString("0000000"))
                .Append('\n');
        }

        var preview = await PreviewAsync(token, sb.ToString(), "big.csv");
        Assert.Equal(5_000, preview.Stats.RowCount);
        await ValidateAsync(token, preview.ImportId, new ImportMappingRequest { Name = 0, Phone = 1 });

        var sw = Stopwatch.StartNew();
        var commit = await CommitAsync(token, preview.ImportId);
        sw.Stop();
        Assert.Equal(5_000, commit.Added);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), "Commit took " + sw.Elapsed);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var count = await db.Customers.IgnoreQueryFilters().CountAsync(c => c.BusinessId == businessId);
        Assert.Equal(5_000, count);
    }

    [Fact]
    public async Task Problems_csv_lists_problem_rows()
    {
        var (token, _) = await RegisterAsync("Prob");
        var csv = "Name,Phone\nAma Mensah,024 555 0123\nBad,\n";
        var preview = await PreviewAsync(token, csv, "p.csv");
        await ValidateAsync(token, preview.ImportId, new ImportMappingRequest { Name = 0, Phone = 1 });
        using var response = await SendAsync(HttpMethod.Get, $"/api/customers/imports/{preview.ImportId}/problems.csv", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("Problem", text, StringComparison.Ordinal);
        Assert.Contains("Invalid: phone", text, StringComparison.Ordinal);
    }

    private static string PhoneNumbersNormalize(string phone) => Domain.Common.PhoneNumbers.Normalize(phone);

    private async Task<ImportPreviewDto> PreviewAsync(string token, string csv, string fileName)
    {
        using var response = await UploadAsync(HttpMethod.Post, "/api/customers/imports", token, csv, fileName);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportPreviewDto>(JsonOptions))!;
    }

    private async Task<ImportValidationDto> ValidateAsync(string token, string importId, ImportMappingRequest mapping)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/customers/imports/{importId}/validate", token, mapping);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportValidationDto>(JsonOptions))!;
    }

    private async Task<ImportCommitDto> CommitAsync(string token, string importId, string? duplicates = null)
    {
        object? body = duplicates is null ? new { } : new ImportCommitRequest { Duplicates = duplicates };
        using var response = await SendAsync(HttpMethod.Post, $"/api/customers/imports/{importId}/commit", token, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportCommitDto>(JsonOptions))!;
    }

    private async Task<ImportUndoDto> UndoAsync(string token, string importId)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/customers/imports/{importId}/undo", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportUndoDto>(JsonOptions))!;
    }

    private async Task<HttpResponseMessage> UploadAsync(HttpMethod method, string url, string token, string csv, string fileName)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", fileName);
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = content;
        return await _client.SendAsync(request);
    }

    private async Task<string> CreateCustomerAsync(string token, string name, string phone)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/customers", token, new CreateCustomerRequest(name, phone, null, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!.Id;
    }

    private async Task<string> CreateOrderAsync(string token, string customerId, decimal total)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customerId,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Dress,
                    Quantity = 1,
                    UnitPrice = total,
                    Unit = MeasurementUnit.Centimetres,
                    MeasurementFields = new Dictionary<string, decimal?>()
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!.Id;
    }

    private async Task<string> AddStaffAsync(string ownerToken, string role, string first, string surname)
    {
        var email = $"{first}{Guid.NewGuid():N}"[..20] + "@ama-stitches.test";
        using var inviteResponse = await SendAsync(HttpMethod.Post, "/api/staff/invitations", ownerToken,
            new CreateInvitationRequest { Email = email, Role = role, Name = first + " " + surname });
        Assert.Equal(HttpStatusCode.OK, inviteResponse.StatusCode);
        var invite = (await inviteResponse.Content.ReadFromJsonAsync<CreatedInvitationDto>(JsonOptions))!;
        using var accept = await _client.PostAsJsonAsync("/api/auth/accept-invite",
            new AcceptInviteRequest { Code = invite.Code, FirstName = first, Surname = surname, Password = "Staff1234" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        return (await accept.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!.AccessToken!;
    }

    private async Task AttachPlanAsync(string businessId, string planCode)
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

    private async Task<(string AccessToken, string BusinessId)> RegisterAsync(string label)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var response = await _client.PostAsJsonAsync(
            "/api/auth/register-business",
            new RegisterBusinessRequest(
                $"owner{label}{suffix}@ama-stitches.test",
                "Passw0rd!",
                "Ama",
                "Owusu",
                $"Ama Stitches {label} {suffix}",
                "+233200000000"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = (await response.Content.ReadFromJsonAsync<AuthPayload>(JsonOptions))!;
        return (payload.AccessToken!, payload.User!.BusinessId);
    }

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
                await ApplicationDbContext.WaitForEpochBumpAsync().WaitAsync(TimeSpan.FromSeconds(60));
                await Task.Delay(50);
                continue;
            }

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<SyncPullResponse>(JsonOptions))!;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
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

    private sealed record AuthPayload(string? AccessToken, AuthUserDto? User);
}
