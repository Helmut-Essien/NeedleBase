using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Reports;
using NeedleBase.Application.Reports;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Reports;

/// <summary>
/// Any-period report (web-reports R3–R5). Owner/Manager; the Api decides the plan. Charts are server-drawn SVG.
/// </summary>
public class RangeModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public RangeModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty(SupportsGet = true)] public string? Preset { get; set; }
    [BindProperty(SupportsGet = true)] public string? From { get; set; }
    [BindProperty(SupportsGet = true)] public string? To { get; set; }

    public RangeReportDto? Report { get; private set; }
    public bool NeedsUpgrade { get; private set; }
    public string? RangeError { get; private set; }
    public string ResolvedFrom { get; private set; } = string.Empty;
    public string ResolvedTo { get; private set; } = string.Empty;
    public RangeChart? Chart { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments())
        {
            PageError = ReportRules.ForbiddenMessage;
            CanRetry = false;
            return Page();
        }

        if (!TryResolve(out var from, out var to))
        {
            RangeError = ReportRules.RangeInvalidMessage;
            return Page();
        }

        Remember(from, to);
        var result = await _api.GetRangeReportAsync(ResolvedFrom, ResolvedTo, cancellationToken);
        if (!result.IsSuccess)
        {
            if (result.Code == ReportRules.NotAllowedCode)
            {
                NeedsUpgrade = true;
                return Page();
            }

            if (result.Code == ReportRules.RangeInvalidCode)
            {
                RangeError = ReportRules.RangeInvalidMessage;
                return Page();
            }

            return Fail(result) ?? Page();
        }

        Report = result.Value;
        Chart = Report is null ? null : RangeChart.From(Report);
        Loaded = true;
        return Page();
    }

    public Task<IActionResult> OnGetPdfAsync(CancellationToken cancellationToken) =>
        DownloadAsync(pdf: true, cancellationToken);

    public Task<IActionResult> OnGetPackAsync(CancellationToken cancellationToken) =>
        DownloadAsync(pdf: false, cancellationToken);

    private async Task<IActionResult> DownloadAsync(bool pdf, CancellationToken cancellationToken)
    {
        if (!User.CanSeePayments() || !TryResolve(out var from, out var to))
        {
            return RedirectToPage("/Reports/Range");
        }

        var fromText = Text(from);
        var toText = Text(to);
        var path = pdf
            ? $"api/reports/range.pdf?from={fromText}&to={toText}"
            : $"api/reports/accountant-pack?from={fromText}&to={toText}";
        var result = await _api.DownloadDocumentAsync(path, pdf ? "report.pdf" : "accountant-pack.zip", cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return RedirectToPage("/Reports/Range", new { from = fromText, to = toText });
        }

        return File(result.Value.Bytes, result.Value.ContentType, result.Value.FileName);
    }

    private bool TryResolve(out DateOnly from, out DateOnly to)
    {
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        if (ReportPresets.TryResolve(Preset, today, out from, out to))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(Preset) && string.IsNullOrWhiteSpace(From) && string.IsNullOrWhiteSpace(To))
        {
            Preset = ReportPresets.ThisMonth;
            return ReportPresets.TryResolve(ReportPresets.ThisMonth, today, out from, out to);
        }

        return ReportRules.TryResolveRange(From, To, today, out from, out to);
    }

    private void Remember(DateOnly from, DateOnly to)
    {
        ResolvedFrom = Text(from);
        ResolvedTo = Text(to);
        From = ResolvedFrom;
        To = ResolvedTo;
        Preset = string.IsNullOrWhiteSpace(Preset) ? ReportPresets.Custom : Preset;
    }

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>SVG geometry for the money-in / spent columns and the profit line. No inline styles.</summary>
    public sealed class RangeChart
    {
        public const int Baseline = 100;
        public const int Plot = 80;

        public string ViewBox { get; private init; } = "0 0 56 200";
        public string ProfitPoints { get; private init; } = string.Empty;
        public IReadOnlyList<Bar> Bars { get; private init; } = [];

        public static RangeChart From(RangeReportDto report)
        {
            var max = 1m;
            foreach (var month in report.Months)
            {
                max = Math.Max(max, Math.Max(month.MoneyIn, Math.Max(month.Spent, Math.Abs(month.Profit))));
            }

            var bars = new List<Bar>(report.Months.Count);
            var points = new List<string>(report.Months.Count);
            for (var i = 0; i < report.Months.Count; i++)
            {
                var month = report.Months[i];
                var x = i * 56;
                bars.Add(new Bar(
                    month.Label,
                    Num(x + 8),
                    Num(x + 26),
                    Num(Baseline - Height(month.MoneyIn, max)),
                    Num(Height(month.MoneyIn, max)),
                    Num(Baseline - Height(month.Spent, max)),
                    Num(Height(month.Spent, max))));
                points.Add(Num(x + 28) + "," + Num(Baseline - Height(month.Profit, max)));
            }

            // One month is the default. A single point draws no line, so span the two columns.
            if (points.Count == 1)
            {
                var y = points[0][(points[0].IndexOf(',') + 1)..];
                points[0] = "8," + y;
                points.Add("48," + y);
            }

            var width = Math.Max(56, report.Months.Count * 56);
            return new RangeChart
            {
                ViewBox = $"0 0 {width.ToString(CultureInfo.InvariantCulture)} 200",
                ProfitPoints = string.Join(' ', points),
                Bars = bars
            };
        }

        private static double Height(decimal value, decimal max) => (double)(value / max) * Plot;

        private static string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        public sealed record Bar(string Label, string MoneyX, string SpentX, string MoneyY, string MoneyH, string SpentY, string SpentH);
    }
}
