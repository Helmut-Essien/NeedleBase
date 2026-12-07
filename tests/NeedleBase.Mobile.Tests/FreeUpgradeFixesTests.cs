using NeedleBase.Application.Common;
using Microsoft.Extensions.Options;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Enums;
using NeedleBase.Mobile.Configuration;
using NeedleBase.Mobile.Data.Services;
using NeedleBase.Mobile.Helpers;
using NeedleBase.Mobile.Services;
using NeedleBase.Mobile.ViewModels;

namespace NeedleBase.Mobile.Tests;

/// <summary>Free → paid walkthrough fixes (30 Nov 2026): See plans, shorter form, one-shot submit, toasts, Home.</summary>
public class FreeUpgradeFixesTests
{
    private static IOptions<ApiSettings> Site(string url) => Options.Create(new ApiSettings { SiteBaseUrl = url });

    [Theory]
    [InlineData("http://localhost:5272/", "http://localhost:5272/#pricing")]
    [InlineData("https://helmutcode.com", "https://helmutcode.com/#pricing")]
    [InlineData("https://example.com/app/?x=1", "https://example.com/app/#pricing")]
    public void See_plans_opens_the_landing_page_pricing_section(string site, string expected) =>
        Assert.Equal(expected, FreeUpsell.PlansUrl(site));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://needlebase-placeholder.invalid/")]
    [InlineData("not a url")]
    [InlineData("ftp://example.com/")]
    public void See_plans_is_hidden_without_a_real_website(string? site) =>
        Assert.Null(FreeUpsell.PlansUrl(site));

    [Fact]
    public void Release_placeholder_hides_See_plans_on_Go_online()
    {
        var vm = new FreeUpgradeViewModel(new Auth(), new Nav(), Site("https://" + ApiEndpoint.SitePlaceholderHost + "/"));
        Assert.False(vm.CanSeePlans);
        Assert.True(new FreeUpgradeViewModel(new Auth(), new Nav(), Site("http://localhost:5272/")).CanSeePlans);
        Assert.Equal("Don't have a licence key yet? See plans", vm.SeePlansText);
    }

    [Fact]
    public void Go_online_copy_mentions_measurements_and_never_assumes_an_email_was_sent()
    {
        Assert.Contains("measurements", FreeUpgradeViewModel.IntroText);
        Assert.DoesNotContain("email we sent", LicenseErrors.MessageFor(LicenseErrors.KeyRequired)!);
        Assert.DoesNotContain("email we sent", LicenseErrors.MessageFor(LicenseErrors.KeyInvalid)!);
        Assert.DoesNotContain("welcome email", LicenseErrors.MessageFor(LicenseErrors.KeyRequired)!);
    }

    [Fact]
    public async Task One_name_field_is_split_and_no_confirm_password_is_needed()
    {
        var auth = new Auth { Result = User() };
        var nav = new Nav();
        var vm = Filled(auth, nav);
        vm.YourName = "  Ama   Serwaa Mensah ";

        await vm.UpgradeCommand.ExecuteAsync(null);

        Assert.Null(vm.ErrorMessage);
        var sent = Assert.Single(auth.Requests);
        Assert.Equal("Ama", sent.FirstName);
        Assert.Equal("Serwaa Mensah", sent.Surname);
        Assert.Equal(1, nav.WentOnline);
        Assert.Equal(0, nav.Main);
        Assert.True(vm.IsCompleted);
        Assert.Equal(string.Empty, vm.Password);   // secrets cleared once online
        Assert.Null(vm.LicenseKey);
    }

    [Fact]
    public async Task A_single_name_is_fine()
    {
        var auth = new Auth { Result = User() };
        var vm = Filled(auth, new Nav());
        vm.YourName = "Kwabena";
        await vm.UpgradeCommand.ExecuteAsync(null);
        var sent = Assert.Single(auth.Requests);
        Assert.Equal(("Kwabena", string.Empty), (sent.FirstName, sent.Surname));
    }

    [Fact]
    public async Task Second_tap_after_going_online_does_nothing()
    {
        var auth = new Auth { Result = User() };
        var nav = new Nav();
        var vm = Filled(auth, nav);
        await vm.UpgradeCommand.ExecuteAsync(null);

        // Form refilled (e.g. stale page) and tapped again: no second register.
        vm.Password = "Secret123!";
        vm.LicenseKey = "KEY-1";
        await vm.UpgradeCommand.ExecuteAsync(null);

        Assert.Single(auth.Requests);
        Assert.Equal(1, nav.WentOnline);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public async Task Key_not_recognised_offers_See_plans_under_the_error()
    {
        var auth = new Auth { Error = LicenseErrors.MessageFor(LicenseErrors.KeyInvalid) };
        var vm = Filled(auth, new Nav());
        await vm.UpgradeCommand.ExecuteAsync(null);
        Assert.True(vm.IsKeyError);
        Assert.False(vm.IsCompleted);

        vm.ErrorMessage = "Couldn't go online. Check your connection and try again.";
        Assert.False(vm.IsKeyError);
    }

    [Fact]
    public async Task Missing_key_is_asked_for_first_with_plain_copy()
    {
        var vm = Filled(new Auth(), new Nav());
        vm.LicenseKey = " ";
        await vm.UpgradeCommand.ExecuteAsync(null);
        Assert.Equal(LicenseErrors.MessageFor(LicenseErrors.KeyRequired), vm.ErrorMessage);
        Assert.True(vm.IsKeyError);
    }

    [Fact]
    public async Task See_plans_opens_the_browser_at_the_pricing_section()
    {
        var opened = new List<Uri>();
        var original = FreeUpsell.OpenInBrowser;
        FreeUpsell.OpenInBrowser = uri => { opened.Add(uri); return Task.FromResult(true); };
        try
        {
            var vm = new FreeUpgradeViewModel(new Auth(), new Nav(), Site("http://localhost:5272/"));
            await vm.SeePlansCommand.ExecuteAsync(null);
            Assert.Equal("http://localhost:5272/#pricing", Assert.Single(opened).ToString());
        }
        finally
        {
            FreeUpsell.OpenInBrowser = original;
        }
    }

    [Theory]
    [InlineData(true, true, SaveFeedback.FreeToast)]
    [InlineData(true, false, SaveFeedback.FreeToast)]
    [InlineData(false, true, SaveFeedback.SyncingToast)]
    [InlineData(false, false, SaveFeedback.OfflineToast)]
    public void Save_toast_never_says_will_sync_when_online(bool free, bool online, string expected)
    {
        Assert.Equal(expected, SaveFeedback.ToastText(free, online));
        if (online)
        {
            Assert.DoesNotContain("when you're online", SaveFeedback.ToastText(free, online));
        }
    }

    [Fact]
    public void Free_backup_reminder_shows_once()
    {
        Assert.True(SaveFeedback.ShouldShowBackupReminder(isFree: true, alreadyShown: false));
        Assert.False(SaveFeedback.ShouldShowBackupReminder(isFree: true, alreadyShown: true));
        Assert.False(SaveFeedback.ShouldShowBackupReminder(isFree: false, alreadyShown: false));
        Assert.Contains("Save a copy in More", SaveFeedback.FreeBackupReminder);
    }

    [Theory]
    [InlineData(9, "Ama", false, "Good morning, Ama")]
    [InlineData(14, "Owner", true, "Good afternoon")]
    [InlineData(19, null, false, "Good evening")]
    public void Free_greeting_does_not_call_the_user_Owner(int hour, string? first, bool free, string expected) =>
        Assert.Equal(expected, HomeViewModel.BuildGreeting(hour, first, free));

    [Theory]
    [InlineData(7, 15, false)]
    [InlineData(8, 0, true)]
    [InlineData(0, 16, true)]
    [InlineData(10, 20, true)]
    public async Task Home_nudges_Free_near_its_limits(int customers, int orders, bool nudge)
    {
        var vm = new HomeViewModel(new Auth { Free = true }, new HomeViewModelTests.StubCustomerLocalService(), new HomeViewModelTests.StubOrderLocalService(), new Usage(customers, orders));
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Equal(nudge, vm.HasFreeLimitNudge);
        Assert.Equal("Good " + (DateTime.Now.Hour < 12 ? "morning" : DateTime.Now.Hour < 17 ? "afternoon" : "evening"), vm.Greeting);
        Assert.Equal("AT", vm.UserInitials); // from the shop name "Ama Tailoring", not "Owner"
    }

    [Fact]
    public async Task Home_nudge_goes_to_Go_online()
    {
        var routes = new List<string>();
        var vm = new HomeViewModel(new Auth { Free = true }, new HomeViewModelTests.StubCustomerLocalService(), new HomeViewModelTests.StubOrderLocalService(), new Usage(9, 0))
        {
            NavigateTo = r => { routes.Add(r); return Task.CompletedTask; }
        };
        await vm.GoOnlineCommand.ExecuteAsync(null);
        Assert.Equal(["FreeUpgradePage"], routes);
    }

    [Fact]
    public async Task Online_shops_never_see_the_Free_nudge()
    {
        var vm = new HomeViewModel(new Auth { Free = false }, new HomeViewModelTests.StubCustomerLocalService(), new HomeViewModelTests.StubOrderLocalService(), new Usage(10, 20));
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.False(vm.HasFreeLimitNudge);
    }

    [Theory]
    [InlineData(RecordError.FreeCustomerLimit, "Free customer limit reached")]
    [InlineData(RecordError.FreeOrderLimit, "Free order limit reached")]
    public async Task Free_limit_refusal_offers_Go_online(RecordError error, string title)
    {
        var asked = new List<string>();
        var routes = new List<string>();
        var (confirm, navigate) = (FreeUpsell.Confirm, FreeUpsell.Navigate);
        FreeUpsell.Confirm = (t, _) => { asked.Add(t); return Task.FromResult(true); };
        FreeUpsell.Navigate = r => { routes.Add(r); return Task.CompletedTask; };
        try
        {
            Assert.True(await FreeUpsell.OfferGoOnlineAfterLimitAsync(error, "msg"));
            Assert.Equal([title], asked);
            Assert.Equal(["FreeUpgradePage"], routes);

            // Other refusals (e.g. a bad phone number) never offer Go online.
            Assert.False(await FreeUpsell.OfferGoOnlineAfterLimitAsync(RecordError.PhoneInvalid, "msg"));
            Assert.Single(asked);
        }
        finally
        {
            (FreeUpsell.Confirm, FreeUpsell.Navigate) = (confirm, navigate);
        }
    }

    [Theory]
    [InlineData(true, 10, 0, true)]
    [InlineData(true, 9, 20, false)]
    [InlineData(false, 0, 20, true)]
    [InlineData(false, 10, 19, false)]
    public async Task At_the_free_cap_add_customer_and_new_order_refuse_up_front(bool customers, int usedCustomers, int usedOrders, bool refused)
    {
        var reached = await FreeUpsell.LimitAlreadyReachedAsync(new Auth { Free = true }, new Usage(usedCustomers, usedOrders), customers);

        Assert.Equal(refused, reached is not null);
        if (reached is { } r)
        {
            Assert.Equal(customers ? RecordError.FreeCustomerLimit : RecordError.FreeOrderLimit, r.Error);
            Assert.Contains("does not free a slot", r.Message, StringComparison.Ordinal);
            Assert.Contains("go online with a licence key", r.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Online_shops_and_missing_counters_are_never_refused_up_front()
    {
        Assert.Null(await FreeUpsell.LimitAlreadyReachedAsync(new Auth { Free = false }, new Usage(10, 20), customers: true));
        Assert.Null(await FreeUpsell.LimitAlreadyReachedAsync(new Auth { Free = true }, null, customers: false));
    }

    [Fact]
    public async Task Opening_add_customer_at_the_cap_shows_the_refusal_and_offers_go_online()
    {
        var (confirm, navigate) = (FreeUpsell.Confirm, FreeUpsell.Navigate);
        var asked = new List<string>();
        FreeUpsell.Confirm = (title, _) => { asked.Add(title); return Task.FromResult(false); };
        FreeUpsell.Navigate = _ => Task.CompletedTask;
        try
        {
            var vm = new CustomerEditViewModel(new HomeViewModelTests.StubCustomerLocalService(), new Auth { Free = true }, new Usage(10, 0));
            await vm.InitializeAsync();

            Assert.Equal(["Free customer limit reached"], asked);
            Assert.Contains("10 customers", vm.ErrorMessage, StringComparison.Ordinal);
        }
        finally
        {
            (FreeUpsell.Confirm, FreeUpsell.Navigate) = (confirm, navigate);
        }
    }

    private static FreeUpgradeViewModel Filled(Auth auth, Nav nav) =>
        new(auth, nav, Site("http://localhost:5272/"))
        {
            LicenseKey = "KEY-1",
            Email = "ama@example.com",
            Password = "Secret123!",
            YourName = "Ama Mensah",
            BusinessName = "Ama Tailoring",
            AcceptTerms = true
        };

    private static AuthUserDto User() =>
        new("u1", "ama@example.com", "Ama", "Mensah", "b1", "Ama Tailoring", BusinessRole.Owner);

    private sealed class Nav : INavigationService
    {
        public int Main { get; private set; }
        public int WentOnline { get; private set; }
        public Task ShowLoginAsync() => Task.CompletedTask;
        public Task ShowMainAsync() { Main++; return Task.CompletedTask; }
        public Task ShowMainAfterGoingOnlineAsync() { WentOnline++; return Task.CompletedTask; }
    }

    private sealed class Auth : IAuthService
    {
        public bool Free { get; init; }
        public AuthUserDto? Result { get; init; }
        public string? Error { get; init; }
        public List<RegisterBusinessRequest> Requests { get; } = new();
        public string? LastErrorMessage => Error;
        public Task<bool> IsFreeModeAsync() => Task.FromResult(Free);
        public Task<AuthUserDto?> UpgradeFromFreeAsync(RegisterBusinessRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(Result);
        }

        public Task<AuthUserDto?> RegisterBusinessAsync(RegisterBusinessRequest request, CancellationToken cancellationToken = default) => Task.FromResult<AuthUserDto?>(null);
        public Task<AuthUserDto?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) => Task.FromResult<AuthUserDto?>(null);
        public Task<TokenRefreshResult> RefreshAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> HasStoredTokensAsync() => Task.FromResult(false);
        public Task ClearTokensAsync() => Task.CompletedTask;
        public Task<bool> LogoutAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<string?> GetAccessTokenAsync() => Task.FromResult<string?>(null);
        public Task StoreTokensAsync(TokenResponse tokens) => Task.CompletedTask;
        public Task StoreSessionAsync(AuthUserDto user) => Task.CompletedTask;
        public Task<string?> GetBusinessIdAsync() => Task.FromResult<string?>("b1");
        public Task<AuthUserDto?> GetCachedUserAsync() =>
            Task.FromResult<AuthUserDto?>(new AuthUserDto("u1", string.Empty, "Owner", string.Empty, "b1", "Ama Tailoring", BusinessRole.Owner));
    }

    private sealed class Usage(int customers, int orders) : IFreeModeLocalService
    {
        public Task<(int CustomersUsed, int OrdersUsed)> GetUsageAsync(string businessId, CancellationToken cancellationToken = default) =>
            Task.FromResult((customers, orders));

        public Task<bool> ExistsAsync(string businessId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task CreateAsync(string businessId, string shopName, DateTimeOffset now, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task EnsureAsync(string businessId, string shopName, DateTimeOffset now, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<RecordFailure?> TryReserveCustomerSlotAsync(string businessId, CancellationToken cancellationToken = default) => Task.FromResult<RecordFailure?>(null);
        public Task ReleaseCustomerSlotAsync(string businessId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<RecordFailure?> TryReserveOrderSlotAsync(string businessId, CancellationToken cancellationToken = default) => Task.FromResult<RecordFailure?>(null);
        public Task ReleaseOrderSlotAsync(string businessId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
