using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Customers;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Customers;

/// <summary>
/// Spreadsheet import wizard (C5). Owner/Manager on every paid plan. Four server-rendered steps; no script required.
/// Wizard bags live in the session (not Cookie TempData) so a large check result still fits.
/// </summary>
[RequestSizeLimit(CustomerImportRules.RequestBytes)]
[RequestFormLimits(MultipartBodyLengthLimit = CustomerImportRules.RequestBytes)]
public class ImportModel : AppPageModel
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string PreviewBagKey = "import-preview";
    private const string CheckBagKey = "import-check";
    private const string DoneBagKey = "import-done";
    private const string UndoBagKey = "import-undo";

    private readonly INeedleBaseApi _api;

    public ImportModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? Step { get; set; }
    [BindProperty(SupportsGet = true)] public string? ImportId { get; set; }

    [BindProperty] public IFormFile? Upload { get; set; }
    [BindProperty] public int? NameColumn { get; set; }
    [BindProperty] public int? PhoneColumn { get; set; }
    [BindProperty] public int? EmailColumn { get; set; }
    [BindProperty] public int? NotesColumn { get; set; }
    [BindProperty] public string? Duplicates { get; set; }
    [BindProperty] public bool ConfirmUndo { get; set; }

    [TempData] public string? Flash { get; set; }

    public int StepNumber { get; private set; } = 1;
    public string StepTitle => CustomerImportRules.StepHeading(StepNumber);
    public bool CanImport { get; private set; }
    public bool IsReadOnly { get; private set; }
    public string? FormError { get; private set; }
    public bool ConfirmingUndo { get; private set; }

    public ImportPreviewDto? Preview { get; private set; }
    public ImportValidationDto? Check { get; private set; }
    public ImportCommitDto? Done { get; private set; }
    public ImportUndoDto? Undo { get; private set; }

    public string UploadHelp => CustomerImportRules.UploadHelp;
    public string UnmappedLabel => CustomerImportRules.UnmappedLabel;
    public string SkipLabel => CustomerImportRules.SkipLabel;
    public string FillLabel => CustomerImportRules.FillLabel;
    public string SkipChoice => CustomerImportRules.SkipChoice;
    public string FillChoice => CustomerImportRules.FillChoice;

    public string? CheckCountsText => Check is null
        ? null
        : CustomerImportRules.CheckCounts(Check.NewCount, Check.AlreadyCount, Check.ProblemCount);

    public IReadOnlyList<ImportCheckedRowDto> ProblemRows => Check is null
        ? []
        : Check.Rows.Where(r => CustomerImportRules.IsProblemRow(r.Result)).ToList();

    public string? UndoConfirmText => Done is { Added: > 0 } d
        ? CustomerImportRules.UndoConfirm(d.Added)
        : null;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!await GateAsync(cancellationToken))
        {
            return Page();
        }

        ResolveStep();
        if (StepNumber == 1)
        {
            if (!string.IsNullOrWhiteSpace(Flash))
            {
                FormError = Flash;
            }

            Loaded = true;
            return Page();
        }

        if (string.IsNullOrWhiteSpace(ImportId))
        {
            return RedirectToUpload(CustomerImportRules.NotFoundMessage);
        }

        if (StepNumber == 2)
        {
            Preview = ReadBag<ImportPreviewDto>(PreviewBagKey);
            if (Preview is null || !string.Equals(Preview.ImportId, ImportId, StringComparison.Ordinal))
            {
                return RedirectToUpload(CustomerImportRules.NotFoundMessage);
            }

            NameColumn ??= Preview.Suggested.Name;
            PhoneColumn ??= Preview.Suggested.Phone;
            EmailColumn ??= Preview.Suggested.Email;
            NotesColumn ??= Preview.Suggested.Notes;
            Loaded = true;
            return Page();
        }

        if (StepNumber == 3)
        {
            Check = ReadBag<ImportValidationDto>(CheckBagKey);
            if (Check is null || !string.Equals(Check.ImportId, ImportId, StringComparison.Ordinal))
            {
                return RedirectToUpload(CustomerImportRules.NotFoundMessage);
            }

            Duplicates ??= CustomerImportRules.SkipChoice;
            Loaded = true;
            return Page();
        }

        Done = ReadBag<ImportCommitDto>(DoneBagKey);
        Undo = ReadBag<ImportUndoDto>(UndoBagKey);
        if (Done is null || !string.Equals(Done.ImportId, ImportId, StringComparison.Ordinal))
        {
            return RedirectToUpload(CustomerImportRules.NotFoundMessage);
        }

        Loaded = true;
        return Page();
    }

    public async Task<IActionResult> OnPostUploadAsync(CancellationToken cancellationToken)
    {
        if (!await GateAsync(cancellationToken))
        {
            StepNumber = 1;
            return Page();
        }

        StepNumber = 1;
        if (IsReadOnly)
        {
            FormError = CustomerImportRules.ReadOnlyPageMessage;
            Loaded = true;
            return Page();
        }

        if (Upload is null || Upload.Length == 0)
        {
            FormError = CustomerImportRules.FileTypeMessage;
            Loaded = true;
            return Page();
        }

        await using var stream = Upload.OpenReadStream();
        var result = await _api.PreviewCustomerImportAsync(stream, Upload.FileName, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return FailUpload(result);
        }

        WriteBag(PreviewBagKey, SlimPreview(result.Value));
        ClearBag(CheckBagKey);
        ClearBag(DoneBagKey);
        ClearBag(UndoBagKey);
        return RedirectToPage(new { step = "match", importId = result.Value.ImportId });
    }

    public async Task<IActionResult> OnPostMatchAsync(CancellationToken cancellationToken)
    {
        if (!await GateAsync(cancellationToken))
        {
            StepNumber = 2;
            return Page();
        }

        StepNumber = 2;
        if (string.IsNullOrWhiteSpace(ImportId))
        {
            return RedirectToUpload(CustomerImportRules.NotFoundMessage);
        }

        Preview = ReadBag<ImportPreviewDto>(PreviewBagKey);
        if (Preview is null || !string.Equals(Preview.ImportId, ImportId, StringComparison.Ordinal))
        {
            return RedirectToUpload(CustomerImportRules.NotFoundMessage);
        }

        if (IsReadOnly)
        {
            FormError = CustomerImportRules.ReadOnlyPageMessage;
            Loaded = true;
            return Page();
        }

        var mapping = new ImportMappingRequest
        {
            Name = NameColumn,
            Phone = PhoneColumn,
            Email = EmailColumn,
            Notes = NotesColumn
        };
        if (CustomerImportRules.MappingError(mapping, Preview.Columns.Count) is { } mappingError)
        {
            FormError = mappingError;
            Loaded = true;
            return Page();
        }

        var result = await _api.ValidateCustomerImportAsync(ImportId, mapping, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return FailMatch(result);
        }

        WriteBag(CheckBagKey, SlimCheck(result.Value));
        ClearBag(DoneBagKey);
        ClearBag(UndoBagKey);
        return RedirectToPage(new { step = "check", importId = ImportId });
    }

    public async Task<IActionResult> OnPostCommitAsync(CancellationToken cancellationToken)
    {
        if (!await GateAsync(cancellationToken))
        {
            StepNumber = 3;
            return Page();
        }

        StepNumber = 3;
        if (string.IsNullOrWhiteSpace(ImportId))
        {
            return RedirectToUpload(CustomerImportRules.NotFoundMessage);
        }

        Check = ReadBag<ImportValidationDto>(CheckBagKey);
        if (Check is null || !string.Equals(Check.ImportId, ImportId, StringComparison.Ordinal))
        {
            return RedirectToUpload(CustomerImportRules.NotFoundMessage);
        }

        if (IsReadOnly)
        {
            FormError = CustomerImportRules.ReadOnlyPageMessage;
            Loaded = true;
            return Page();
        }

        if (!CustomerImportRules.TryChoice(Duplicates, out _))
        {
            FormError = CustomerImportRules.BadChoiceMessage;
            Duplicates = CustomerImportRules.SkipChoice;
            Loaded = true;
            return Page();
        }

        var result = await _api.CommitCustomerImportAsync(ImportId, Duplicates, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return FailCheck(result);
        }

        WriteBag(DoneBagKey, result.Value);
        ClearBag(UndoBagKey);
        return RedirectToPage(new { step = "done", importId = ImportId });
    }

    public async Task<IActionResult> OnPostUndoAsync(CancellationToken cancellationToken)
    {
        if (!await GateAsync(cancellationToken))
        {
            StepNumber = 4;
            return Page();
        }

        StepNumber = 4;
        if (string.IsNullOrWhiteSpace(ImportId))
        {
            return RedirectToUpload(CustomerImportRules.NotFoundMessage);
        }

        Done = ReadBag<ImportCommitDto>(DoneBagKey);
        if (Done is null || !string.Equals(Done.ImportId, ImportId, StringComparison.Ordinal))
        {
            return RedirectToUpload(CustomerImportRules.NotFoundMessage);
        }

        if (IsReadOnly)
        {
            FormError = CustomerImportRules.ReadOnlyPageMessage;
            Loaded = true;
            return Page();
        }

        if (!ConfirmUndo)
        {
            ConfirmingUndo = true;
            Loaded = true;
            return Page();
        }

        var result = await _api.UndoCustomerImportAsync(ImportId, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            if (result.Status == HttpStatusCode.Unauthorized)
            {
                return Fail(result)!;
            }

            FormError = result.Unreachable
                ? CustomerFormModel.OfflineFormMessage
                : result.Message ?? CustomerImportRules.NotFoundMessage;
            ConfirmingUndo = true;
            Loaded = true;
            return Page();
        }

        WriteBag(UndoBagKey, result.Value);
        return RedirectToPage(new { step = "done", importId = ImportId });
    }

    public async Task<IActionResult> OnGetTemplateAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            return Forbid();
        }

        var result = await _api.DownloadDocumentAsync(
            "api/customers/imports/template.csv",
            CustomerImportRules.TemplateFileName,
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return RedirectToPage(new { step = "upload" });
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    public async Task<IActionResult> OnGetProblemsAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(ImportId))
        {
            return RedirectToPage(new { step = "upload" });
        }

        var result = await _api.DownloadDocumentAsync(
            "api/customers/imports/" + Uri.EscapeDataString(ImportId) + "/problems.csv",
            CustomerImportRules.ProblemsFileName,
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return RedirectToPage(new { step = "done", importId = ImportId });
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    private async Task<bool> GateAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            PageError = CustomerImportRules.ForbiddenMessage;
            CanRetry = false;
            return false;
        }

        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        IsReadOnly = status?.IsReadOnly == true;
        CanImport = WriteAccess.CanWrite(status);
        return true;
    }

    private void ResolveStep()
    {
        StepNumber = Step?.Trim().ToLowerInvariant() switch
        {
            "match" => 2,
            "check" => 3,
            "done" => 4,
            _ => 1
        };
    }

    private RedirectToPageResult RedirectToUpload(string message)
    {
        Flash = message;
        return RedirectToPage(new { step = "upload" });
    }

    private IActionResult FailUpload(ApiResult<ImportPreviewDto> result)
    {
        if (result.Status == HttpStatusCode.Unauthorized)
        {
            return Fail(result)!;
        }

        FormError = result.Unreachable
            ? CustomerFormModel.OfflineFormMessage
            : result.Message ?? CustomerImportRules.FileTypeMessage;
        Loaded = true;
        return Page();
    }

    private IActionResult FailMatch(ApiResult<ImportValidationDto> result)
    {
        if (result.Status == HttpStatusCode.Unauthorized)
        {
            return Fail(result)!;
        }

        FormError = result.Unreachable
            ? CustomerFormModel.OfflineFormMessage
            : result.Message ?? CustomerImportRules.MappingMessage;
        if (result.Code is CustomerImportRules.ExpiredCode or CustomerImportRules.NotFoundCode or CustomerImportRules.UndoneCode)
        {
            return RedirectToUpload(FormError);
        }

        Loaded = true;
        return Page();
    }

    private IActionResult FailCheck(ApiResult<ImportCommitDto> result)
    {
        if (result.Status == HttpStatusCode.Unauthorized)
        {
            return Fail(result)!;
        }

        FormError = result.Unreachable
            ? CustomerFormModel.OfflineFormMessage
            : result.Message ?? CustomerImportRules.BadChoiceMessage;
        if (result.Code is CustomerImportRules.ExpiredCode or CustomerImportRules.NotFoundCode or CustomerImportRules.UndoneCode)
        {
            return RedirectToUpload(FormError);
        }

        Loaded = true;
        return Page();
    }

    /// <summary>Preview sample rows are unused on Match; drop them so the session bag stays small.</summary>
    internal static ImportPreviewDto SlimPreview(ImportPreviewDto preview) =>
        preview with { Rows = [] };

    /// <summary>Check only needs counts + problem rows; storing every New row blows Cookie TempData and bloats Session.</summary>
    internal static ImportValidationDto SlimCheck(ImportValidationDto check) =>
        check with
        {
            Rows = check.Rows.Where(r => CustomerImportRules.IsProblemRow(r.Result)).ToList()
        };

    private void WriteBag<T>(string key, T value) =>
        HttpContext.Session.SetString(key, JsonSerializer.Serialize(value, Json));

    private T? ReadBag<T>(string key)
    {
        var json = HttpContext.Session.GetString(key);
        if (string.IsNullOrWhiteSpace(json))
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, Json);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private void ClearBag(string key) => HttpContext.Session.Remove(key);
}
