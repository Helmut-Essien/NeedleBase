using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using NeedleBase.Application.Documents;

namespace NeedleBase.Api.Http;

/// <summary>
/// How Api endpoints return documents (web-plan D1): the Api builds the file, the website streams the bytes on.
/// PDFs come back whole (they are small); CSV rows are streamed straight to the response.
/// </summary>
public static class DocumentResponses
{
    /// <summary>A PDF download with a safe file name.</summary>
    public static FileContentResult Pdf(byte[] bytes, string fileName)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new FileContentResult(bytes, DocumentFiles.PdfContentType) { FileDownloadName = fileName };
    }

    /// <summary>A ZIP download (the accountant pack). Set the truncated header before calling when a file inside was cut.</summary>
    public static FileContentResult Zip(byte[] bytes, string fileName)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new FileContentResult(bytes, DocumentFiles.ZipContentType) { FileDownloadName = fileName };
    }

    /// <summary>
    /// Streams a CSV. Pass <paramref name="totalRows"/> when it is known up front: if it is above
    /// <paramref name="maxRows"/>, the <see cref="DocumentFiles.TruncatedHeader"/> header tells the website the file
    /// is not complete (headers must be set before the first byte, so this can't be decided at the end).
    /// </summary>
    public static async Task WriteCsvAsync(
        HttpResponse response,
        string fileName,
        IReadOnlyList<string> headers,
        Func<CsvWriter, CancellationToken, Task> writeRows,
        long? totalRows = null,
        int maxRows = CsvWriter.DefaultMaxRows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(writeRows);
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = DocumentFiles.CsvContentType;
        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(fileName);
        response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        response.Headers[HeaderNames.CacheControl] = "no-store";
        if (totalRows is { } total && total > maxRows)
        {
            response.Headers[DocumentFiles.TruncatedHeader] = "true";
        }

        await using var csv = new CsvWriter(response.Body, headers, maxRows);
        await writeRows(csv, cancellationToken).ConfigureAwait(false);
        await csv.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
