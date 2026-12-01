using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Email;
using NeedleBase.Application.Receipts;
using NeedleBase.Application.WhatsApp;
using NeedleBase.Domain.Enums;
using NeedleBase.TestSupport;

namespace NeedleBase.Application.Tests;

public class CustomerEmailTemplateTests
{
    private static readonly IReadOnlyList<PaymentReceiptLine> Garments =
    [
        PaymentReceiptLine.From(GarmentTemplate.SlitAndKaba, 1, 450m),
        PaymentReceiptLine.From(GarmentTemplate.Dress, 1, 350m)
    ];

    [Fact]
    public void CustomerOrderStatus_Greets_By_First_Name_And_Is_Signed_By_The_Shop()
    {
        var msg = EmailTemplates.CustomerOrderStatus(
            "efua@example.com", "Efua Mensah", "Ama Stitches", "+233200000000", "ABCD1234", "Ready to collect", null);
        Assert.Equal("customer_order_status", msg.Kind);
        Assert.StartsWith("Hello Efua,\n", msg.TextBody);
        Assert.Contains("Ready to collect", msg.TextBody);
        Assert.Contains("call or WhatsApp us on +233 20 000 0000", msg.TextBody);
        Assert.Contains("Thank you,\nAma Stitches\n\n--\nSent with NeedleBase", msg.TextBody);
        Assert.DoesNotContain("Mensah", msg.TextBody);
        Assert.Contains("<p>Hello Efua,</p>", msg.HtmlBody);
        Assert.Contains("Thank you,<br/>Ama Stitches", msg.HtmlBody);
        Assert.DoesNotContain("<p>NeedleBase</p>", msg.HtmlBody);
        Assert.Contains("ABCD1234", msg.Subject);
        Assert.DoesNotContain("<script", msg.HtmlBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CustomerPaymentReceipt_First_Name_Shop_SignOff_Garments_And_Pdf()
    {
        var msg = EmailTemplates.CustomerPaymentReceipt(
            "efua@example.com", "Efua Mensah", "Ama Stitches", "+233200000000", "ABCD1234",
            "26 Nov 2026", "GH₵ 300.00", "Mobile Money", "GH₵ 800.00", "GH₵ 300.00", "Balance: GH₵ 500.00", Garments);
        Assert.Equal("customer_payment_receipt", msg.Kind);
        Assert.StartsWith("Hello Efua,\n", msg.TextBody);
        Assert.Contains("Payment receipt", msg.TextBody);
        Assert.Contains("Amount: GH₵ 300.00", msg.TextBody);
        Assert.Contains("Garments:\n1× Slit & kaba — GH₵ 450.00\n1× Dress — GH₵ 350.00\n", msg.TextBody);
        Assert.Contains("Balance: GH₵ 500.00", msg.TextBody);
        Assert.Contains("A PDF copy is attached.", msg.TextBody);
        Assert.EndsWith("Thank you,\nAma Stitches\n\n--\nSent with NeedleBase", msg.TextBody);
        Assert.Contains("Slit &amp; kaba", msg.HtmlBody);
        Assert.Contains("Thank you,<br/>Ama Stitches", msg.HtmlBody);

        var pdf = Assert.Single(msg.Attachments!);
        Assert.Equal("receipt-ABCD1234.pdf", pdf.FileName);
        Assert.Equal("application/pdf", pdf.ContentType);
        var text = PdfText.Extract(pdf.Content);
        Assert.Contains("Efua Mensah\n", text); // the PDF keeps the full name
        Assert.Contains("GH₵ 300.00", text);
        Assert.Contains("Slit & kaba\n", text);
        Assert.Contains("+233 20 000 0000\n", text);
        Assert.DoesNotContain("VOIDED", text);
        NoSyncWording(msg.TextBody + msg.HtmlBody + text);
    }

    private static void NoSyncWording(string customerFacing)
    {
        Assert.DoesNotContain("on this device", customerFacing, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("synced", customerFacing, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CustomerPaymentReceipt_Without_Shop_Phone_Leaves_It_Off_The_Pdf()
    {
        var msg = EmailTemplates.CustomerPaymentReceipt(
            "efua@example.com", "Efua Mensah", "Ama Stitches", null, "ABCD1234",
            "26 Nov 2026", "GH₵ 300.00", "Cash", "GH₵ 800.00", "GH₵ 300.00", "Balance: GH₵ 500.00");
        Assert.DoesNotContain("+233", PdfText.Extract(msg.Attachments![0].Content));
        Assert.DoesNotContain("Garments:", msg.TextBody);
    }

    [Fact]
    public void CustomerPaymentReceipt_Cancelled_Order_Marks_The_Pdf_Like_The_Phone_Share()
    {
        var balance = PaymentReceiptShare.BalanceLine(800m, 300m, orderCancelled: true);
        var msg = EmailTemplates.CustomerPaymentReceipt(
            "efua@example.com", "Efua Mensah", "Ama Stitches", "+233200000000", "ABCD1234",
            "26 Nov 2026", "GH₵ 300.00", "Cash", "GH₵ 800.00", "GH₵ 300.00", balance, Garments,
            orderCancelled: true);
        Assert.Contains(balance, msg.TextBody);
        var text = PdfText.Extract(Assert.Single(msg.Attachments!).Content);
        Assert.Contains("ORDER CANCELLED\n", text);
        Assert.Contains("Order cancelled · GH₵ 300.00 recorded", text);
    }

    [Fact]
    public void CustomerPaymentReceipt_Without_Pdf_Entitlement_Omits_Attachment_And_Copy()
    {
        var msg = EmailTemplates.CustomerPaymentReceipt(
            "efua@example.com", "Efua Mensah", "Ama Stitches", "+233200000000", "ABCD1234",
            "26 Nov 2026", "GH₵ 300.00", "Cash", "GH₵ 800.00", "GH₵ 300.00", "Balance: GH₵ 500.00",
            Garments, attachPdf: false);
        Assert.Null(msg.Attachments);
        Assert.DoesNotContain("PDF", msg.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PDF", msg.HtmlBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Payment receipt", msg.TextBody);
    }

    [Fact]
    public void CustomerPaymentVoided_Without_Pdf_Entitlement_Omits_Attachment_And_Copy()
    {
        var msg = EmailTemplates.CustomerPaymentVoided(
            "efua@example.com", "Efua Mensah", "Ama Stitches", "+233200000000", "ABCD1234",
            "26 Nov 2026", "GH₵ 300.00", "Cash", "GH₵ 800.00", "GH₵ 0.00", "Balance: GH₵ 800.00",
            Garments, attachPdf: false);
        Assert.Null(msg.Attachments);
        Assert.DoesNotContain("PDF", msg.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("has been voided", msg.TextBody);
    }

    [Fact]
    public void CustomerPaymentVoided_Explains_The_Correction_With_New_Balance_And_Voided_Pdf()
    {
        var msg = EmailTemplates.CustomerPaymentVoided(
            "efua@example.com", "Efua Mensah", "Ama Stitches", "+233200000000", "ABCD1234",
            "26 Nov 2026", "GH₵ 300.00", "Mobile Money", "GH₵ 800.00", "GH₵ 0.00", "Balance: GH₵ 800.00", Garments);
        Assert.Equal("customer_payment_voided", msg.Kind);
        Assert.Equal("Ama Stitches: payment voided on order #ABCD1234", msg.Subject);
        Assert.StartsWith("Hello Efua,\n\nThis is a correction to a receipt we sent you.", msg.TextBody);
        Assert.Contains("The payment of GH₵ 300.00 (Mobile Money) recorded on 26 Nov 2026 for order #ABCD1234 has been voided.", msg.TextBody);
        Assert.Contains("please ignore the earlier receipt for it", msg.TextBody);
        Assert.Contains("Paid so far: GH₵ 0.00\nBalance: GH₵ 800.00", msg.TextBody);
        Assert.Contains("call or WhatsApp us on +233 20 000 0000", msg.TextBody);
        Assert.EndsWith("Thank you,\nAma Stitches\n\n--\nSent with NeedleBase", msg.TextBody);

        var pdf = Assert.Single(msg.Attachments!);
        Assert.Equal("receipt-ABCD1234-voided.pdf", pdf.FileName);
        var text = PdfText.Extract(pdf.Content);
        Assert.Contains("VOIDED\n", text);
        Assert.Contains("Balance\nGH₵ 800.00\n", text);
        NoSyncWording(msg.TextBody + msg.HtmlBody + text);
    }

    [Theory]
    [InlineData("Akosua Boateng", "Hello Akosua")]
    [InlineData("  Kofi  ", "Hello Kofi")]
    [InlineData("", "Hello")]
    [InlineData(null, "Hello")]
    public void Greeting_Uses_The_Same_First_Name_As_WhatsApp(string? name, string expected)
    {
        Assert.Equal(expected, EmailTemplates.CustomerGreeting(name));
        Assert.StartsWith(expected + ",", WhatsAppLinks.Message(OrderStatus.Ready, name, "Ama Stitches", "ABCD1234"));
        Assert.Equal(expected == "Hello" ? null : expected[6..], PersonName.FirstName(name));
    }
}
