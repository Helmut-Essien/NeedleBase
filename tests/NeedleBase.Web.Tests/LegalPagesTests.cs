using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace NeedleBase.Web.Tests;

/// <summary>Public Privacy Policy and Terms pages, plus sign-in and register entry points.</summary>
public class LegalPagesTests : IClassFixture<LegalPagesTests.Factory>
{
    public sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Api:BaseUrl", "https://needlebase.example/");
            builder.UseSetting("FrontendBaseUrl", "https://needlebase.example/");
            builder.UseSetting("Api:InProcess", "false");
            builder.ConfigureLogging(l => l.ClearProviders());
        }
    }

    private readonly HttpClient _anon;

    public LegalPagesTests(Factory factory)
    {
        _anon = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://needlebase.example/")
        });
    }

    // Correction email wording (applied 1 Dec 2026): the same text in docs, web and phone copies.
    private const string CorrectionOptIn = "(order status updates, payment receipts, and a correction email if the workshop voids a payment the customer already had a receipt for)";
    private const string CorrectionUse = "(or a correction email when a payment that had a receipt email is voided)";
    private const string CorrectionShare = "order-status, payment-receipt and payment-correction messages";
    private const string CorrectionTerms = "order-status, payment-receipt and payment-correction emails";

    [Fact]
    public async Task Privacy_page_matches_the_grounded_policy()
    {
        using var response = await _anon.GetAsync("/Privacy");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        AssertPublishedLegalCommon(html, lastUpdated: "1 December 2026");
        Assert.Contains("<h1>NeedleBase Privacy Policy</h1>", html);
        Assert.Equal(1, CountIgnoreCase(html, "<h1"));
        Assert.Contains("do <strong>not</strong> include a way to take or upload a customer photo", html);
        Assert.Contains("optional email address", html);
        Assert.Contains("Customer email opt-in", html);
        Assert.Contains("PDF attachment", html);
        Assert.Contains("NeedleBaseAuth", html);
        Assert.Contains("NeedleBase.AntiForgery", html);
        Assert.Contains("do not sell personal data", html);
        Assert.Contains("needlebase.runasp.net/Privacy", html);
        Assert.Contains("If you delete your account in the app or on the website", html);
        Assert.Contains("href=\"/account/delete\"", html);
        Assert.Contains("tailors, seamstresses, dressmakers and fashion workshop owners", html);
        Assert.DoesNotContain("sewing shops", html);
        Assert.Contains("<strong>Expense records:</strong> money the shop paid out", html);
        Assert.Contains("Only the Owner and Managers can see expense records.", html);
        Assert.Contains("(including customer, measurement, order, payment and expense records, WhatsApp settings and staff sign-in accounts)", html);
        Assert.Contains("(including customer, order, payment and expense records) for <strong>one year</strong>", html);
        Assert.Contains("keep customer, measurement, order, payment and expense records", html);
        Assert.Contains(CorrectionOptIn, html);
        Assert.Contains(CorrectionUse, html);
        Assert.Contains(CorrectionShare, html);
        Assert.Contains("A note may name a member of staff (for example \"Kofi's pay\"), so keep notes to what the shop needs", html);
    }

    [Fact]
    public void Legal_copies_in_docs_and_the_phone_app_carry_the_expense_wording()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "NeedleBase.sln")))
        {
            root = Path.GetDirectoryName(root);
        }

        Assert.NotNull(root);
        string Read(string relative) => File.ReadAllText(Path.Combine(root!, relative));
        const string businessData = "sewing orders, payment records and expense records.";
        Assert.Contains(businessData, Read("docs/legal/terms-and-conditions.md"));
        Assert.Contains(businessData, Read("src/NeedleBase.Mobile/Views/TermsPage.xaml"));
        Assert.Contains("**Expense records:**", Read("docs/legal/privacy-policy.md"));
        Assert.Contains("Expense records: money the shop paid out", Read("src/NeedleBase.Mobile/Views/PrivacyPage.xaml"));
        const string deletion = "including customer, measurement, order, payment and expense records, WhatsApp settings and staff sign-in accounts";
        Assert.Contains(deletion, Read("docs/legal/privacy-policy.md"));
        Assert.Contains(deletion, Read("src/NeedleBase.Mobile/Views/PrivacyPage.xaml"));
        const string oneYear = "including customer, order, payment and expense records";
        Assert.Contains(oneYear, Read("docs/legal/privacy-policy.md"));
        Assert.Contains(oneYear, Read("src/NeedleBase.Mobile/Views/PrivacyPage.xaml"));
        const string purpose = "keep customer, measurement, order, payment and expense records";
        Assert.Contains(purpose, Read("docs/legal/privacy-policy.md"));
        Assert.Contains(purpose, Read("src/NeedleBase.Mobile/Views/PrivacyPage.xaml"));
        foreach (var file in new[] { "docs/legal/privacy-policy.md", "src/NeedleBase.Mobile/Views/PrivacyPage.xaml" })
        {
            Assert.Contains(CorrectionOptIn, Read(file));
            Assert.Contains(CorrectionUse, Read(file));
            Assert.Contains(CorrectionShare, Read(file));
        }

        Assert.Contains(CorrectionTerms, Read("docs/legal/terms-and-conditions.md"));
        Assert.Contains(CorrectionTerms, Read("src/NeedleBase.Mobile/Views/TermsPage.xaml"));
        foreach (var file in new[] { "docs/legal/terms-and-conditions.md", "docs/legal/privacy-policy.md" })
        {
            Assert.Contains("**Last updated:** 1 December 2026", Read(file));
        }

        foreach (var file in new[] { "src/NeedleBase.Mobile/Views/TermsPage.xaml", "src/NeedleBase.Mobile/Views/PrivacyPage.xaml" })
        {
            Assert.Contains("Last updated: 1 December 2026", Read(file));
        }
    }

    [Fact]
    public async Task Terms_page_matches_the_published_terms()
    {
        using var response = await _anon.GetAsync("/Terms");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        AssertPublishedLegalCommon(html, lastUpdated: "1 December 2026");
        Assert.Contains("<h1>NeedleBase Terms and Conditions</h1>", html);
        Assert.Equal(1, CountIgnoreCase(html, "<h1"));
        Assert.Contains("no in-app billing", html);
        Assert.Contains("published plan prices", html);
        Assert.Contains("excluding VAT", html);
        Assert.Contains("licence key", html);
        Assert.Contains("before the new price applies", html);
        Assert.Contains("Free plan", html);
        Assert.Contains("Save a copy", html);
        Assert.Contains("view and export its Business Data", html);
        Assert.Contains("sewing orders, payment records and expense records.", html);
        Assert.Contains("complimentary key or a different fee", html);
        Assert.Contains("Customer email updates are separate from WhatsApp", html);
        Assert.Contains("PDF attachment", html);
        Assert.Contains(CorrectionTerms, html);
        Assert.DoesNotContain("sample plan prices", html);
        Assert.DoesNotContain("as agreed in writing when the key is issued", html);
        Assert.Contains("licence fees you paid us in the 12 months", html);
        Assert.Contains("laws of the Republic of Ghana", html);
        Assert.Contains("More → Delete account", html);
        Assert.Contains("href=\"/account/delete\"", html);
        Assert.DoesNotContain("without a subscription charge", html);
        Assert.DoesNotContain("19 October 2026", html);
        Assert.DoesNotContain("sewing shops", html);
    }

    [Fact]
    public async Task Delete_account_page_is_public_and_explains_the_paths()
    {
        using var response = await _anon.GetAsync("/account/delete");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<h1", html);
        Assert.Equal(1, CountIgnoreCase(html, "<h1"));
        Assert.Contains("Delete your NeedleBase account", html);
        Assert.Contains("If you cannot sign in", html);
        Assert.Contains("helmutessien@gmail.com", html);
        Assert.Contains("mailto:helmutessien@gmail.com", html);
        Assert.Contains("wa.me/233500785153", html);
        Assert.Contains("+233 50 078 5153", html);
        Assert.Contains("More → Delete account", html);
        Assert.Contains("30 days", html);
        Assert.Contains("href=\"/Privacy\"", html);
        Assert.DoesNotContain("Delete my account", html); // form only when signed in
        Assert.DoesNotContain("sewing shops", html);
    }

    [Fact]
    public async Task Login_and_register_link_to_privacy_and_terms()
    {
        using var login = await _anon.GetAsync("/Account/Login");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginHtml = await login.Content.ReadAsStringAsync();
        Assert.Contains("href=\"/Privacy\"", loginHtml);
        Assert.Contains("href=\"/Terms\"", loginHtml);
        Assert.Contains("href=\"/account/delete\"", loginHtml);
        Assert.Contains("Privacy Policy", loginHtml);
        Assert.Contains("Delete account", loginHtml);
        Assert.Contains("Terms and Conditions", loginHtml);
        Assert.Contains("nb-auth-legal", loginHtml);

        using var register = await _anon.GetAsync("/Account/Register");
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        var registerHtml = await register.Content.ReadAsStringAsync();
        Assert.Contains("href=\"/Privacy\"", registerHtml);
        Assert.Contains("href=\"/Terms\"", registerHtml);
        Assert.Contains("href=\"/account/delete\"", registerHtml);
        Assert.Contains("Privacy Policy", registerHtml);
        Assert.Contains("Delete account", registerHtml);
        Assert.Contains("Terms and Conditions", registerHtml);
        Assert.Contains("I agree to the", registerHtml);
        Assert.Contains("name=\"Input.AcceptTerms\"", registerHtml);
        Assert.DoesNotContain("data-val-range", registerHtml);
        // No key yet: point to the landing page's plans section; never assume an email was sent.
        Assert.Contains("href=\"/#pricing\"", registerHtml);
        Assert.Contains("have a licence key yet?", registerHtml);
        Assert.DoesNotContain("email we sent", registerHtml);

        using var landing = await _anon.GetAsync("/");
        Assert.Contains("id=\"pricing\"", await landing.Content.ReadAsStringAsync());
    }

    private static void AssertPublishedLegalCommon(string html, string lastUpdated)
    {
        Assert.DoesNotContain("[TO CONFIRM", html);
        Assert.DoesNotContain("Draft for review", html);
        Assert.DoesNotContain("not legal advice", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("to be inserted", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("HelmutCode Solutions", html);
        Assert.Contains("YN13 Flask Street, Ghana", html);
        Assert.Contains("Effective date:</strong> 1 January 2027", html);
        Assert.Contains($"Last updated:</strong> {lastUpdated}", html);
        Assert.Contains("helmutessien@gmail.com", html);
        Assert.Contains("mailto:helmutessien@gmail.com", html);
        Assert.Contains("wa.me/233500785153", html);
        Assert.Contains("+233 50 078 5153", html);
        Assert.Contains("Act 843", html);
        Assert.Contains("MonsterASP.NET", html);
        Assert.Contains("Europe", html);
        Assert.Contains("transferred outside Ghana", html);
        Assert.Contains("one year", html);
        Assert.Contains("730 days", html);
        Assert.Contains("30 days", html);
        Assert.Contains("HelmutCode Solutions is not registered with the Data Protection Commission", html);
        Assert.Contains("Gmail SMTP", html);
        Assert.Contains("Resend", html);
        Assert.Contains("Meta", html);
        Assert.Contains("not encrypted", html);
    }

    private static int CountIgnoreCase(string html, string token)
    {
        var count = 0;
        var start = 0;
        while (true)
        {
            var i = html.IndexOf(token, start, StringComparison.OrdinalIgnoreCase);
            if (i < 0)
            {
                return count;
            }

            count++;
            start = i + token.Length;
        }
    }
}
