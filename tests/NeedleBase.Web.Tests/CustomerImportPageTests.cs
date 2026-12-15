using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Customers;
using NeedleBase.Web.Pages.Customers;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>Import wizard (C5): role gate, read-only copy, session bags, template and undo.</summary>
public class CustomerImportPageTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static ImportPreviewDto SamplePreview() => new(
        "imp1",
        "book.csv",
        ["Client name", "Mobile", "Email", "Notes"],
        new ImportMappingDto(0, 1, null, null),
        [new ImportPreviewRowDto(2, ["Ama", "024 555 0123", "", ""])],
        new ImportStatsDto(1, 4));

    private static ImportValidationDto SampleCheck() => new(
        "imp1",
        1,
        1,
        1,
        [
            new ImportCheckedRowDto(2, "Ama Mensah", "024 555 0123", null, null, CustomerImportRules.NewResult),
            new ImportCheckedRowDto(3, "Kojo", "020 111 2233", null, null, "Duplicate (same phone as Kojo Boateng)"),
            new ImportCheckedRowDto(4, "", "024", null, null, CustomerImportRules.NameMissing)
        ]);

    private static ImportCommitDto SampleDone(int added = 1, int problems = 1) => new(
        "imp1",
        added,
        1,
        0,
        problems,
        CustomerImportRules.CommitSummary(added, 1, 0, problems, fill: false));

    private static ImportModel Page(FakeApi api, string role = "Owner", string? step = null, string? importId = null)
    {
        var query = new List<string>();
        if (step is not null)
        {
            query.Add("step=" + step);
        }

        if (importId is not null)
        {
            query.Add("importId=" + importId);
        }

        var page = Pages.With(
            new ImportModel(api) { Step = step, ImportId = importId },
            role,
            "/Customers/Import",
            query.Count == 0 ? "" : "?" + string.Join("&", query));
        return page;
    }

    private static void Seed<T>(ImportModel page, string key, T value) =>
        page.HttpContext.Session.SetString(key, JsonSerializer.Serialize(value, Json));

    private static IFormFile CsvFile(string name = "customers.csv", string body = "Name,Phone\nAma,024 555 0123\n")
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "File", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/csv"
        };
    }

    [Fact]
    public async Task Tailor_is_told_no_and_starter_can_open_upload()
    {
        var tailorApi = new FakeApi();
        var tailor = Page(tailorApi, "Tailor");
        await tailor.OnGetAsync(default);
        Assert.Equal(CustomerImportRules.ForbiddenMessage, tailor.PageError);
        Assert.False(tailor.CanRetry);
        Assert.DoesNotContain(tailorApi.Calls, c => c.StartsWith("import-", StringComparison.Ordinal));
        Assert.IsType<ForbidResult>(await tailor.OnGetTemplateAsync(default));

        var starterApi = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(new SubscriptionStatusDto { CanOfficeTools = false })
        };
        var starter = Page(starterApi);
        await starter.OnGetAsync(default);
        Assert.True(starter.Loaded);
        Assert.True(starter.CanImport);
        Assert.Null(starter.PageError);
        Assert.Equal(1, starter.StepNumber);
        Assert.Contains(CustomerImportRules.UploadHelp, starter.UploadHelp);
    }

    [Fact]
    public async Task Read_only_shop_sees_the_import_sentence_and_cannot_post()
    {
        var api = new FakeApi
        {
            Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(SubscriptionStatusDto.Unlocked with { IsReadOnly = true })
        };
        var page = Page(api);
        await page.OnGetAsync(default);
        Assert.True(page.IsReadOnly);
        Assert.False(page.CanImport);
        Assert.Null(page.PageError);

        page.Upload = CsvFile();
        var posted = await page.OnPostUploadAsync(default);
        Assert.IsType<PageResult>(posted);
        Assert.Equal(CustomerImportRules.ReadOnlyPageMessage, page.FormError);
        Assert.DoesNotContain("import-preview", api.Calls);

        Assert.IsType<FileContentResult>(await page.OnGetTemplateAsync(default));
        Assert.Contains(api.Calls, c => c.StartsWith("document:api/customers/imports/template.csv", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Upload_stores_preview_and_opens_match()
    {
        var api = new FakeApi();
        var page = Page(api);
        page.Upload = CsvFile("book.csv");

        var result = Assert.IsType<RedirectToPageResult>(await page.OnPostUploadAsync(default));
        Assert.Equal("match", result.RouteValues?["step"]);
        Assert.Equal("imp1", result.RouteValues?["importId"]);
        Assert.Equal("book.csv", api.LastImportFileName);
        Assert.Contains("import-preview", api.Calls);
        Assert.False(string.IsNullOrEmpty(page.HttpContext.Session.GetString("import-preview")));
    }

    [Fact]
    public async Task Match_validate_and_commit_walk_the_steps()
    {
        var api = new FakeApi();
        api.ValidateImport = (id, _) => ApiResult<ImportValidationDto>.Ok(SampleCheck() with { ImportId = id });
        api.CommitImport = (id, d) => ApiResult<ImportCommitDto>.Ok(SampleDone() with { ImportId = id });

        var match = Page(api, step: "match", importId: "imp1");
        Seed(match, "import-preview", SamplePreview());
        await match.OnGetAsync(default);
        Assert.Equal(2, match.StepNumber);
        Assert.Equal(0, match.NameColumn);
        Assert.Equal(1, match.PhoneColumn);
        Assert.Null(match.EmailColumn);

        match.NameColumn = 0;
        match.PhoneColumn = 1;
        var toCheck = Assert.IsType<RedirectToPageResult>(await match.OnPostMatchAsync(default));
        Assert.Equal("check", toCheck.RouteValues?["step"]);
        Assert.Equal(0, api.LastImportMapping?.Name);
        Assert.Equal(1, api.LastImportMapping?.Phone);

        var check = Page(api, step: "check", importId: "imp1");
        Seed(check, "import-check", SampleCheck());
        Seed(check, "import-preview", SamplePreview());
        await check.OnGetAsync(default);
        Assert.Equal("1 new · 1 already in NeedleBase · 1 with problems", check.CheckCountsText);
        Assert.Single(check.ProblemRows);
        Assert.Equal(CustomerImportRules.NameMissing, check.ProblemRows[0].Result);

        check.Duplicates = CustomerImportRules.SkipChoice;
        var toDone = Assert.IsType<RedirectToPageResult>(await check.OnPostCommitAsync(default));
        Assert.Equal("done", toDone.RouteValues?["step"]);
        Assert.Equal(CustomerImportRules.SkipChoice, api.LastImportDuplicates);
    }

    [Fact]
    public async Task Done_undo_asks_first_then_removes()
    {
        var api = new FakeApi();
        var page = Page(api, step: "done", importId: "imp1");
        Seed(page, "import-done", SampleDone(added: 3));
        await page.OnGetAsync(default);
        Assert.Equal(CustomerImportRules.UndoConfirm(3), page.UndoConfirmText);

        page.ConfirmUndo = false;
        await page.OnPostUndoAsync(default);
        Assert.True(page.ConfirmingUndo);
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("import-undo:", StringComparison.Ordinal));

        page.ConfirmUndo = true;
        var redirected = Assert.IsType<RedirectToPageResult>(await page.OnPostUndoAsync(default));
        Assert.Equal("done", redirected.RouteValues?["step"]);
        Assert.Contains("import-undo:imp1", api.Calls);
        Assert.False(string.IsNullOrEmpty(page.HttpContext.Session.GetString("import-undo")));
    }

    [Fact]
    public void Check_bag_keeps_problem_rows_only()
    {
        var full = new ImportValidationDto(
            "imp1",
            4997,
            2,
            1,
            Enumerable.Range(2, 5000)
                .Select(i => new ImportCheckedRowDto(i, "Ama", "024", null, null,
                    i == 5001 ? CustomerImportRules.NameMissing : CustomerImportRules.NewResult))
                .ToList());
        var slim = ImportModel.SlimCheck(full);
        Assert.Equal(4997, slim.NewCount);
        Assert.Single(slim.Rows);
        Assert.True(JsonSerializer.Serialize(slim, Json).Length < 2_000);
        Assert.True(JsonSerializer.Serialize(full, Json).Length > 100_000);
    }

    [Fact]
    public async Task Bad_file_and_missing_bag_show_plain_sentences()
    {
        var api = new FakeApi
        {
            PreviewImport = _ => ApiResult<ImportPreviewDto>.Fail(new ApiProblem(
                400, CustomerImportRules.FileTypeCode, null, CustomerImportRules.FileTypeMessage, new Dictionary<string, string[]>()))
        };
        var upload = Page(api);
        upload.Upload = CsvFile("notes.txt");
        await upload.OnPostUploadAsync(default);
        Assert.Equal(CustomerImportRules.FileTypeMessage, upload.FormError);

        var match = Page(api, step: "match", importId: "missing");
        var redirected = Assert.IsType<RedirectToPageResult>(await match.OnGetAsync(default));
        Assert.Equal("upload", redirected.RouteValues?["step"]);
        Assert.Equal(CustomerImportRules.NotFoundMessage, match.Flash);
    }

    [Fact]
    public async Task Expired_session_on_upload_sends_the_owner_to_sign_in()
    {
        var api = new FakeApi
        {
            PreviewImport = _ => ApiResult<ImportPreviewDto>.Fail(new ApiProblem(
                401, "SESSION_INVALID", null, "Sign in again.", new Dictionary<string, string[]>()))
        };
        var page = Page(api);
        page.Upload = CsvFile();
        var result = await page.OnPostUploadAsync(default);
        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.StartsWith("/Account/Login?returnUrl=", redirect.Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Problems_download_uses_the_import_id()
    {
        var api = new FakeApi();
        var page = Page(api, step: "done", importId: "imp1");
        var file = Assert.IsType<FileContentResult>(await page.OnGetProblemsAsync(default));
        Assert.Equal(CustomerImportRules.ProblemsFileName, file.FileDownloadName);
        Assert.Contains("document:api/customers/imports/imp1/problems.csv", api.Calls);
    }
}
