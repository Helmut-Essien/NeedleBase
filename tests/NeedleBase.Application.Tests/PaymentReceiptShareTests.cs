using System.Text;
using NeedleBase.Application.Receipts;
using NeedleBase.Domain.Enums;
using NeedleBase.TestSupport;

namespace NeedleBase.Application.Tests;

public class PaymentReceiptShareTests
{
    private static readonly IReadOnlyList<PaymentReceiptLine> TwoGarments =
    [
        PaymentReceiptLine.From(GarmentTemplate.SlitAndKaba, 1, 450m),
        PaymentReceiptLine.From(GarmentTemplate.Dress, 1, 350m)
    ];

    private static PaymentReceiptShareModel Sample(bool pending = true, bool voided = false, IReadOnlyList<PaymentReceiptLine>? garments = null) => new(
        BusinessName: "Ama Stitches",
        BusinessPhone: "+233200000000",
        CustomerName: "Kwame Mensah",
        OrderDisplayRef: "ABCD1234",
        DateText: "26 Nov 2026",
        AmountText: "GH₵ 300.00",
        MethodText: "Mobile Money",
        IsVoided: voided,
        OrderTotalText: "GH₵ 800.00",
        PaidSoFarText: "GH₵ 300.00",
        BalanceLine: "Balance: GH₵ 500.00",
        IsPending: pending,
        Garments: garments ?? TwoGarments);

    [Fact]
    public void ToShareText_Matches_Receipt_Fields_With_Garments_And_Omits_Note()
    {
        var text = PaymentReceiptShare.ToShareText(Sample());
        Assert.StartsWith("Ama Stitches\n+233 20 000 0000\nPayment receipt", text);
        Assert.Contains("Customer: Kwame Mensah", text);
        Assert.Contains("Order #ABCD1234", text);
        Assert.Contains("Amount: GH₵ 300.00", text);
        Assert.Contains("Method: Mobile Money", text);
        Assert.Contains("Garments:\n1× Slit & kaba — GH₵ 450.00\n1× Dress — GH₵ 350.00\n", text);
        Assert.Contains("Balance: GH₵ 500.00", text);
        Assert.DoesNotContain("Note", text);
    }

    [Fact]
    public void ToShareText_Stays_Short_For_WhatsApp_With_Many_Garments()
    {
        var many = Enumerable.Range(1, 9).Select(i => PaymentReceiptLine.From(GarmentTemplate.Shirt, i, 100m)).ToList();
        var text = PaymentReceiptShare.ToShareText(Sample(garments: many));
        Assert.Equal(PaymentReceiptShare.TextGarmentLimit, text.Split('\n').Count(l => l.Contains("× Shirt", StringComparison.Ordinal)));
        Assert.Contains("+ 4 more garments", text);
        Assert.Contains("+ 1 more garment", PaymentReceiptShare.ToShareText(Sample(garments: many.Take(6).ToList())));
    }

    [Fact]
    public void ToShareText_Without_Garments_Has_No_Garment_Heading()
    {
        var text = PaymentReceiptShare.ToShareText(Sample(garments: []));
        Assert.DoesNotContain("Garments:", text);
    }

    [Fact]
    public void ToPdf_Embeds_A_Font_And_Prints_The_Cedi_Sign_And_Garment_Lines()
    {
        var pdf = PaymentReceiptShare.ToPdf(Sample());
        var raw = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", raw);
        Assert.Contains("%%EOF", raw);
        Assert.Contains("/FontFile2", raw);
        Assert.Contains("/Subtype /CIDFontType2", raw);
        Assert.Contains("/ToUnicode", raw);
        Assert.Contains("/MediaBox [0 0 419.53 595.28]", raw); // A5
        Assert.True(pdf.Length < 80_000, $"receipt PDF is {pdf.Length} bytes");

        var text = PdfText.Extract(pdf);
        Assert.Contains("Ama Stitches\n", text);
        Assert.Contains("+233 20 000 0000\n", text);
        Assert.Contains("Payment receipt\n", text);
        Assert.Contains("Kwame Mensah\n", text);
        Assert.Contains("#ABCD1234\n", text);
        Assert.Contains("26 Nov 2026\n", text);
        Assert.Contains("Mobile Money\n", text);
        Assert.Contains("AMOUNT PAID\nGH₵ 300.00\n", text);
        Assert.Contains("Slit & kaba\n1\nGH₵ 450.00\nGH₵ 450.00\n", text);
        Assert.Contains("Dress\n1\nGH₵ 350.00\nGH₵ 350.00\n", text);
        Assert.Contains("Order total\nGH₵ 800.00\n", text);
        Assert.Contains("Paid so far\nGH₵ 300.00\n", text);
        Assert.Contains("Balance\nGH₵ 500.00\n", text);
        Assert.Contains("HelmutCode Solutions", text);
        Assert.Contains("https://helmutcode.com", text);
        Assert.DoesNotContain("Receipt made with NeedleBase", text);
        Assert.DoesNotContain("GHS", text);
        Assert.DoesNotContain("VOIDED", text);
        Assert.DoesNotContain("Page 1 of", text);
        Assert.Equal(1, PdfText.PageCount(pdf));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pending_Payment_Never_Shows_Sync_State_To_The_Customer(bool voided)
    {
        var model = Sample(pending: true, voided: voided);
        var outputs = new[] { PaymentReceiptShare.ToShareText(model), PdfText.Extract(PaymentReceiptShare.ToPdf(model)) };
        foreach (var text in outputs)
        {
            Assert.DoesNotContain("synced", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("on this device", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sync", text, StringComparison.OrdinalIgnoreCase);
        }

        // Same receipt whether or not it has reached the server yet.
        var synced = model with { IsPending = false };
        Assert.Equal(PaymentReceiptShare.ToShareText(synced), outputs[0]);
        Assert.Equal(PdfText.Extract(PaymentReceiptShare.ToPdf(synced)), outputs[1]);
    }

    [Fact]
    public void ToPdf_Voided_Is_Marked_Clearly()
    {
        var text = PdfText.Extract(PaymentReceiptShare.ToPdf(Sample(pending: false, voided: true)));
        Assert.Contains("VOIDED\n", text);
        Assert.Contains(PaymentReceiptShare.VoidedLine, text);
        Assert.Contains("AMOUNT (VOIDED)\nGH₵ 300.00\n", text);
        Assert.DoesNotContain("AMOUNT PAID", text);
        Assert.DoesNotContain("not yet synced", text);
    }

    [Fact]
    public void ToPdf_Cancelled_Order_Is_Marked()
    {
        var m = Sample(pending: false) with
        {
            IsOrderCancelled = true,
            BalanceLine = PaymentReceiptShare.BalanceLine(800m, 300m, orderCancelled: true)
        };
        var text = PdfText.Extract(PaymentReceiptShare.ToPdf(m));
        Assert.Contains("ORDER CANCELLED\n", text);
        Assert.Contains("Order cancelled · GH₵ 300.00 recorded", text);
        Assert.Contains(PaymentReceiptShare.CancelledLine, PaymentReceiptShare.ToShareText(m));
    }

    [Fact]
    public void ToPdf_Paid_In_Full_Shows_It()
    {
        var m = Sample(pending: false) with { PaidSoFarText = "GH₵ 800.00", BalanceLine = PaymentReceiptShare.BalanceLine(800m, 800m) };
        Assert.Contains("Balance\nPaid in full\n", PdfText.Extract(PaymentReceiptShare.ToPdf(m)));
    }

    [Fact]
    public void ToPdf_Many_Garments_Flow_Onto_More_Pages_With_Page_Numbers()
    {
        var many = Enumerable.Range(1, 45).Select(i => PaymentReceiptLine.From(GarmentTemplate.Kaftan, 1, 10m + i)).ToList();
        var pdf = PaymentReceiptShare.ToPdf(Sample(pending: false, garments: many));
        var pages = PdfText.PageCount(pdf);
        Assert.True(pages >= 2, $"pages: {pages}");
        var text = PdfText.Extract(pdf);
        Assert.Equal(45, text.Split('\n').Count(l => l == "Kaftan"));
        Assert.Contains($"Page 1 of {pages}\n", text);
        Assert.Contains($"Page {pages} of {pages}\n", text);
        Assert.Contains("Payment receipt · Order #ABCD1234 (continued)", text);
        Assert.Contains("GH₵ 55.00", text); // the last line made it
        Assert.Contains("Balance\nGH₵ 500.00\n", text);
    }

    [Fact]
    public void ToPdf_Keeps_Ghanaian_Letters_Shortens_Long_Names_And_Replaces_Unknown_Characters()
    {
        var m = Sample() with
        {
            CustomerName = "Ɛfua Ɔwusu (Senior) 王",
            BusinessName = "Adwoa Couture & Kaba House of Fine Kente, Lace and Bridal Wear for Every Occasion"
        };
        var text = PdfText.Extract(PaymentReceiptShare.ToPdf(m));
        Assert.Contains("Ɛfua Ɔwusu (Senior) ?\n", text);
        Assert.Contains("Adwoa Couture & Kaba House of", text);
        Assert.Contains("…\n", text);
        var longGarment = Sample(garments:
        [
            new PaymentReceiptLine(
                "Kente and lace bridal kaba with a matching slit for the engagement weekend",
                1, "GH₵ 450.00", "GH₵ 450.00"),
        ]);
        var garmentText = PdfText.Extract(PaymentReceiptShare.ToPdf(longGarment));
        Assert.Contains("engagement", garmentText);
        Assert.Contains("weekend", garmentText);
    }

    [Fact]
    public void ToShareText_Voided_Line()
    {
        var text = PaymentReceiptShare.ToShareText(Sample(pending: false, voided: true));
        Assert.Contains("This payment was voided.", text);
        Assert.DoesNotContain("not yet synced", text);
    }

    [Theory]
    [InlineData(800, 300, false, "Balance: GH₵ 500.00")]
    [InlineData(800, 800, false, "Paid in full")]
    [InlineData(800, 850, false, "GH₵ 50.00 overpaid")]
    [InlineData(800, 300, true, "Order cancelled · GH₵ 300.00 recorded")]
    [InlineData(800, 0, true, "Order cancelled")]
    public void BalanceLine_Is_One_Wording_Everywhere(decimal total, decimal paid, bool cancelled, string expected) =>
        Assert.Equal(expected, PaymentReceiptShare.BalanceLine(total, paid, cancelled));

    [Theory]
    [InlineData("0245550123", false, true, "+233 24 555 0123")]
    [InlineData("0245550123", false, null, "+233 24 555 0123")] // paid shop, plan not pulled yet: every paid plan includes it
    [InlineData("0245550123", false, false, null)]               // plan setting off
    [InlineData("0245550123", true, null, null)]                 // Free: no shop phone on receipts
    [InlineData("  ", false, true, null)]
    public void PhoneForReceipt_Follows_The_Plan_Setting(string phone, bool isFree, bool? allowed, string? expected) =>
        Assert.Equal(expected, PaymentReceiptShare.PhoneForReceipt(phone, isFree, allowed));

    [Fact]
    public void Garment_Line_Uses_Plain_Names_And_Line_Totals()
    {
        var line = PaymentReceiptLine.From(GarmentTemplate.Shirt, 3, 120m);
        Assert.Equal("Shirt", line.Garment);
        Assert.Equal("GH₵ 120.00", line.UnitPriceText);
        Assert.Equal("GH₵ 360.00", line.LineTotalText);
        Assert.Equal("3× Shirt — GH₵ 360.00", line.ShortText);
    }
}
