using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Orders;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Tests;

public class BulkOrderCopyTests
{
    [Fact]
    public void StatusConfirm_NamesTheCount_AndTheUsualStatus()
    {
        Assert.Equal(
            "Change 12 orders to Ready to collect? Customers who opted in will get the usual message.",
            BulkOrderCopy.StatusConfirm(12, OrderStatus.Ready));
        Assert.Equal(
            "Change 1 order to Sewing? Customers who opted in will get the usual message.",
            BulkOrderCopy.StatusConfirm(1, OrderStatus.Sewing));
    }

    [Fact]
    public void AssignConfirm_NamesThePerson_OrClearing()
    {
        Assert.Equal("Assign 3 orders to Kofi Boateng?", BulkOrderCopy.AssignConfirm(3, "Kofi Boateng"));
        Assert.Equal("Clear the assignee on 2 orders?", BulkOrderCopy.AssignConfirm(2, null));
        Assert.Equal("Assign 1 order to Ama?", BulkOrderCopy.AssignConfirm(1, " Ama "));
    }

    [Fact]
    public void Result_JoinsUpdatedSkippedAndFailed()
    {
        var result = BulkOrdersResult.From(
        [
            new BulkOrderItemResult("a", BulkItemOutcome.Updated, null),
            new BulkOrderItemResult("b", BulkItemOutcome.Updated, null),
            new BulkOrderItemResult("c", BulkItemOutcome.Skipped, BulkItemReason.AlreadyCollected),
            new BulkOrderItemResult("d", BulkItemOutcome.Skipped, BulkItemReason.AlreadyCollected),
            new BulkOrderItemResult("e", BulkItemOutcome.Failed, BulkItemReason.NotFound)
        ]);

        Assert.Equal(2, result.Updated);
        Assert.Equal(2, result.Skipped);
        Assert.Equal(1, result.Failed);
        Assert.Equal("2 orders updated. 2 skipped: already collected. 1 failed: not found.", BulkOrderCopy.Result(result));
    }

    [Fact]
    public void Normalize_DropsBlanksAndDuplicates_AndCapsAt100()
    {
        var one = BulkOrderRules.Normalize([" a ", "a", "", "b"]);
        Assert.Null(one.Error);
        Assert.Equal(["a", "b"], one.Ids);

        Assert.Equal(BulkOrderError.Empty, BulkOrderRules.Normalize([" ", null!]).Error);

        var tooMany = Enumerable.Range(0, 101).Select(i => "id" + i);
        Assert.Equal(BulkOrderError.TooMany, BulkOrderRules.Normalize(tooMany).Error);
    }
}
