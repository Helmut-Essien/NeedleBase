using System.Text;
using Microsoft.AspNetCore.Http;
using NeedleBase.Api.Http;
using NeedleBase.Application.Documents;

namespace NeedleBase.Api.Tests;

/// <summary>Web-plan D1: how the Api hands CSV and PDF documents to the website.</summary>
public class DocumentResponsesTests
{
    [Fact]
    public async Task Csv_is_streamed_with_download_headers_and_bom()
    {
        var http = new DefaultHttpContext();
        using var body = new MemoryStream();
        http.Response.Body = body;

        await DocumentResponses.WriteCsvAsync(http.Response, "needlebase-money-owed-2026-12-01.csv", ["Customer", "Owes"],
            async (csv, ct) =>
            {
                await csv.WriteRowAsync([CsvCell.Text("Efua Mensah"), CsvCell.Amount(250m)], ct);
                await csv.WriteRowAsync([CsvCell.Text("Kwame Ɔwusu"), CsvCell.Amount(1250.5m)], ct);
            });

        Assert.Equal(200, http.Response.StatusCode);
        Assert.Equal("text/csv; charset=utf-8", http.Response.ContentType);
        var disposition = http.Response.Headers.ContentDisposition.ToString();
        Assert.StartsWith("attachment", disposition);
        Assert.Contains("needlebase-money-owed-2026-12-01.csv", disposition);
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        Assert.False(http.Response.Headers.ContainsKey(DocumentFiles.TruncatedHeader));

        var bytes = body.ToArray();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        Assert.Equal("Customer,Owes\r\nEfua Mensah,250.00\r\nKwame Ɔwusu,1250.50\r\n", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
    }

    [Fact]
    public async Task Csv_over_the_cap_is_flagged_before_streaming()
    {
        var http = new DefaultHttpContext();
        using var body = new MemoryStream();
        http.Response.Body = body;

        await DocumentResponses.WriteCsvAsync(http.Response, "x.csv", ["N"],
            async (csv, ct) =>
            {
                for (var i = 0; i < 5; i++)
                {
                    await csv.WriteRowAsync([CsvCell.Number(i)], ct);
                }
            },
            totalRows: 5, maxRows: 2);

        Assert.Equal("true", http.Response.Headers[DocumentFiles.TruncatedHeader].ToString());
        Assert.Equal("N\r\n0\r\n1\r\n", Encoding.UTF8.GetString(body.ToArray(), 3, (int)body.Length - 3));
    }

    [Fact]
    public void Pdf_result_has_type_and_file_name()
    {
        var result = DocumentResponses.Pdf([1, 2, 3], "needlebase-statement-2026-12-01.pdf");
        Assert.Equal("application/pdf", result.ContentType);
        Assert.Equal("needlebase-statement-2026-12-01.pdf", result.FileDownloadName);
        Assert.Equal(3, result.FileContents.Length);
    }
}
