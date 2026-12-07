using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Owed;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Tests;

public class OwedRulesTests
{
    [Theory]
    [InlineData(BusinessRole.Owner, true)]
    [InlineData(BusinessRole.Manager, true)]
    [InlineData(BusinessRole.Tailor, false)]
    [InlineData(null, false)]
    public void CanView_OwnerAndManagerOnly(string? role, bool expected) =>
        Assert.Equal(expected, OwedRules.CanView(role));

    [Fact]
    public void Balance_IsTotalMinusPaid()
    {
        Assert.Equal(200m, OwedRules.Balance(500m, 300m));
        Assert.Equal(-50m, OwedRules.Balance(100m, 150m));
        Assert.Equal(0m, OwedRules.Balance(100m, 100m));
    }

    [Theory]
    [InlineData(OrderStatus.New, OwedRules.StatusAny, true)]
    [InlineData(OrderStatus.Sewing, OwedRules.StatusActive, true)]
    [InlineData(OrderStatus.Collected, OwedRules.StatusActive, false)]
    [InlineData(OrderStatus.Ready, OwedRules.StatusReady, true)]
    [InlineData(OrderStatus.New, OwedRules.StatusReady, false)]
    [InlineData(OrderStatus.Collected, OwedRules.StatusCollected, true)]
    [InlineData(OrderStatus.Ready, OwedRules.StatusCollected, false)]
    public void OrderMatchesStatus(string status, string filter, bool expected) =>
        Assert.Equal(expected, OwedRules.OrderMatchesStatus(status, filter));

    [Theory]
    [InlineData(null, OwedRules.SortOldest)]
    [InlineData(" ", OwedRules.SortOldest)]
    [InlineData("biggest", OwedRules.SortBiggest)]
    [InlineData("NAME", OwedRules.SortName)]
    public void NormalizeSort(string? sort, string expected) =>
        Assert.Equal(expected, OwedRules.NormalizeSort(sort));

    [Theory]
    [InlineData(null, true)]
    [InlineData("oldest", true)]
    [InlineData("nope", false)]
    public void IsValidSort(string? sort, bool expected) =>
        Assert.Equal(expected, OwedRules.IsValidSort(sort));

    [Theory]
    [InlineData(null, OwedRules.StatusAny)]
    [InlineData("collected", OwedRules.StatusCollected)]
    [InlineData("ACTIVE", OwedRules.StatusActive)]
    public void NormalizeStatusFilter(string? status, string expected) =>
        Assert.Equal(expected, OwedRules.NormalizeStatusFilter(status));

    [Fact]
    public void MoneyErrorCodes_AreStable()
    {
        Assert.Equal("MONEY_FORBIDDEN", RecordErrorMessages.Code(RecordError.MoneyForbidden));
        Assert.Equal("MONEY_FILTER_INVALID", RecordErrorMessages.Code(RecordError.MoneyFilterInvalid));
        Assert.Equal(OwedRules.ForbiddenMessage, RecordErrorMessages.For(RecordError.MoneyForbidden));
    }
}
