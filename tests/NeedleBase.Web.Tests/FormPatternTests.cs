using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Application.Licensing;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>WC1 form pattern: hidden client ids, ProblemDetails → field errors, the read-only write gate.</summary>
public class FormPatternTests
{
    [Fact]
    public void Client_ids_are_minted_usable_and_kept_on_repost()
    {
        var id = ClientIds.New();
        Assert.False(string.IsNullOrWhiteSpace(id));
        Assert.True(ClientIds.IsUsable(id));
        Assert.NotEqual(id, ClientIds.New());

        // A posted id survives a validation re-render unchanged (double submit replays, never duplicates).
        Assert.Equal(id, ClientIds.KeepOrNew("  " + id + "  "));
        Assert.True(ClientIds.IsUsable(ClientIds.KeepOrNew(null)));
        Assert.True(ClientIds.IsUsable(ClientIds.KeepOrNew("   ")));
        Assert.True(ClientIds.IsUsable(ClientIds.KeepOrNew(new string('x', 500))));
    }

    [Fact]
    public void Read_only_shop_blocks_writes_with_role_copy()
    {
        var readOnly = new SubscriptionStatusDto { IsReadOnly = true };

        Assert.Equal(LicenseErrors.ReadOnlyOwnerMessage, WriteAccess.BlockedMessage(readOnly, User("Owner")));
        Assert.Equal(LicenseErrors.ReadOnlyMessage, WriteAccess.BlockedMessage(readOnly, User("Manager")));
        Assert.Equal(LicenseErrors.ReadOnlyMessage, WriteAccess.BlockedMessage(readOnly, User("Tailor")));
        Assert.False(WriteAccess.CanWrite(readOnly));

        // Writable, and unknown status (Api unreachable): forms show; the Api still decides.
        Assert.Null(WriteAccess.BlockedMessage(SubscriptionStatusDto.Unlocked, User("Owner")));
        Assert.Null(WriteAccess.BlockedMessage(null, User("Owner")));
        Assert.True(WriteAccess.CanWrite(null));
    }

    [Fact]
    public void Field_errors_match_by_name_case_and_last_segment()
    {
        var problem = ApiProblem.Parse(400, """
            {"status":400,"title":"One or more validation errors occurred.","errors":{
              "Amount":["Enter the amount."],
              "Lines[0].UnitPrice":["Price is missing."],
              "":["The request body could not be read."]}}
            """);

        Assert.Equal("Enter the amount.", problem.FieldError("amount"));
        Assert.Equal("Enter the amount.", problem.FieldError("Amount"));
        Assert.Equal("Price is missing.", problem.FieldError("UnitPrice"));
        Assert.Null(problem.FieldError("Notes"));
        Assert.Null(problem.FieldError(""));
    }

    [Fact]
    public void Field_errors_copy_into_model_state_for_validation_tags()
    {
        var problem = ApiProblem.Parse(400, """
            {"status":400,"errors":{"Amount":["Enter the amount.","Amount looks too big."],"Name":["Enter the name."]}}
            """);
        var modelState = new ModelStateDictionary();

        problem.AddToModelState(modelState);

        Assert.False(modelState.IsValid);
        Assert.Equal(2, modelState["Amount"]!.Errors.Count);
        Assert.Equal("Enter the amount.", modelState["Amount"]!.Errors[0].ErrorMessage);
        Assert.Equal("Enter the name.", modelState["Name"]!.Errors[0].ErrorMessage);
    }

    private static ClaimsPrincipal User(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"));
}
