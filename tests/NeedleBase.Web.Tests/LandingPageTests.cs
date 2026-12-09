using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace NeedleBase.Web.Tests;

/// <summary>Public marketing landing, robots and sitemap (SEO + auth gate).</summary>
public class LandingPageTests : IClassFixture<LandingPageTests.Factory>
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

    public LandingPageTests(Factory factory)
    {
        _anon = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://needlebase.example/")
        });
    }

    [Fact]
    public async Task Anonymous_home_is_the_landing_with_seo_tags()
    {
        using var response = await _anon.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        // Hero
        Assert.Contains("lp-hero__brand", html);
        Assert.Contains(">NeedleBase</span>", html);
        Assert.Contains("Tailoring shop software for Ghana and West Africa", html);
        Assert.Contains("Keep customers, measurements, orders and payments on your phone", html);
        Assert.Contains("even when there's no data.", html);
        Assert.Contains("NeedleBase is tailoring shop software for Ghana and West Africa", html);
        Assert.DoesNotContain("no sign-up form", html);
        Assert.DoesNotContain("No more flipping through old books.", html);
        Assert.DoesNotContain("data-lp-rotate", html);
        Assert.Contains("Have staff? Paid plans on WhatsApp", html);
        Assert.Contains("Android · Made in Ghana · No card needed", html);
        Assert.DoesNotContain("Free · Android · No card needed", html);
        Assert.Contains("data-lp-hero-item", html);
        Assert.Contains("lp-hero__thread", html);
        Assert.Contains("lp-hero__thread-path", html);
        Assert.Contains("lp-hero__thread-needle", html);
        Assert.Contains("lp-hero__ambient", html);

        using var cssResponse = await _anon.GetAsync("/css/landing.css");
        Assert.Equal(HttpStatusCode.OK, cssResponse.StatusCode);
        var css = await cssResponse.Content.ReadAsStringAsync();
        Assert.Contains("lp-hero-brand-in", css);
        Assert.Contains("@media (prefers-reduced-motion: reduce)", css);
        // Invalid value — browsers never match it, so hero motion would never run.
        Assert.DoesNotContain("@media (prefers-reduced-motion: no)", css);
        // Scroll reveal: below-fold blocks stay opacity 0 until .is-in.
        Assert.Contains("html.lp-reveal-ready [data-lp-reveal]", css);
        Assert.Contains("opacity: 0;", css);
        Assert.Contains("lp-glance__inner\" data-lp-reveal", html);
        Assert.Contains("See the NeedleBase app", html);
        Assert.Contains("Sample of the app's home screen", html);
        Assert.Contains("data-lp-sticky-download", html);
        Assert.Contains("href=\"#lp-drawer\"", html);
        Assert.Contains("lp-drawer__close", html);
        Assert.Contains("data-lp-drawer-outside", html);

        // LCP hero: one picture, art-directed sources, not lazy
        var lcpHeroStart = html.IndexOf("lp-hero", StringComparison.Ordinal);
        var glanceStart = html.IndexOf("lp-glance", StringComparison.Ordinal);
        Assert.True(lcpHeroStart >= 0 && glanceStart > lcpHeroStart);
        var lcpHeroHtml = html.Substring(lcpHeroStart, glanceStart - lcpHeroStart);
        Assert.Contains("fetchpriority=\"high\"", lcpHeroHtml);
        Assert.Contains("contact-kumasi", lcpHeroHtml);
        Assert.Contains("hero-takoradi", lcpHeroHtml);
        Assert.Contains("media=\"(max-width: 899px)\"", lcpHeroHtml);
        Assert.Contains("media=\"(min-width: 900px)\"", lcpHeroHtml);
        Assert.DoesNotContain("loading=\"lazy\"", lcpHeroHtml);
        Assert.DoesNotContain("lp-hero__media--desk", lcpHeroHtml);
        Assert.DoesNotContain("lp-hero__device", lcpHeroHtml);
        Assert.Contains("aria-label=\"Menu\"", html);
        Assert.Contains("Download the free app", html);
        Assert.Contains("Have staff? Get a paid plan on WhatsApp", html);
        Assert.Contains("Start free on Android.", html);

        // Nav IA
        Assert.Contains("href=\"#features\"", html);
        Assert.Contains(">Features<", html);
        Assert.Contains(">Get started<", html);
        Assert.DoesNotContain(">How it works<", html);

        // Removed sections
        Assert.DoesNotContain("id=\"benefits\"", html);
        Assert.DoesNotContain("data-lp-deck", html);
        Assert.DoesNotContain("lp-promises", html);
        Assert.DoesNotContain("Works with no data", html);
        Assert.DoesNotContain("id=\"demo\"", html);
        Assert.DoesNotContain("See an order", html);
        Assert.DoesNotContain("The headaches of a busy fashion workshop", html);

        // Problems + features
        Assert.Contains("Why fashion workshops switch from notebooks", html);
        Assert.Contains("id=\"features\"", html);
        Assert.Contains("What NeedleBase does in your workshop", html);
        Assert.Contains("Know every order's stage", html);
        Assert.Contains("Measurements stay with the customer", html);
        Assert.Contains("Clear money on each job", html);
        Assert.Contains("Works when data drops", html);
        Assert.Contains("Saved on this phone — no internet just now", html);
        Assert.DoesNotContain("Generated photograph", html);
        Assert.Equal(4, Regex.Matches(html, "<article class=\"lp-feature").Count);

        // How
        Assert.Contains("Get started with NeedleBase", html);
        Assert.Contains("Download the free Android app", html);
        Assert.Contains("Add customers and orders", html);
        Assert.Contains("Upgrade when you need staff", html);
        Assert.Contains("Sample computer screen · paid plans", html);

        Assert.Contains("Who is NeedleBase for?", html);
        Assert.Contains("Common questions about NeedleBase", html);
        Assert.Contains("Tailoring shop software for Ghana", html);
        Assert.Contains("<html lang=\"en-GH\">", html);
        Assert.Contains("Tailoring shop software for Ghana &amp; West Africa", html);
        Assert.Contains("<title>", html);
        Assert.Contains("rel=\"canonical\" href=\"https://needlebase.example/\"", html);
        Assert.Contains("property=\"og:title\"", html);
        Assert.Contains("name=\"twitter:card\" content=\"summary_large_image\"", html);
        Assert.True(html.Contains("application/ld+json", StringComparison.Ordinal) || html.Contains("application/ld&#x2B;json", StringComparison.Ordinal), "JSON-LD script type missing");
        Assert.Contains("SoftwareApplication", html);
        Assert.Contains("WebSite", html);
        Assert.Contains("MobileApplication", html);
        Assert.Contains("FAQPage", html);
        Assert.Contains("ContactPoint", html);
        Assert.Contains("/images/og-needlebase.png", html);
        Assert.Contains("/images/needlebase-logo-nav", html);
        Assert.Contains("/images/needlebase-logo-clear", html);
        Assert.Contains("lp-brand", html);
        Assert.DoesNotContain("needlebase-mark-on-dark", html);
        Assert.Contains("Account/Register", html);
        Assert.Contains("href=\"/download\"", html);
        Assert.Contains("A seamstress sewing in a roadside fashion workshop in Takoradi, Ghana.", html);
        Assert.Contains("A tailor in Kumasi, Ghana, sewing on a machine with ankara fabric at hand.", html);
        Assert.Contains("A craftsman weaving kente cloth on a traditional loom in Accra, Ghana.", html);
        Assert.Contains("viewport-fit=cover", html);
        Assert.DoesNotContain("nb-sidebar", html);
        Assert.DoesNotContain("sewing shops", html);

        // Sales CTAs: WhatsApp + email
        Assert.Contains("wa.me/233500785153", html);
        Assert.Contains("mailto:helmutessien@gmail.com", html);
        Assert.Contains("id=\"pricing\"", html);
        Assert.Contains("GH₵", html);
        Assert.Contains("Starter", html);
        Assert.Contains("Workshop", html);
        Assert.Contains("Production", html);
        Assert.DoesNotContain("\"@type\": \"Offer\"", html); // no placeholder prices in JSON-LD
        Assert.DoesNotContain("\"@@type\": \"Offer\"", html);

        // Single primary hero CTA
        Assert.Contains("Download the free app", html);
        Assert.Contains("or chat with us on WhatsApp", html);
        Assert.Contains("data-lp-hero-cta", html);
        var heroStart = html.IndexOf("id=\"top\"", StringComparison.Ordinal);
        var heroEnd = html.IndexOf("id=\"problems\"", heroStart >= 0 ? heroStart : 0, StringComparison.Ordinal);
        Assert.True(heroStart >= 0 && heroEnd > heroStart, "hero bounds");
        var hero = html[heroStart..heroEnd];
        Assert.Contains("Download the free app", hero);
        Assert.Contains("Have staff? Get a paid plan on WhatsApp", hero);
        Assert.Contains("lp-hero__brand", hero);
        Assert.Contains("Tailoring shop software for Ghana and West Africa", hero);
        Assert.DoesNotContain("Get NeedleBase on WhatsApp", hero);
        Assert.DoesNotContain("Already have a key?", hero);
        Assert.DoesNotContain("licence key", hero);
        Assert.DoesNotContain("Account/Register", hero);
        Assert.Single(Regex.Matches(hero, "lp-btn--primary"));

        // Footer
        var footerStart = html.LastIndexOf("<footer", StringComparison.Ordinal);
        var footerEnd = html.IndexOf("</footer>", footerStart >= 0 ? footerStart : 0, StringComparison.Ordinal);
        Assert.True(footerStart >= 0 && footerEnd > footerStart, "footer missing");
        var footer = html[footerStart..(footerEnd + "</footer>".Length)];
        Assert.Contains("NeedleBase by HelmutCode Solutions", footer);
        Assert.Contains("Made in Ghana", footer);
        Assert.Contains("Pricing", footer);
        Assert.Contains("Contact", footer);
        Assert.Contains("Features", footer);
        Assert.Contains("Get started", footer);
        Assert.Contains("WhatsApp", footer);
        Assert.Contains("mailto:helmutessien@gmail.com", footer);
        Assert.Contains("Help", footer);
        Assert.Contains("Send us feedback", footer);
        Assert.Contains("href=\"/Terms\"", footer);
        Assert.Contains("href=\"/Privacy\"", footer);
        Assert.Contains("href=\"/account/delete\"", footer);
        Assert.Contains("Delete account", footer);
        Assert.DoesNotContain("lp-brand", footer);
        Assert.DoesNotContain("<img", footer);

        Assert.DoesNotContain("SQLite", html);
        Assert.DoesNotContain("offline-first", html);
        Assert.DoesNotContain("free trial", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Most shops choose this", html);
        Assert.Contains("Recommended for busy workshops", html);
        Assert.Contains("lp-bill-label", html);
        Assert.Contains(">Billing<", html);
        Assert.Contains("lp-pain__icon", html);
        Assert.DoesNotContain("id=\"proof\"", html);
        Assert.Contains("subject=", html);
        Assert.Contains("Choose Starter", html);
        Assert.Contains("Choose Workshop", html);
        Assert.Contains("Choose Production", html);
        Assert.Contains("Prices exclude VAT", html);
        Assert.Contains("To start a paid plan, message us on WhatsApp or email and we will send a licence key", html);
        Assert.Contains("We never take a cut of your payments.", html);
        Assert.Contains("NeedleBase plans in Ghana cedis", html);
        Assert.Contains("GH₵0", html);
        Assert.Contains("GH₵50", html);
        Assert.Contains("GH₵150", html);
        Assert.Contains("GH₵300", html);
        Assert.Contains("GH₵140", html);
        Assert.Contains("GH₵430", html);
        Assert.Contains("GH₵850", html);
        Assert.Contains("GH₵500", html);
        Assert.Contains("GH₵1,500", html);
        Assert.Contains("GH₵3,000", html);
        Assert.Contains("You plus 2 staff", html);
        Assert.Contains("You plus 8 staff", html);
        Assert.Contains("You plus 20 staff", html);
        Assert.Contains("Save a copy of your records", html);
        Assert.Contains("Not included", html);
        Assert.Contains("One phone only", html);
        Assert.Contains("No staff and no computer", html);
        Assert.Contains("Records stay on that phone unless you save a copy", html);
        Assert.Contains("If you move to a paid plan, your records come with you.", html);
        Assert.Contains("A monthly summary email", html);
        Assert.Contains("Staff job and due emails", html);
        Assert.Contains("A weekly summary with balances owed", html);
        Assert.Contains("PDF payment receipts", html);
        Assert.Contains("Monthly reports with profit after costs", html);
        Assert.DoesNotContain("Monthly reports of money in and owed", html);
        Assert.Contains("Coming soon: photos", html);
        Assert.DoesNotContain("Coming soon: photos, reports", html);
        Assert.Contains("Coming soon: more photo storage", html);
        Assert.DoesNotContain("(coming soon)", html);
        Assert.Contains("12 months for the price of 10", html);
        Assert.Contains("Every 3 months", html);
        Assert.DoesNotContain("Quarterly", html);
        Assert.DoesNotContain(">Download the app<", html);
        Assert.DoesNotContain("Download app<", html);
        Assert.DoesNotContain("On one phone", html);
        Assert.Contains("−2 months", html);
        Assert.Contains("Save two months", html);
        Assert.Contains("How do I get started?", html);
        Assert.Contains("Download the free Android app and use it straight away", html);
        Assert.Contains("What can't I do on Free?", html);
        Assert.Contains("deleting one doesn't give the space back", html);
        Assert.Contains("NeedleBase doesn't keep a copy", html);
        Assert.Contains("You don't need one for Free.", html);
        Assert.Contains("Staff can only join on a paid plan.", html);
        Assert.DoesNotContain("after your shop is registered", html);
        Assert.Contains("Your records are kept safe online", html);
        Assert.Contains("Works on all your shop&#x27;s phones and computers", html);
        Assert.Contains("lp-bill-quarter", html);
        Assert.DoesNotContain("149", html);
        Assert.DoesNotContain("349", html);
        Assert.DoesNotContain("649", html);
        Assert.Contains("Made in Ghana by HelmutCode Solutions.", html);
        Assert.Contains("Photos and sample orders are for illustration.", html);
        Assert.Contains("Start NeedleBase on your phone today", html);
        Assert.DoesNotContain("Get NeedleBase on WhatsApp", html);
        Assert.DoesNotContain("Sample prices", html);
        Assert.DoesNotContain("Message us for a licence key", html);
        Assert.DoesNotContain("MoMo", html);
        Assert.Contains("Message us on WhatsApp", html);
        // FAQ intro: text links only — no primary Download button competing with Contact.
        var faqStart = html.IndexOf("id=\"faq\"", StringComparison.Ordinal);
        var contactStart = html.IndexOf("id=\"contact\"", faqStart >= 0 ? faqStart : 0, StringComparison.Ordinal);
        Assert.True(faqStart >= 0 && contactStart > faqStart, "faq/contact bounds");
        var faq = html[faqStart..contactStart];
        Assert.DoesNotContain("lp-btn--primary", faq);
        Assert.Contains("Message us on WhatsApp", faq);
        Assert.Contains("Download the free app", faq);
        // Contact uses Kumasi photo at all sizes — not the kente band.
        var contactEnd = html.IndexOf("lp-illustrate", contactStart, StringComparison.Ordinal);
        Assert.True(contactEnd > contactStart, "contact end");
        var contact = html[contactStart..contactEnd];
        Assert.Contains("contact-kumasi", contact);
        Assert.DoesNotContain("band-kente", contact);
        Assert.Contains("or chat with us on WhatsApp", contact);
        Assert.Contains("lp-cta__alt", contact);
        Assert.DoesNotContain("lp-btn--ghost", contact);
    }

    [Fact]
    public async Task Robots_and_sitemap_are_public()
    {
        using var robots = await _anon.GetAsync("/robots.txt");
        Assert.Equal(HttpStatusCode.OK, robots.StatusCode);
        var body = await robots.Content.ReadAsStringAsync();
        Assert.Contains("Disallow: /Dashboard", body);
        Assert.Contains("Disallow: /api", body);
        Assert.Contains("Sitemap: https://needlebase.example/sitemap.xml", body);

        using var map = await _anon.GetAsync("/sitemap.xml");
        Assert.Equal(HttpStatusCode.OK, map.StatusCode);
        var xml = await map.Content.ReadAsStringAsync();
        Assert.Contains("<loc>https://needlebase.example/</loc>", xml);
        Assert.Contains("<loc>https://needlebase.example/Account/Register</loc>", xml);
        Assert.Contains("<loc>https://needlebase.example/account/delete</loc>", xml);
        Assert.Contains("<loc>https://needlebase.example/download</loc>", xml);
        Assert.DoesNotContain("/Dashboard", xml);
        Assert.DoesNotContain("/Orders", xml);
    }
}
