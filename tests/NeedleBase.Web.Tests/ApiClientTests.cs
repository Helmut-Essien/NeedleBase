using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

public class ApiClientTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string?> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Bodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
            return respond(request);
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public string? Name { get; private set; }
        public HttpClient CreateClient(string name) { Name = name; return new HttpClient(handler, false) { BaseAddress = new Uri("http://api.test/") }; }
    }

    private static (NeedleBaseApi Api, StubHandler Handler, Factory Factory) Make(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new StubHandler(respond);
        var factory = new Factory(handler);
        return (new NeedleBaseApi(factory, NullLogger<NeedleBaseApi>.Instance), handler, factory);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json, string type = "application/json") =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, type) };

    private const string EmptyPage = """{"data":[],"totalCount":0,"page":1,"pageSize":20,"totalPages":0}""";

    [Fact]
    public async Task Orders_query_is_clamped_trimmed_and_escaped()
    {
        var (api, handler, factory) = Make(_ => Json(HttpStatusCode.OK, EmptyPage));
        var result = await api.ListOrdersAsync(new OrderQuery(-3, 5000, "  Ama & Kofi?  ", "open", "due", "me"));

        Assert.True(result.IsSuccess);
        Assert.Equal(NeedleBaseApi.ClientName, factory.Name);
        var uri = handler.Requests.Single().RequestUri!.AbsoluteUri;
        Assert.Contains("page=1&pageSize=100", uri);
        Assert.Contains("search=Ama%20%26%20Kofi%3F", uri);
        Assert.Contains("&status=open&sort=due&assignedTo=me", uri);
    }

    [Fact]
    public async Task Orders_query_sends_o1_filters()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, EmptyPage));
        await api.ListOrdersAsync(new OrderQuery(1, 20, null, "New,Sewing", "total", null,
            "2026-12-01", "2026-12-03", "2026-11-01", "2026-11-30", 100.5m, 900m, HasBalance: true, Overdue: true,
            FittingFrom: "2026-12-11", FittingTo: "2026-12-11"));
        var uri = handler.Requests.Single().RequestUri!.AbsoluteUri;
        Assert.Contains("&status=New%2CSewing&sort=total", uri);
        Assert.Contains("&dueFrom=2026-12-01&dueTo=2026-12-03&createdFrom=2026-11-01&createdTo=2026-11-30", uri);
        Assert.Contains("&minTotal=100.5&maxTotal=900&hasBalance=true&overdue=true", uri);
        Assert.Contains("&fittingFrom=2026-12-11&fittingTo=2026-12-11", uri);
    }

    [Fact]
    public async Task Blank_filters_are_not_sent()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, EmptyPage));
        await api.ListOrdersAsync(new OrderQuery(2, 0, "   ", null, ""));
        var uri = handler.Requests.Single().RequestUri!.AbsoluteUri;
        Assert.EndsWith("api/orders?page=2&pageSize=1", uri);
    }

    [Fact]
    public async Task Expenses_list_sends_filters_and_reads_totals()
    {
        const string body = """
            {"items":{"data":[{"id":"e1","amount":120.50,"category":"Materials","spentOn":"2026-11-20","note":"Lining","orderId":null,
            "orderDisplayRef":null,"customerName":null,"recordedByUserId":"u1","isVoided":false,"voidedAtUtc":null,"voidedByUserId":null,
            "voidReason":null,"createdAtUtc":"2026-11-20T09:00:00+00:00","dateModifiedUtc":"2026-11-20T09:00:00+00:00"}],
            "totalCount":1,"page":1,"pageSize":20,"totalPages":1},
            "total":120.50,"count":1,"byCategory":[{"category":"Materials","total":120.50,"count":1}],"month":"2026-11"}
            """;
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, body));
        var result = await api.GetExpensesAsync(new NeedleBase.Application.Contracts.Expenses.ExpenseListQuery
        {
            Month = "2026-11", Category = "StaffPay", IncludeVoided = false, Page = 0, PageSize = 500
        });

        var uri = handler.Requests.Single().RequestUri!.AbsoluteUri;
        Assert.EndsWith("api/expenses?page=1&pageSize=100&includeVoided=false&month=2026-11&category=StaffPay", uri);
        Assert.True(result.IsSuccess);
        Assert.Equal("GH₵ 120.50", result.Value!.TotalDisplay);
        Assert.Equal(new DateOnly(2026, 11, 20), result.Value.Items.Data.Single().SpentOn);
    }

    [Fact]
    public async Task Record_and_void_expense_post_to_their_routes()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, "null"));
        await api.RecordExpenseAsync(new NeedleBase.Application.Contracts.Expenses.RecordExpenseRequest
        {
            Id = "01JABCDEFGHJKMNPQRSTVWXYZ0", Amount = 60m, Category = "Transport", SpentOn = new DateOnly(2026, 11, 27)
        });
        await api.VoidExpenseAsync("e/1", new NeedleBase.Application.Contracts.Expenses.VoidExpenseRequest { Reason = "Wrong amount" });

        Assert.EndsWith("api/expenses", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Contains("\"id\":\"01JABCDEFGHJKMNPQRSTVWXYZ0\"", handler.Bodies[0]);
        Assert.Contains("\"spentOn\":\"2026-11-27\"", handler.Bodies[0]);
        Assert.DoesNotContain("lenient", handler.Bodies[0], StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("api/expenses/e%2F1/void", handler.Requests[1].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Order_id_is_path_escaped()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.NotFound, ""));
        await api.GetOrderAsync("a/../b");
        Assert.Contains("api/orders/a%2F..%2Fb", handler.Requests.Single().RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Problem_details_become_typed_failure()
    {
        var (api, _, _) = Make(_ => Json(HttpStatusCode.Conflict,
            """{"status":409,"title":"Conflict","detail":"Changed elsewhere.","code":"STALE_UPDATE"}""", "application/problem+json"));
        var result = await api.UpdateOrderStatusAsync("o1", new UpdateOrderStatusRequest { Status = "Sewing" });

        Assert.False(result.IsSuccess);
        Assert.False(result.Unreachable);
        Assert.Equal(HttpStatusCode.Conflict, result.Status);
        Assert.Equal("STALE_UPDATE", result.Code);
        Assert.Equal("Changed elsewhere.", result.Message);
    }

    [Fact]
    public async Task Status_patch_sends_base_modified()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, "null"));
        var when = new DateTimeOffset(2026, 10, 22, 8, 0, 0, TimeSpan.Zero);
        var result = await api.UpdateOrderStatusAsync("o1", new UpdateOrderStatusRequest { Status = "Ready", BaseModifiedUtc = when });

        Assert.Equal(HttpMethod.Patch, handler.Requests.Single().Method);
        Assert.Contains("\"baseModifiedUtc\":\"2026-10-22T08:00:00+00:00\"", handler.Bodies.Single());
        Assert.False(result.IsSuccess); // a null body is never treated as success
    }

    [Fact]
    public async Task Assignee_patch_hits_assignee_route_and_sends_null_to_unassign()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, "null"));
        await api.UpdateOrderAssigneeAsync("o1", new UpdateOrderAssigneeRequest { AssignedToUserId = null });

        Assert.Equal(HttpMethod.Patch, handler.Requests.Single().Method);
        Assert.EndsWith("api/orders/o1/assignee", handler.Requests.Single().RequestUri!.AbsoluteUri);
        Assert.Contains("\"assignedToUserId\":null", handler.Bodies.Single());
    }

    [Fact]
    public async Task Validation_problem_uses_first_field_message()
    {
        var (api, _, _) = Make(_ => Json(HttpStatusCode.BadRequest, """{"status":400,"title":"One or more validation errors occurred.","errors":{"Status":["Status is not valid."]}}"""));
        var result = await api.UpdateOrderStatusAsync("o1", new UpdateOrderStatusRequest { Status = "x" });
        Assert.Equal("Status is not valid.", result.Message);
    }

    [Fact]
    public async Task Network_failure_is_offline_not_exception()
    {
        var (api, _, _) = Make(_ => throw new HttpRequestException("down"));
        var result = await api.GetDashboardAsync();
        Assert.True(result.Unreachable);
        Assert.Equal(ApiResult<object>.OfflineMessage, result.Message);
    }

    [Fact]
    public async Task Timeout_is_offline()
    {
        var (api, _, _) = Make(_ => throw new TaskCanceledException("timeout"));
        Assert.True((await api.GetStaffNamesAsync()).Unreachable);
    }

    [Fact]
    public async Task Garbled_success_body_is_offline_state()
    {
        var (api, _, _) = Make(_ => Json(HttpStatusCode.OK, "<html>proxy</html>"));
        Assert.True((await api.GetDashboardAsync()).Unreachable);
    }

    [Fact]
    public async Task Browser_hanging_up_is_handled_quietly_not_thrown()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var (api, _, _) = Make(_ => throw new TaskCanceledException("Operation canceled", new System.Net.Sockets.SocketException(125)));
        var result = await api.GetDashboardAsync(cts.Token); // no unhandled TaskCanceledException
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task Payments_and_customers_paging_clamped()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, EmptyPage));
        await api.ListPaymentsAsync(0, 999);
        await api.ListCustomersAsync(" 024 ", 0, -1);
        Assert.EndsWith("api/payments?page=1&pageSize=100", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.EndsWith("api/customers?page=1&pageSize=1&search=024", handler.Requests[1].RequestUri!.AbsoluteUri);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Bare_gateway_errors_are_offline(HttpStatusCode code)
    {
        var (api, _, _) = Make(_ => new HttpResponseMessage(code));
        var result = await api.GetDashboardAsync();
        Assert.True(result.Unreachable);
        Assert.Equal(ApiResult<object>.OfflineMessage, result.Message);
    }

    [Fact]
    public async Task Typed_503_keeps_its_message()
    {
        var (api, _, _) = Make(_ => Json(HttpStatusCode.ServiceUnavailable, """{"status":503,"code":"SYNC_MAINTENANCE","detail":"Down for a minute."}"""));
        var result = await api.GetDashboardAsync();
        Assert.False(result.Unreachable);
        Assert.Equal("Down for a minute.", result.Message);
    }

    [Fact]
    public void Message_falls_back_to_plain_copy()
    {
        Assert.Equal("Something went wrong. Try again.", Data.Problem<int>(HttpStatusCode.InternalServerError).Message);
    }

    [Fact]
    public async Task Write_methods_hit_their_routes_with_escaped_ids()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, "null"));
        await api.CreateOrderAsync(new CreateOrderRequest { Id = "o-new", CustomerId = "c1" });
        await api.UpdateCustomerAsync("c/1", new NeedleBase.Application.Contracts.Customers.UpdateCustomerRequest("Efua", "+233245550123", null, null));
        await api.RecordPaymentAsync("o1", new NeedleBase.Application.Contracts.Payments.RecordPaymentRequest { Id = "p1", Amount = 50m, Method = "Cash" });
        await api.VoidPaymentAsync("p/1", new NeedleBase.Application.Contracts.Payments.VoidPaymentRequest { Reason = "Wrong amount" });
        await api.SetEmailConsentAsync("c1", true);

        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.EndsWith("api/orders", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Equal(HttpMethod.Put, handler.Requests[1].Method);
        Assert.EndsWith("api/customers/c%2F1", handler.Requests[1].RequestUri!.AbsoluteUri);
        Assert.Equal(HttpMethod.Post, handler.Requests[2].Method);
        Assert.EndsWith("api/orders/o1/payments", handler.Requests[2].RequestUri!.AbsoluteUri);
        Assert.Contains("\"id\":\"p1\"", handler.Bodies[2]);
        Assert.Equal(HttpMethod.Post, handler.Requests[3].Method);
        Assert.EndsWith("api/payments/p%2F1/void", handler.Requests[3].RequestUri!.AbsoluteUri);
        Assert.Equal(HttpMethod.Put, handler.Requests[4].Method);
        Assert.EndsWith("api/customers/c1/email-consent", handler.Requests[4].RequestUri!.AbsoluteUri);
        Assert.Contains("\"optedIn\":true", handler.Bodies[4]);
    }

    [Fact]
    public async Task Create_customer_double_submit_sends_the_same_client_id()
    {
        const string saved = """{"id":"c-new","businessId":"b1","name":"Efua Mensah","phone":"+233245550123","notes":null,"photoRef":null,"createdAtUtc":"2026-12-02T09:00:00+00:00","dateModifiedUtc":"2026-12-02T09:00:00+00:00","measurementCount":0,"email":null}""";
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.Created, saved));
        var request = new NeedleBase.Application.Contracts.Customers.CreateCustomerRequest(
            "Efua Mensah", "+233245550123", null, null, id: "c-new");

        // Double click / refresh re-post: the client sends the same id both times, so the Api replays the save.
        var first = await api.CreateCustomerAsync(request);
        var second = await api.CreateCustomerAsync(request);

        Assert.True(first.IsSuccess && second.IsSuccess);
        Assert.Equal("c-new", first.Value!.Id);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Bodies, body => Assert.Contains("\"id\":\"c-new\"", body));
    }

    [Fact]
    public async Task Customer_reads_hit_their_routes()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, "null"));
        await api.GetCustomerAsync("c/1");
        await api.GetCustomerSummaryAsync("c/1");
        await api.FindCustomersByPhoneAsync(" 024 555 0123 ", "c9");
        await api.GetEmailConsentAsync("c1");
        await api.ListCustomersAsync("Ama", 1, 20, default, "lastVisit", owes: true, activeOrder: true);
        await api.CustomerInsightsAsync("lapsed", 180, 2, 20);

        Assert.EndsWith("api/customers/c%2F1", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.EndsWith("api/customers/c%2F1/summary", handler.Requests[1].RequestUri!.AbsoluteUri);
        Assert.EndsWith("api/customers/phone-matches?phone=024%20555%200123&excludeId=c9", handler.Requests[2].RequestUri!.AbsoluteUri);
        Assert.EndsWith("api/customers/c1/email-consent", handler.Requests[3].RequestUri!.AbsoluteUri);
        Assert.EndsWith("api/customers?page=1&pageSize=20&search=Ama&sort=lastVisit&owes=true&activeOrder=true", handler.Requests[4].RequestUri!.AbsoluteUri);
        Assert.EndsWith("api/customers/insights?page=2&pageSize=20&kind=lapsed&days=180", handler.Requests[5].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Customer_import_posts_multipart_and_json_steps()
    {
        const string preview = """{"importId":"imp1","fileName":"book.csv","columns":["Name","Phone"],"suggested":{"name":0,"phone":1,"email":null,"notes":null},"rows":[],"stats":{"rowCount":1,"columnCount":2}}""";
        const string check = """{"importId":"imp1","newCount":1,"alreadyCount":0,"problemCount":0,"rows":[]}""";
        const string done = """{"importId":"imp1","added":1,"skipped":0,"filled":0,"problems":0,"summary":"1 customer added. 0 skipped (already in NeedleBase). 0 not added (problems)."}""";
        const string undo = """{"importId":"imp1","removed":1,"kept":0,"summary":"1 customer removed. 0 kept because they already have orders or measurements."}""";
        var n = 0;
        var (api, handler, _) = Make(_ =>
        {
            n++;
            return n switch
            {
                1 => Json(HttpStatusCode.OK, preview),
                2 => Json(HttpStatusCode.OK, check),
                3 => Json(HttpStatusCode.OK, done),
                _ => Json(HttpStatusCode.OK, undo)
            };
        });

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Name,Phone\nAma,024\n"));
        var previewed = await api.PreviewCustomerImportAsync(stream, "book.csv");
        Assert.True(previewed.IsSuccess);
        Assert.Equal("imp1", previewed.Value!.ImportId);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.EndsWith("api/customers/imports", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Contains("multipart/form-data", handler.Requests[0].Content!.Headers.ContentType!.MediaType);

        await api.ValidateCustomerImportAsync("imp/1", new NeedleBase.Application.Contracts.Customers.ImportMappingRequest { Name = 0, Phone = 1 });
        Assert.EndsWith("api/customers/imports/imp%2F1/validate", handler.Requests[1].RequestUri!.AbsoluteUri);
        Assert.Contains("\"name\":0", handler.Bodies[1]);

        await api.CommitCustomerImportAsync("imp1", "fill");
        Assert.EndsWith("api/customers/imports/imp1/commit", handler.Requests[2].RequestUri!.AbsoluteUri);
        Assert.Contains("\"duplicates\":\"fill\"", handler.Bodies[2]);

        await api.UndoCustomerImportAsync("imp1");
        Assert.EndsWith("api/customers/imports/imp1/undo", handler.Requests[3].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Activity_query_carries_filters_as_iso_dates()
    {
        var (api, handler, _) = Make(_ => Json(HttpStatusCode.OK, EmptyPage));
        await api.ListActivityAsync(new NeedleBase.Application.Contracts.Audit.AuditQuery
        {
            Page = 2, PageSize = 50, Action = "payment.", OrderId = "o 1", From = new DateOnly(2026, 10, 1), To = new DateOnly(2026, 10, 22), Search = "a&b"
        });
        var uri = handler.Requests.Single().RequestUri!.AbsoluteUri;
        Assert.Contains("api/audit?page=2&pageSize=50", uri);
        Assert.Contains("action=payment.", uri);
        Assert.Contains("orderId=o%201", uri);
        Assert.Contains("from=2026-10-01&to=2026-10-22", uri);
        Assert.Contains("search=a%26b", uri);
    }
}
