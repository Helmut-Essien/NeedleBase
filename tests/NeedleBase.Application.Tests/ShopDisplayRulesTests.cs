using NeedleBase.Application.Production;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Tests;

public class ShopDisplayRulesTests
{
    [Fact]
    public void Hash_is_stable_and_url_path_escapes_token()
    {
        var a = ShopDisplayRules.HashToken("abc");
        var b = ShopDisplayRules.HashToken("abc");
        Assert.Equal(a, b);
        Assert.Equal(DisplayToken.TokenHashMax, a.Length);
        Assert.StartsWith("/Production/Display?token=", ShopDisplayRules.UrlPath("a+b"), StringComparison.Ordinal);
        Assert.Contains("a%2Bb", ShopDisplayRules.UrlPath("a+b"), StringComparison.Ordinal);
    }

    [Fact]
    public void New_token_is_64_hex_chars()
    {
        var t = ShopDisplayRules.NewPlaintextToken();
        Assert.Equal(64, t.Length);
        Assert.Matches("^[0-9a-f]+$", t);
    }

    [Fact]
    public void Can_manage_is_owner_or_manager_only()
    {
        Assert.True(ShopDisplayRules.CanManage(BusinessRole.Owner));
        Assert.True(ShopDisplayRules.CanManage(BusinessRole.Manager));
        Assert.False(ShopDisplayRules.CanManage(BusinessRole.Tailor));
        Assert.False(ShopDisplayRules.CanManage(null));
    }

    [Fact]
    public void Normalize_name_defaults_and_truncates()
    {
        Assert.Equal(DisplayToken.DefaultName, ShopDisplayRules.NormalizeName("  "));
        Assert.Equal("Front desk", ShopDisplayRules.NormalizeName(" Front desk "));
        Assert.Equal(40, ShopDisplayRules.NormalizeName(new string('x', 50)).Length);
    }
}
