using NeedleBase.Application.Common;
using NeedleBase.Application.Owed;

namespace NeedleBase.Application.Tests;

/// <summary>Web-owes OW3: reminder draft text, email subject/body, channels and the "Reminded" label.</summary>
public class OwedReminderTests
{
    private static readonly DateOnly Due = new(2026, 12, 18);

    [Fact]
    public void SingleOrder_NamesOrderDueDateAndTotal()
    {
        var text = OwedReminder.Text("Efua Mensah", "Ama Stitches", 450m, 1,
            [new OwedReminder.Order("ABCD1234", Due)]);
        Assert.Equal(
            "Hello Efua, this is Ama Stitches. A friendly reminder that GH₵ 450.00 is still to be paid for order #ABCD1234, due 18 Dec 2026. You can pay by cash or MoMo when you come in. Thank you.",
            text);
    }

    [Fact]
    public void SingleOrder_WithoutDueDate_OmitsDueClause()
    {
        var text = OwedReminder.Text("Efua Mensah", "Ama Stitches", 450m, 1,
            [new OwedReminder.Order("ABCD1234", null)]);
        Assert.Contains("for order #ABCD1234. You can pay", text);
        Assert.DoesNotContain("due", text);
    }

    [Fact]
    public void SeveralOrders_NamesCountAndRefs_WithEllipsisWhenCapped()
    {
        var text = OwedReminder.Text("Kofi Asante", "Ama Stitches", 900m, 3,
            [new OwedReminder.Order("AAAA1111", null), new OwedReminder.Order("BBBB2222", Due)]);
        Assert.Contains("GH₵ 900.00 is still to be paid for 3 orders (#AAAA1111, #BBBB2222…)", text);
    }

    [Fact]
    public void SeveralOrders_AllRefsKnown_NoEllipsis()
    {
        var text = OwedReminder.Text("Kofi Asante", "Ama Stitches", 900m, 2,
            [new OwedReminder.Order("AAAA1111", null), new OwedReminder.Order("BBBB2222", null)]);
        Assert.Contains("for 2 orders (#AAAA1111, #BBBB2222).", text);
    }

    [Fact]
    public void NoName_GreetsPlainly_AndBlankShopFallsBack()
    {
        var text = OwedReminder.Text(" ", " ", 100m, 1, [new OwedReminder.Order("ABCD1234", null)]);
        Assert.StartsWith("Hello, this is your tailor.", text);
    }

    [Fact]
    public void EmailSubject_SingleAndSeveral()
    {
        Assert.Equal("Ama Stitches: payment reminder for order #ABCD1234",
            OwedReminder.EmailSubject("Ama Stitches", 1, "ABCD1234"));
        Assert.Equal("Ama Stitches: payment reminder for 3 orders",
            OwedReminder.EmailSubject("Ama Stitches", 3, "ABCD1234"));
    }

    [Fact]
    public void EmailBody_AddsAlreadyPaidLine_AndUrlEscapes()
    {
        var body = OwedReminder.EmailBody("Pay GH₵ 10 & thanks?");
        Assert.Equal("Pay GH₵ 10 & thanks? If you have already paid, please ignore this message.", body);
        var url = OwedReminder.EmailUrl("efua@example.test", "Ama: payment reminder", body);
        Assert.StartsWith("mailto:efua@example.test?subject=Ama%3A%20payment%20reminder&body=", url);
        Assert.DoesNotContain("& thanks", url);
        Assert.Equal("Subject: Hi\n\nBody", OwedReminder.CopyText("Hi", "Body"));
    }

    [Theory]
    [InlineData("whatsapp", OwedReminder.WhatsAppChannel)]
    [InlineData(" EMAIL ", OwedReminder.EmailChannel)]
    [InlineData("sms", null)]
    [InlineData(null, null)]
    public void NormalizeChannel_OnlyWhatsAppAndEmail(string? channel, string? expected) =>
        Assert.Equal(expected, OwedReminder.NormalizeChannel(channel));

    [Fact]
    public void RemindedLabel_AccraDays()
    {
        var today = new DateOnly(2026, 12, 2);
        Assert.Equal("Not reminded yet", OwedReminder.RemindedLabel(null, today));
        Assert.Equal("Reminded today", OwedReminder.RemindedLabel(BusinessTime.StartOfDayUtc(today), today));
        Assert.Equal("Reminded 1 day ago", OwedReminder.RemindedLabel(BusinessTime.StartOfDayUtc(today.AddDays(-1)), today));
        Assert.Equal("Reminded 5 days ago", OwedReminder.RemindedLabel(BusinessTime.StartOfDayUtc(today.AddDays(-5)), today));
    }
}
