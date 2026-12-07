using NeedleBase.Application.Common;
using NeedleBase.Application.Owed;

namespace NeedleBase.Application.Tests;

public class OwedAgeTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);

    [Fact]
    public void DueTodayOrFuture_IsNotDueYet()
    {
        var created = BusinessTime.StartOfDayUtc(Today.AddDays(-40));
        Assert.Equal((OwedAge.NotDueYet, 0, true), OwedAge.Classify(Today, created, Today));
        Assert.Equal((OwedAge.NotDueYet, 0, true), OwedAge.Classify(Today.AddDays(7), created, Today));
    }

    [Fact]
    public void PastDue_UsesDueDate_NotCreated()
    {
        var created = BusinessTime.StartOfDayUtc(Today.AddDays(-100));
        var (bucket, age, notDue) = OwedAge.Classify(Today.AddDays(-10), created, Today);
        Assert.False(notDue);
        Assert.Equal(10, age);
        Assert.Equal(OwedAge.Days1To30, bucket);
    }

    [Fact]
    public void NoDue_UsesCreatedAccraDay()
    {
        var created = BusinessTime.StartOfDayUtc(Today.AddDays(-45));
        var (bucket, age, notDue) = OwedAge.Classify(null, created, Today);
        Assert.False(notDue);
        Assert.Equal(45, age);
        Assert.Equal(OwedAge.Days31To60, bucket);
    }

    [Theory]
    [InlineData(0, OwedAge.Days1To30)]
    [InlineData(30, OwedAge.Days1To30)]
    [InlineData(31, OwedAge.Days31To60)]
    [InlineData(60, OwedAge.Days31To60)]
    [InlineData(61, OwedAge.Days61To90)]
    [InlineData(90, OwedAge.Days61To90)]
    [InlineData(91, OwedAge.Over90)]
    public void BucketBoundaries(int ageDays, string expected) =>
        Assert.Equal(expected, OwedAge.BucketFor(ageDays));

    [Fact]
    public void Display_UsesPlanCopyWithEnDash()
    {
        Assert.Equal("Not due yet", OwedAge.Display(OwedAge.NotDueYet));
        Assert.Equal("1–30 days", OwedAge.Display(OwedAge.Days1To30));
        Assert.Equal("Over 90 days", OwedAge.Display(OwedAge.Over90));
    }

    [Theory]
    [InlineData(OwedAge.NotDueYet, true)]
    [InlineData("1-30", true)]
    [InlineData("bogus", false)]
    [InlineData(null, false)]
    public void IsValid_OnlyKnownKeys(string? key, bool expected) =>
        Assert.Equal(expected, OwedAge.IsValid(key));
}
