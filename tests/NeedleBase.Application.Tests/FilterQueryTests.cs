using NeedleBase.Application.Common;
using NeedleBase.Application.Reports;

namespace NeedleBase.Application.Tests;

/// <summary>Web-plan D2: Accra date filters and closed report ranges.</summary>
public class FilterQueryTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("2026-12-01", "2026-12-01")]
    [InlineData(" 2020-01-01 ", "2020-01-01")]
    [InlineData("2100-12-31", "2100-12-31")]
    public void Date_parsing_accepts(string? input, string? expected)
    {
        var day = FilterDates.TryParse(input);
        Assert.Equal(expected, day is { } d ? FilterDates.Format(d) : null);
    }

    [Theory]
    [InlineData("2019-12-31")]
    [InlineData("2101-01-01")]
    [InlineData("2026-13-01")]
    [InlineData("2026-1-1")]
    [InlineData("01/12/2026")]
    [InlineData("2026/12/01")]
    [InlineData("abcd-ef-gh")]
    public void Date_parsing_rejects(string input) => Assert.Null(FilterDates.TryParse(input));

    [Fact]
    public void Utc_window_is_half_open_accra_days()
    {
        var (from, to) = FilterDates.UtcWindow(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        Assert.Equal(BusinessTime.StartOfDayUtc(new DateOnly(2026, 11, 1)), from);
        Assert.Equal(BusinessTime.StartOfDayUtc(new DateOnly(2026, 12, 1)), to);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData(" ab ", "ab")]
    [InlineData("abcdef", "abc")]
    public void Query_text_normalizes(string? input, string? expected) =>
        Assert.Equal(expected, QueryText.Normalize(input, 3));

    [Fact]
    public void Query_text_does_not_split_an_emoji()
    {
        // "🙂x" is 3 UTF-16 units; max 2 keeps the whole emoji (not a lone surrogate).
        Assert.Equal("🙂", QueryText.Normalize("🙂x", 2));
        Assert.Null(QueryText.Normalize("🙂", 1)); // would be only a high surrogate → dropped
        Assert.Equal("a", QueryText.Normalize("a🙂", 1));
    }

    [Fact]
    public void Query_text_rejects_zero_max() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => QueryText.Normalize("x", 0));

    [Theory]
    [InlineData("2026-11-01", "2026-11-30")]
    [InlineData("2026-12-01", "2026-12-01")] // single day
    [InlineData("2020-01-01", "2022-01-01")] // exactly 24 months
    [InlineData("2024-01-31", "2026-01-31")]
    public void Range_accepts(string from, string to)
    {
        Assert.True(ReportRules.TryResolveRange(from, to, Today, out var a, out var b));
        Assert.Equal(from, FilterDates.Format(a));
        Assert.Equal(to, FilterDates.Format(b));
    }

    [Theory]
    [InlineData(null, "2026-11-30")]
    [InlineData("2026-11-01", null)]
    [InlineData("", "2026-11-30")]
    [InlineData("2026-11-30", "2026-11-01")] // from after to
    [InlineData("2019-12-01", "2020-01-15")] // before earliest
    [InlineData("2026-12-02", "2026-12-02")] // after today
    [InlineData("2026-11-01", "2026-12-02")] // to after today
    [InlineData("2020-01-01", "2022-01-02")] // more than 24 months
    [InlineData("2024-01-01", "2026-01-02")]
    [InlineData("bad", "2026-11-01")]
    public void Range_rejects(string? from, string? to) =>
        Assert.False(ReportRules.TryResolveRange(from, to, Today, out _, out _));

    [Fact]
    public void Range_label_uses_en_gh() =>
        Assert.Equal("01 Nov 2026 to 30 Nov 2026", ReportRules.RangeLabel(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));

    [Fact]
    public void Range_codes_and_limits_are_stable()
    {
        Assert.Equal("REPORT_RANGE_INVALID", ReportRules.RangeInvalidCode);
        Assert.Equal("Choose a start date before the end date, up to 24 months apart.", ReportRules.RangeInvalidMessage);
        Assert.Equal(24, ReportRules.MaxRangeMonths);
    }
}
