using NeedleBase.Application.Common;
using NeedleBase.Application.Customers;

namespace NeedleBase.Application.Tests;

public class CustomerInsightRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    [Theory]
    [InlineData(null, "regulars")]
    [InlineData("  ", "regulars")]
    [InlineData("Regulars", "regulars")]
    [InlineData("lapsed", "lapsed")]
    public void Kind_accepts_the_two_lists(string? kind, string expected)
    {
        Assert.True(CustomerInsightRules.TryKind(kind, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Fact]
    public void Kind_refuses_anything_else()
    {
        Assert.False(CustomerInsightRules.TryKind("owed", out _));
    }

    [Theory]
    [InlineData(null, 90)]
    [InlineData(90, 90)]
    [InlineData(180, 180)]
    [InlineData(365, 365)]
    public void Days_accepts_the_three_choices(int? days, int expected)
    {
        Assert.True(CustomerInsightRules.TryDays(days, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(91)]
    public void Days_refuses_any_other_number(int days)
    {
        Assert.False(CustomerInsightRules.TryDays(days, out _));
    }

    [Fact]
    public void Window_starts_at_the_accra_day_twelve_months_ago()
    {
        Assert.Equal(new DateTimeOffset(2025, 12, 8, 0, 0, 0, TimeSpan.Zero), CustomerInsightRules.RegularWindowStart(Today));
        Assert.Equal(new DateTimeOffset(2026, 9, 9, 0, 0, 0, TimeSpan.Zero), CustomerInsightRules.LapsedBefore(Today, 90));
    }

    [Fact]
    public void Miss_you_uses_the_first_name_and_a_plain_hello_without_one()
    {
        Assert.Equal(
            "Hello Ama, this is Test Stitches. It's been a while — we'd love to make something for you again. Come and see our new styles. Thank you.",
            CustomerInsightRules.MissYou("Ama", "Test Stitches"));
        Assert.StartsWith("Hello, this is NeedleBase.", CustomerInsightRules.MissYou(null, "  "));
    }

    [Fact]
    public void Regulars_need_three_recent_orders_and_sort_by_spend_then_name()
    {
        var at = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var picks = CustomerInsightRules.Select(CustomerInsightRules.Regulars, null,
        [
            new("c-low", "Zula", "+1", 3, 3, at, 10m),
            new("c-two", "Ama", "+2", 2, 9, at, 500m),
            new("c-high", "Kojo", "+3", 4, 4, at, 40m),
            new("c-tie", "Ama", "+4", 3, 3, at, 40m)
        ]);

        Assert.Equal(["c-tie", "c-high", "c-low"], picks.Select(p => p.Id));
        Assert.Equal(3, picks[0].OrderCount);
        Assert.Equal(4, picks[1].OrderCount);
    }

    [Fact]
    public void Lapsed_is_a_visit_strictly_before_the_cutoff_and_at_least_one_real_order()
    {
        var cut = CustomerInsightRules.LapsedBefore(Today, 90);
        var picks = CustomerInsightRules.Select(CustomerInsightRules.Lapsed, cut,
        [
            new("on-the-day", "Ama", "+1", 0, 2, cut, 0m),
            new("older", "Kojo", "+2", 0, 1, cut.AddTicks(-1), 0m),
            new("same-moment-later-name", "Zula", "+3", 0, 1, cut.AddTicks(-1), 0m),
            new("cancelled-only", "Yaa", "+4", 0, 0, cut.AddDays(-10), 0m),
            new("no-visit", "Esi", "+5", 0, 1, null, 0m)
        ]);

        Assert.Equal(["older", "same-moment-later-name"], picks.Select(p => p.Id));
        Assert.All(picks, p => Assert.Equal(1, p.OrderCount));
        Assert.Equal("Everyone has been back in the last 90 days.", CustomerInsightRules.EmptyLapsed(90));
    }

    [Fact]
    public void A_visit_on_the_boundary_day_is_not_lapsed()
    {
        var cut = BusinessTime.StartOfDayUtc(Today.AddDays(-90));
        var picks = CustomerInsightRules.Select(CustomerInsightRules.Lapsed, cut,
            [new("boundary", "Ama", "+1", 1, 1, cut, 0m)]);
        Assert.Empty(picks);
    }
}
