using System.ComponentModel.DataAnnotations;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Licensing;

namespace NeedleBase.Application.Tests;

public class FreeUpgradeCopyTests
{
    [Theory]
    [InlineData("Ama Mensah", "Ama", "Mensah")]
    [InlineData("  Ama   Serwaa  Mensah ", "Ama", "Serwaa Mensah")]
    [InlineData("Kwabena", "Kwabena", "")]
    [InlineData("   ", "", "")]
    [InlineData(null, "", "")]
    public void Your_name_splits_into_first_name_and_surname(string? full, string first, string surname) =>
        Assert.Equal((first, surname), PersonName.Split(full));

    [Fact]
    public void Register_request_accepts_a_single_name()
    {
        var request = new RegisterBusinessRequest("ama@example.com", "Secret123!", "Kwabena", string.Empty, "Ama Tailoring", null, "KEY");
        var results = new List<ValidationResult>();
        Assert.True(Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true),
            string.Join("; ", results.Select(r => r.ErrorMessage)));

        request.FirstName = string.Empty;
        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true));
    }

    [Theory]
    [InlineData(7, 15, false)]
    [InlineData(8, 0, true)]
    [InlineData(0, 16, true)]
    [InlineData(10, 3, true)]
    public void Home_nudge_starts_at_80_percent_of_either_Free_limit(int customers, int orders, bool expected) =>
        Assert.Equal(expected, FreePlanLimits.NearLimitNudge(customers, orders) is not null);

    [Fact]
    public void Home_nudge_wording_is_plain_and_points_to_going_online()
    {
        var near = FreePlanLimits.NearLimitNudge(8, 3)!;
        Assert.Contains("8/10 customers", near);
        Assert.Contains("go online with a licence key", near);
        Assert.DoesNotContain("orders", near);

        var both = FreePlanLimits.NearLimitNudge(10, 17)!;
        Assert.Contains("10/10 customers and 17/20 orders", both);
        Assert.Contains("keep adding", both);
    }

    [Fact]
    public void Free_limit_refusals_say_delete_does_not_free_a_slot_and_point_to_going_online()
    {
        foreach (var message in new[]
                 {
                     FreePlanLimits.CustomerLimitReachedMessage, FreePlanLimits.OrderLimitReachedMessage,
                     FreePlanLimits.CustomerLimitMessage(10), FreePlanLimits.OrderLimitMessage(20)
                 })
        {
            Assert.Contains("not free a slot", message);
            Assert.Contains("go online with a licence key", message);
            Assert.DoesNotContain("register a shop", message);
        }

        Assert.Contains("See plans", FreePlanLimits.CustomerLimitReachedMessage);
        Assert.Contains("10 customers ever", FreePlanLimits.CustomerLimitReachedMessage);
        Assert.Contains("20 orders ever", FreePlanLimits.OrderLimitReachedMessage);
    }

    [Fact]
    public void Key_messages_do_not_assume_an_email_was_sent()
    {
        foreach (var code in new[] { LicenseErrors.KeyRequired, LicenseErrors.KeyInvalid })
        {
            var message = LicenseErrors.MessageFor(code)!;
            Assert.DoesNotContain("email we sent", message);
            Assert.DoesNotContain("welcome email", message);
            Assert.Contains("licence key", message);
        }
    }
}
