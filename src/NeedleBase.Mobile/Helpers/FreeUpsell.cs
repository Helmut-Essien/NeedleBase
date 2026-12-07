namespace NeedleBase.Mobile.Helpers;

/// <summary>
/// Free → paid: one place for the "See plans" link (landing page pricing section) and the locked-feature copy,
/// so the Go online screen, its key errors, More and Home all say the same thing.
/// </summary>
public static class FreeUpsell
{
    public const string SeePlansText = "Don't have a licence key yet? See plans";
    public const string SeePlansDescription = "See plans on the NeedleBase website. Opens your browser";
    public const string LockedSubtitle = "Comes with the Workshop and Production plans";

    /// <summary>The landing page's pricing section id (NeedleBase.Web Pages/Index.cshtml: <c>section id="pricing"</c>).</summary>
    public const string PlansAnchor = "pricing";

    public static string LockedMessage(string feature) =>
        $"{feature} come with the Workshop and Production plans. Buy a plan to get a licence key, then go online here. Everything on this phone comes with you.";

    /// <summary>
    /// <c>{site}/#pricing</c>, or null when no real website address is set (a Release build left on the .invalid
    /// placeholder hides See plans rather than opening a dead link).
    /// </summary>
    public static string? PlansUrl(string? siteBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(siteBaseUrl) ||
            !Uri.TryCreate(siteBaseUrl.Trim(), UriKind.Absolute, out var site) ||
            (site.Scheme != Uri.UriSchemeHttps && site.Scheme != Uri.UriSchemeHttp) ||
            site.Host.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var root = new UriBuilder(site) { Query = string.Empty, Fragment = string.Empty };
        if (!root.Path.EndsWith('/'))
        {
            root.Path += "/";
        }

        return root.Uri.GetLeftPart(UriPartial.Path) + "#" + PlansAnchor;
    }

    /// <summary>Opens a URL in the phone's browser; replaceable in tests.</summary>
    public static Func<Uri, Task<bool>> OpenInBrowser { get; set; } = async uri =>
    {
        try
        {
            return await Browser.Default.OpenAsync(uri, BrowserLaunchMode.External);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"See plans: couldn't open browser: {ex.Message}");
            return false;
        }
    };

    /// <summary>Yes/no prompt (replaceable in tests).</summary>
    public static Func<string, string, Task<bool>> Confirm { get; set; } = (title, message) =>
        Shell.Current is null ? Task.FromResult(false) : Shell.Current.DisplayAlertAsync(title, message, "Go online", "Not now");

    public static Func<string, Task> Navigate { get; set; } = route =>
        Shell.Current is null ? Task.CompletedTask : Shell.Current.GoToAsync(route);

    /// <summary>
    /// A Free limit refused the save: the inline message stays, and this offers Go online straight away
    /// (the Go online screen has See plans). True when the user chose Go online.
    /// </summary>
    public static async Task<bool> OfferGoOnlineAfterLimitAsync(NeedleBase.Application.Common.RecordError? error, string? message)
    {
        if (error is not (NeedleBase.Application.Common.RecordError.FreeCustomerLimit or NeedleBase.Application.Common.RecordError.FreeOrderLimit))
        {
            return false;
        }

        var title = error == NeedleBase.Application.Common.RecordError.FreeCustomerLimit
            ? "Free customer limit reached"
            : "Free order limit reached";
        if (!await Confirm(title, message ?? string.Empty))
        {
            return false;
        }

        await Navigate(nameof(Views.FreeUpgradePage));
        return true;
    }

    /// <summary>
    /// Free and already at the cap: the refusal to show as soon as Add customer or New order opens,
    /// so the tailor isn't left filling in a form that can't be saved. Null when they can still add.
    /// </summary>
    public static async Task<(NeedleBase.Application.Common.RecordError Error, string Message)?> LimitAlreadyReachedAsync(
        Services.IAuthService auth,
        NeedleBase.Mobile.Data.Services.IFreeModeLocalService? freeMode,
        bool customers)
    {
        if (freeMode is null || !await auth.IsFreeModeAsync())
        {
            return null;
        }

        var businessId = await auth.GetBusinessIdAsync();
        if (string.IsNullOrWhiteSpace(businessId))
        {
            return null;
        }

        int usedCustomers, usedOrders;
        try
        {
            (usedCustomers, usedOrders) = await freeMode.GetUsageAsync(businessId);
        }
        catch (Exception)
        {
            // Save still enforces the cap; never block the form on a read failure.
            return null;
        }

        if (customers && usedCustomers >= NeedleBase.Application.Licensing.FreePlanLimits.MaxCustomersEver)
        {
            return (NeedleBase.Application.Common.RecordError.FreeCustomerLimit, NeedleBase.Application.Licensing.FreePlanLimits.CustomerLimitReachedMessage);
        }

        if (!customers && usedOrders >= NeedleBase.Application.Licensing.FreePlanLimits.MaxOrdersEver)
        {
            return (NeedleBase.Application.Common.RecordError.FreeOrderLimit, NeedleBase.Application.Licensing.FreePlanLimits.OrderLimitReachedMessage);
        }

        return null;
    }

    /// <summary>Open the plans section; false when there is no address or the browser didn't open.</summary>
    public static async Task<bool> OpenPlansAsync(string? siteBaseUrl)
    {
        var url = PlansUrl(siteBaseUrl);
        return url is not null && await OpenInBrowser(new Uri(url));
    }
}
