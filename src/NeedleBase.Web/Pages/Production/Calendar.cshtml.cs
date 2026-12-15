using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Production;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Production;

/// <summary>
/// Month and week calendar of due dates and fittings (web-production P3). Workshop office tools.
/// A Tailor sees only their own orders. Narrow screens use the agenda; 1024px and up shows the month grid.
/// </summary>
public class CalendarModel : AppPageModel
{
    public const int MonthCellCap = 4;

    private readonly INeedleBaseApi _api;

    public CalendarModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? View { get; set; }
    [BindProperty(SupportsGet = true)] public string? Cursor { get; set; }
    [BindProperty(SupportsGet = true)] public string? Who { get; set; }
    [BindProperty(SupportsGet = true)] public string? Sheets { get; set; }

    public bool Week { get; private set; }
    public bool NeedsUpgrade { get; private set; }
    public bool OwnOrdersOnly { get; private set; }
    public string RangeLabel { get; private set; } = string.Empty;
    public string FromText { get; private set; } = string.Empty;
    public string ToText { get; private set; } = string.Empty;
    public string CursorText { get; private set; } = string.Empty;
    public string Previous { get; private set; } = string.Empty;
    public string Next { get; private set; } = string.Empty;
    public string TodayText { get; private set; } = string.Empty;
    public string WeekFrom { get; private set; } = string.Empty;
    public string WeekTo { get; private set; } = string.Empty;
    public ProductionCalendarDto? Calendar { get; private set; }
    public IReadOnlyList<CalendarCell[]> MonthWeeks { get; private set; } = [];
    public IReadOnlyList<StaffNameDto> Staff { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        OwnOrdersOnly = User.Role() == BusinessRole.Tailor;
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        TodayText = Text(today);
        WeekFrom = TodayText;
        WeekTo = Text(today.AddDays(6));
        Resolve(today);

        var who = OwnOrdersOnly ? "me" : Who;
        var calendarTask = _api.GetProductionCalendarAsync(FromText, ToText, who, cancellationToken);
        var staffTask = OwnOrdersOnly
            ? Task.FromResult(ApiResult<IReadOnlyList<StaffNameDto>>.Ok(Array.Empty<StaffNameDto>()))
            : _api.GetStaffNamesAsync(cancellationToken);
        await Task.WhenAll(calendarTask, staffTask);

        var result = await calendarTask;
        if (!result.IsSuccess)
        {
            if (result.Code == OfficeToolsRules.NotAllowedCode)
            {
                NeedsUpgrade = true;
                return Page();
            }

            return Fail(result) ?? Page();
        }

        Calendar = result.Value;
        Staff = staffTask.Result.IsSuccess ? staffTask.Result.Value! : [];
        MonthWeeks = BuildWeeks(Calendar!);
        Loaded = true;
        return Page();
    }

    public async Task<IActionResult> OnGetSheetsAsync(string? from, string? to, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
        {
            return RedirectToPage(new { view = View, cursor = Cursor, who = Who });
        }

        var result = await _api.DownloadDocumentAsync(
            $"api/production/job-sheets.pdf?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}",
            "job-sheets.pdf",
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            // Only a real empty week says so. A plan refusal or a dropped connection must not look like "nothing due".
            var empty = result.Code == OrderErrorMessages.OrderNotFound;
            return RedirectToPage(new { view = View, cursor = Cursor, who = Who, sheets = empty ? "none" : null });
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    public static string KindLabel(string kind) => kind switch
    {
        ProductionRules.Fitting => "Fitting",
        ProductionRules.Overdue => "Overdue",
        _ => "Due"
    };

    private void Resolve(DateOnly today)
    {
        var cursor = DateOnly.TryParseExact(Cursor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : today;
        Week = string.Equals(View, "week", StringComparison.OrdinalIgnoreCase);
        View = Week ? "week" : "month";
        DateOnly from;
        DateOnly to;
        if (Week)
        {
            from = cursor.AddDays(-(((int)cursor.DayOfWeek + 6) % 7));
            to = from.AddDays(6);
            Previous = Text(from.AddDays(-7));
            Next = Text(from.AddDays(7));
            RangeLabel = $"{ProductionPlanner.FormatDay(from)} – {ProductionPlanner.FormatDay(to)}";
        }
        else
        {
            from = new DateOnly(cursor.Year, cursor.Month, 1);
            to = from.AddMonths(1).AddDays(-1);
            Previous = Text(from.AddMonths(-1));
            Next = Text(from.AddMonths(1));
            RangeLabel = from.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("en-GH"));
        }

        FromText = Text(from);
        ToText = Text(to);
        CursorText = Text(from);
    }

    private static CalendarCell[][] BuildWeeks(ProductionCalendarDto calendar)
    {
        var byDate = calendar.Days.ToDictionary(d => d.Date);
        if (calendar.Days.Count == 0)
        {
            return [];
        }

        var start = calendar.From;
        var pad = ((int)start.DayOfWeek + 6) % 7;
        var cells = new List<CalendarCell>();
        for (var i = 0; i < pad; i++)
        {
            cells.Add(new CalendarCell(null, []));
        }

        for (var day = start; day <= calendar.To; day = day.AddDays(1))
        {
            cells.Add(new CalendarCell(day, byDate.TryGetValue(day, out var found) ? found.Entries : []));
        }

        while (cells.Count % 7 != 0)
        {
            cells.Add(new CalendarCell(null, []));
        }

        return cells.Chunk(7).ToArray();
    }

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public sealed record CalendarCell(DateOnly? Date, IReadOnlyList<ProductionCalendarEntryDto> Entries);
}
