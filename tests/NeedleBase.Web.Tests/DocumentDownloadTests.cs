using System.Net;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>Web-plan D1: the website side of CSV/PDF downloads and the print stylesheet.</summary>
public class DocumentDownloadTests
{
    [Theory]
    [InlineData("text/csv; charset=utf-8", "text/csv; charset=utf-8")]
    [InlineData("TEXT/CSV", "text/csv; charset=utf-8")]
    [InlineData("application/pdf", "application/pdf")]
    [InlineData("text/html", "application/octet-stream")]
    [InlineData(null, "application/octet-stream")]
    public void Only_csv_and_pdf_types_pass_through(string? given, string expected) =>
        Assert.Equal(expected, DownloadedDocument.SafeContentType(given));

    [Theory]
    [InlineData("api/money/owed.csv?age=90", true)]
    [InlineData("api/customers/c1/statement.pdf", true)]
    [InlineData("api/orders?search=Kaba%20slit", true)]
    [InlineData("api/orders.csv?search=a..b", true)]
    [InlineData("api/orders.csv?search=http://example.test", true)]
    [InlineData("https://evil.example/api/x", false)]
    [InlineData("/api/money/owed.csv", false)]
    [InlineData("api/../admin", false)]
    [InlineData("api/%2e%2e/admin", false)]
    [InlineData("api/%2E%2E/admin", false)]
    [InlineData("api/%252e%252e/admin", false)]
    [InlineData("api\\x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_relative_api_paths_are_allowed(string? path, bool ok) =>
        Assert.Equal(ok, DownloadedDocument.IsSafeApiPath(path));

    [Fact]
    public async Task Download_rejects_unsafe_paths_before_any_request()
    {
        var api = new NeedleBaseApi(new ThrowingFactory(), Microsoft.Extensions.Logging.Abstractions.NullLogger<NeedleBaseApi>.Instance);
        await Assert.ThrowsAsync<ArgumentException>(() => api.DownloadDocumentAsync("https://evil.example/x", "x.csv"));
    }

    [Fact]
    public async Task Download_reads_name_type_and_truncated_flag()
    {
        var handler = new StubHandler(_ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([0xEF, 0xBB, 0xBF, (byte)'A']) };
            r.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv") { CharSet = "utf-8" };
            r.Content.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment") { FileName = "\"../needlebase-money-owed-2026-12-01.csv\"" };
            r.Headers.Add(NeedleBase.Application.Documents.DocumentFiles.TruncatedHeader, "true");
            return r;
        });
        var api = new NeedleBaseApi(new StubFactory(handler), Microsoft.Extensions.Logging.Abstractions.NullLogger<NeedleBaseApi>.Instance);

        var result = await api.DownloadDocumentAsync("api/money/owed.csv", "fallback.csv");

        Assert.True(result.IsSuccess);
        Assert.Equal("needlebase-money-owed-2026-12-01.csv", result.Value!.FileName);
        Assert.Equal("text/csv; charset=utf-8", result.Value.ContentType);
        Assert.True(result.Value.Truncated);
        Assert.Equal(4, result.Value.Bytes.Length);
        Assert.Equal("http://api.test/api/money/owed.csv", handler.LastUri);
    }

    [Fact]
    public async Task Download_failure_and_offline_are_reported_not_thrown()
    {
        var forbidden = new NeedleBaseApi(new StubFactory(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent("{\"title\":\"Forbidden\",\"status\":403,\"code\":\"OFFICE_TOOLS_NOT_ALLOWED\"}", System.Text.Encoding.UTF8, "application/problem+json"),
        })), Microsoft.Extensions.Logging.Abstractions.NullLogger<NeedleBaseApi>.Instance);
        var denied = await forbidden.DownloadDocumentAsync("api/x.csv", "x.csv");
        Assert.False(denied.IsSuccess);
        Assert.Equal(HttpStatusCode.Forbidden, denied.Status);

        var offline = new NeedleBaseApi(new StubFactory(new StubHandler(_ => throw new HttpRequestException("down"))), Microsoft.Extensions.Logging.Abstractions.NullLogger<NeedleBaseApi>.Instance);
        var down = await offline.DownloadDocumentAsync("api/x.csv", "x.csv");
        Assert.True(down.Unreachable);
    }

    [Fact]
    public void Print_stylesheet_exists_and_is_print_only_rules()
    {
        var root = FindWebRoot();
        var css = File.ReadAllText(Path.Combine(root, "wwwroot", "css", "print.css"));
        Assert.Contains("size: A4 portrait", css);
        Assert.Contains("@media print", css);
        Assert.Contains("display: table-header-group", css);
        Assert.Contains(".nb-print-header", css);
        Assert.DoesNotContain("url(", css); // no external fonts or images (CSP: self only)
        var layout = File.ReadAllText(Path.Combine(root, "Pages", "Shared", "_Layout.cshtml"));
        Assert.Contains("href=\"~/css/print.css\" media=\"print\"", layout);
        Assert.Contains("nb-print-header d-none d-print-block", layout);
    }

    private static string FindWebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NeedleBase.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "NeedleBase.Web");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public string? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri?.ToString();
            return Task.FromResult(respond(request));
        }
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { BaseAddress = new Uri("http://api.test/") };
    }

    private sealed class ThrowingFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("No request expected.");
    }
}
