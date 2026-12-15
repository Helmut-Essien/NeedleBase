using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Api.Http;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Customers;
using NeedleBase.Application.Documents;

namespace NeedleBase.Api.Controllers;

/// <summary>Spreadsheet import (web-customers-plan C4). The wizard page is a later chunk. Not gated on office tools.</summary>
[ApiController]
[Authorize(Policy = "RequireStaff")]
[Route("api/customers/imports")]
public sealed class CustomerImportsController : ControllerBase
{
    private readonly ICustomerImportService _imports;

    public CustomerImportsController(ICustomerImportService imports)
    {
        _imports = imports;
    }

    [HttpGet("template.csv")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult Template()
    {
        var call = _imports.Template();
        if (!call.Succeeded)
        {
            return Problem(call.Code!, call.Detail!, call.Status);
        }

        return File(call.Value!, DocumentFiles.CsvContentType, CustomerImportRules.TemplateFileName);
    }

    [HttpPost]
    [RequestSizeLimit(CustomerImportRules.RequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = CustomerImportRules.RequestBytes)]
    [ProducesResponseType(typeof(ImportPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Preview(IFormFile? file, CancellationToken cancellationToken)
    {
        Stream? content = null;
        if (file is not null)
        {
            content = file.OpenReadStream();
        }

        try
        {
            var call = await _imports.PreviewAsync(content, file?.FileName, cancellationToken).ConfigureAwait(false);
            return call.Succeeded ? Ok(call.Value) : Problem(call.Code!, call.Detail!, call.Status);
        }
        finally
        {
            if (content is not null)
            {
                await content.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    [HttpPost("{id}/validate")]
    [ProducesResponseType(typeof(ImportValidationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Validate(string id, [FromBody] ImportMappingRequest? mapping, CancellationToken cancellationToken)
    {
        var call = await _imports.ValidateAsync(id, mapping, cancellationToken).ConfigureAwait(false);
        return call.Succeeded ? Ok(call.Value) : Problem(call.Code!, call.Detail!, call.Status);
    }

    [HttpPost("{id}/commit")]
    [ProducesResponseType(typeof(ImportCommitDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Commit(
        string id,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ImportCommitRequest? body,
        CancellationToken cancellationToken)
    {
        var call = await _imports.CommitAsync(id, body?.Duplicates, cancellationToken).ConfigureAwait(false);
        return call.Succeeded ? Ok(call.Value) : Problem(call.Code!, call.Detail!, call.Status);
    }

    [HttpPost("{id}/undo")]
    [ProducesResponseType(typeof(ImportUndoDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Undo(string id, CancellationToken cancellationToken)
    {
        var call = await _imports.UndoAsync(id, cancellationToken).ConfigureAwait(false);
        return call.Succeeded ? Ok(call.Value) : Problem(call.Code!, call.Detail!, call.Status);
    }

    [HttpGet("{id}/problems.csv")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Problems(string id, CancellationToken cancellationToken)
    {
        var call = await _imports.ProblemsAsync(id, cancellationToken).ConfigureAwait(false);
        if (!call.Succeeded)
        {
            return Problem(call.Code!, call.Detail!, call.Status);
        }

        var rows = call.Value ?? [];
        await DocumentResponses.WriteCsvAsync(
            Response,
            CustomerImportRules.ProblemsFileName,
            CustomerImportRules.ProblemHeaders,
            async (writer, ct) =>
            {
                foreach (var row in rows)
                {
                    await writer.WriteRowAsync(
                    [
                        CsvCell.Number(row.Row),
                        CsvCell.Text(row.Name),
                        CsvCell.Text(row.Phone),
                        CsvCell.Text(row.Email),
                        CsvCell.Text(row.Notes),
                        CsvCell.Text(row.Result)
                    ], ct).ConfigureAwait(false);
                }
            },
            totalRows: rows.Count,
            maxRows: Math.Max(rows.Count, 1),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return new EmptyResult();
    }

    private ObjectResult Problem(string code, string detail, int status)
    {
        if (code == CustomerImportRules.ForbiddenCode)
        {
            return ApiProblems.ImportForbidden(HttpContext);
        }

        var title = code switch
        {
            CustomerImportRules.NotFoundCode => "Import not found",
            CustomerImportRules.ExpiredCode => "Upload expired",
            CustomerImportRules.FileTypeCode => "Choose a file",
            CustomerImportRules.TooBigCode => "File too big",
            CustomerImportRules.MappingCode => "Match the columns",
            CustomerImportRules.EmptyCode => "No customers",
            CustomerImportRules.UndoneCode => "Import undone",
            RecordErrorMessages.Validation => "Check the file",
            _ => "Check the file"
        };
        return ApiProblems.Create(HttpContext, status, code, title, detail);
    }
}
