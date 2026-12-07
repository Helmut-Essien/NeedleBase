using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeedleBase.Domain.Enums;
using NeedleBase.Mobile.Data.Services;
using NeedleBase.Mobile.Helpers;
using NeedleBase.Mobile.Services;
using MauiIcons.Material;

namespace NeedleBase.Mobile.ViewModels;

public sealed class HomeStageItem
{
    public HomeStageItem(string name, Color progressColor)
    {
        Name = name;
        ProgressColor = progressColor;
    }

    public string Name { get; }
    public Color ProgressColor { get; }
    public int Count { get; set; }
    // Set by whoever wires a real order service: Count / active orders (0 when none).
    public double Fraction { get; set; }
    public string CountText => Count.ToString();
}

public sealed class HomeAttentionItem
{
    public required string OrderId { get; init; }
    public required string Initials { get; init; }
    public required string Name { get; init; }
    public required string Detail { get; init; }
    public required string StatusText { get; init; }
    public bool IsReady { get; init; }
    public bool IsOverdue { get; init; }
    public ImageSource? StatusIconImage { get; init; }
    public Color StatusBackground { get; init; } = Colors.LightGray;
    public Color StatusForeground { get; init; } = Colors.Gray;
    public IRelayCommand? OpenCommand { get; set; }
}

public partial class HomeViewModel : BaseViewModel
{
    private readonly IAuthService _auth;
    private readonly ICustomerLocalService _customers;
    private readonly IOrderLocalService _orders;
    private readonly IFreeModeLocalService? _freeMode;

    public HomeViewModel(
        IAuthService auth,
        ICustomerLocalService customers,
        IOrderLocalService orders,
        IFreeModeLocalService? freeMode = null)
    {
        _auth = auth;
        _freeMode = freeMode;
        _customers = customers;
        _orders = orders;
        Title = "Home";
        _live = new LiveListRefresh(() => LoadCommand.ExecuteAsync(null));

        foreach (var status in HomeStageStatuses)
        {
            Stages.Add(new HomeStageItem(StageLabel(status), OrderStatusPresentation.Accent(status)));
        }
    }

    // Kept for compatibility with the previous Home screen.
    public string Tagline => "You're signed in. Add customers and measurements from the Customers tab.";

    [ObservableProperty] private string greeting = "Good morning";
    [ObservableProperty] private string businessName = "NeedleBase";
    [ObservableProperty] private string userInitials = "NB";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomersSavedText))]
    private string customersSavedText = string.Empty;

    [ObservableProperty] private int activeOrdersCount;
    [ObservableProperty] private int readyToCollectCount;

    public string ActiveOrdersCaption => "New to Ready";
    public string ReadyToCollectCaption => "Waiting for pickup";

    public ObservableCollection<HomeStageItem> Stages { get; } = new();
    public ObservableCollection<HomeAttentionItem> AttentionItems { get; } = new();

    public bool HasCustomersSavedText => !string.IsNullOrWhiteSpace(CustomersSavedText);
    public bool HasAttentionItems => AttentionItems.Count > 0;
    public bool ShowNoAttention => AttentionItems.Count == 0 && LoadError is null;

    /// <summary>Home counts couldn't be read: say so (never "nothing needs attention") and offer Try again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError), nameof(ShowNoAttention))]
    private string? loadError;

    public bool HasLoadError => LoadError is not null;

    /// <summary>License banner from the last sync (null = none). Owner-only tasks are hidden from other staff.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLicenseBanner))]
    private string? licenseBanner;

    public bool HasLicenseBanner => LicenseBanner is not null;

    /// <summary>Free only: gentle nudge near the limits (8/10 customers or 16/20 orders), linking to Go online.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFreeLimitNudge))]
    private string? freeLimitNudge;

    public bool HasFreeLimitNudge => FreeLimitNudge is not null;

    /// <summary>
    /// Greeting line. Free has no person on the phone (its stored first name is a placeholder), so it says just
    /// "Good afternoon" — the shop name is the big line under it.
    /// </summary>
    public static string BuildGreeting(int hour, string? firstName, bool isFree)
    {
        var dayPart = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening";
        return isFree || string.IsNullOrWhiteSpace(firstName) ? dayPart : $"{dayPart}, {firstName.Trim()}";
    }

    [RelayCommand]
    private Task GoOnlineAsync() => NavigateTo(nameof(Views.FreeUpgradePage));

    private string? _role;
    private SynchronizationContext? _uiContext;

    /// <summary>
    /// Same rule as the Payments tab in <c>AppShell</c>: unknown role shows it (pre-session), Owner/Manager show it,
    /// Tailors don't. The tab is hidden for Tailors, so its route doesn't exist and must never be navigated to.
    /// </summary>
    public static bool CanRecordPayments(string? role) =>
        role is null || NeedleBase.Application.Payments.PaymentRules.CanManage(role);

    /// <summary>
    /// Home "Payment" quick action visibility (code-gaps G13). Starts false so Tailors never see a flash of Payment
    /// before <see cref="LoadAsync"/>; Owner/Manager get it once the role is read.
    /// </summary>
    [ObservableProperty] private bool canManagePayments;

    /// <summary>Shell navigation; replaceable in tests.</summary>
    public Func<string, Task> NavigateTo { get; set; } =
        route => Shell.Current is null ? Task.CompletedTask : Shell.Current.GoToAsync(route);

    /// <summary>Banner copy for a status and the signed-in role (pure; unit tested).</summary>
    public static string? LicenseBannerText(NeedleBase.Application.Contracts.Licensing.SubscriptionStatusDto? status, string? role) =>
        NeedleBase.Application.Licensing.LicenseErrors.BannerFor(status, role); // Owner: renew; staff: ask the shop owner

    private void UpdateLicenseBanner()
    {
        var status = NeedleBase.Mobile.Data.Sync.LocalSubscriptionGate.Current;
        LicenseBanner = LicenseBannerText(status, _role);
    }

    private void OnSubscriptionChanged(object? sender, EventArgs e)
    {
        var context = _uiContext;
        if (context is null)
        {
            UpdateLicenseBanner();
        }
        else
        {
            context.Post(static state => ((HomeViewModel)state!).UpdateLicenseBanner(), this);
        }
    }

    private readonly LiveListRefresh _live;
    private int _loadGeneration;

    /// <summary>Home shown: load, and refresh counts live while visible when a background sync changes rows.</summary>
    public Task AppearAsync()
    {
        _live.Attach();
        _uiContext = SynchronizationContext.Current;
        NeedleBase.Mobile.Data.Sync.LocalSubscriptionGate.Changed -= OnSubscriptionChanged;
        NeedleBase.Mobile.Data.Sync.LocalSubscriptionGate.Changed += OnSubscriptionChanged;
        UpdateLicenseBanner();
        return LoadCommand.ExecuteAsync(null);
    }

    public void Disappear()
    {
        _live.Detach();
        NeedleBase.Mobile.Data.Sync.LocalSubscriptionGate.Changed -= OnSubscriptionChanged;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        // Overlapping loads (appear + live refresh): only the newest applies its results.
        var generation = Interlocked.Increment(ref _loadGeneration);
        try
        {
            var user = await _auth.GetCachedUserAsync();
            var isFree = await _auth.IsFreeModeAsync();
            if (user is not null)
            {
                Greeting = BuildGreeting(DateTime.Now.Hour, user.FirstName, isFree);
                BusinessName = string.IsNullOrWhiteSpace(user.BusinessName) ? "NeedleBase" : user.BusinessName.Trim();
                UserInitials = isFree
                    ? BuildInitials(null, null, user.BusinessName)
                    : BuildInitials(user.FirstName, user.Surname, user.BusinessName);
                _role = user.Role;
                CanManagePayments = CanRecordPayments(user.Role);
                UpdateLicenseBanner();
            }

            var businessId = await _auth.GetBusinessIdAsync();
            if (!isFree || string.IsNullOrWhiteSpace(businessId) || _freeMode is null)
            {
                FreeLimitNudge = null;
            }
            else
            {
                try
                {
                    var (usedCustomers, usedOrders) = await _freeMode.GetUsageAsync(businessId);
                    FreeLimitNudge = NeedleBase.Application.Licensing.FreePlanLimits.NearLimitNudge(usedCustomers, usedOrders);
                }
                catch (Exception ex)
                {
                    // A nudge is optional: never turn a usage read failure into a Home error.
                    System.Diagnostics.Debug.WriteLine($"Home Free nudge failed: {ex.Message}");
                    FreeLimitNudge = null;
                }
            }

            if (!string.IsNullOrWhiteSpace(businessId))
            {
                var customers = await _customers.SearchAsync(businessId, string.Empty);
                if (generation != _loadGeneration)
                {
                    return;
                }

                CustomersSavedText = customers.Count switch
                {
                    0 => string.Empty,
                    1 => "1 customer saved on this device",
                    >= 50 => "50+ customers saved on this device",
                    var n => $"{n} customers saved on this device"
                };

                var counts = await _orders.GetCountsAsync(businessId);
                WarmOrdersListOnce(businessId);
                // Fetch before touching the bound lists: no empty gap on screen while awaiting.
                var attention = await _orders.ListAttentionAsync(businessId, take: 5);
                if (generation != _loadGeneration)
                {
                    return;
                }

                ActiveOrdersCount = counts.ActiveCount;
                ReadyToCollectCount = counts.ReadyToCollectCount;
                var active = Math.Max(counts.ActiveCount, 1);
                Stages.Clear();
                foreach (var status in HomeStageStatuses)
                {
                    Stages.Add(BuildStage(status, counts, active));
                }

                AttentionItems.Clear();
                foreach (var order in attention)
                {
                    var fg = order.IsOverdue
                        ? OrderStatusPresentation.OverdueForeground
                        : OrderStatusPresentation.Foreground(order.Status);
                    var bg = order.IsOverdue
                        ? OrderStatusPresentation.OverdueBackground
                        : OrderStatusPresentation.Background(order.Status);
                    var item = new HomeAttentionItem
                    {
                        OrderId = order.Id,
                        Initials = BuildInitials(order.CustomerName, null, null),
                        Name = order.CustomerName,
                        Detail = $"#{order.DisplayRef} · {order.DueDateDisplay}",
                        StatusText = order.IsOverdue ? "Overdue" : order.StatusDisplay,
                        IsReady = order.Status == Domain.Enums.OrderStatus.Ready && !order.IsOverdue,
                        IsOverdue = order.IsOverdue,
                        StatusIconImage = order.IsOverdue
                            ? OrderStatusPresentation.OverdueIconImage(14)
                            : OrderStatusPresentation.IconImage(order.Status, 14),
                        StatusBackground = bg,
                        StatusForeground = fg
                    };
                    item.OpenCommand = new RelayCommand(() => _ = OpenAttentionAsync(item));
                    AttentionItems.Add(item);
                }

                LoadError = null;
                OnPropertyChanged(nameof(HasAttentionItems));
                OnPropertyChanged(nameof(ShowNoAttention));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Home load failed: {ex.Message}");
            if (generation == Volatile.Read(ref _loadGeneration))
            {
                LoadError = "Couldn't load today's work from this device. Try again.";
            }
        }
    }

    /// <summary>Active production stages shown on Home (colours from OrderStatusPresentation).</summary>
    private static readonly string[] HomeStageStatuses =
    [
        Domain.Enums.OrderStatus.New,
        Domain.Enums.OrderStatus.Cutting,
        Domain.Enums.OrderStatus.Sewing,
        Domain.Enums.OrderStatus.Fitting,
        Domain.Enums.OrderStatus.Ready
    ];

    // Short label fits the stage row; chips elsewhere use "Ready to collect".
    private static string StageLabel(string status) => status;

    private static HomeStageItem BuildStage(string status, OrderCountsDto counts, int active)
    {
        counts.ByStatus.TryGetValue(status, out var count);
        return new HomeStageItem(StageLabel(status), OrderStatusPresentation.Accent(status))
        {
            Count = count,
            Fraction = (double)count / active
        };
    }

    private static string BuildInitials(string? first, string? surname, string? business)
    {
        var parts = new[] { first, surname }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Trim()[0].ToString().ToUpperInvariant())
            .ToList();
        if (parts.Count > 0) return string.Concat(parts.Take(2));
        if (!string.IsNullOrWhiteSpace(business))
        {
            var words = business.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
        }
        return "NB";
    }

    [RelayCommand]
    private async Task AddCustomerAsync() => await Shell.Current.GoToAsync("CustomerEditPage");

    [RelayCommand]
    private async Task NewOrderAsync() => await Shell.Current.GoToAsync(nameof(Views.CreateOrderPage));

    [RelayCommand]
    private async Task RecordPaymentAsync()
    {
        if (!CanManagePayments)
        {
            return;
        }

        try
        {
            await NavigateTo("//main/PaymentsPage");
        }
        catch (ArgumentException ex)
        {
            // The tab can be hidden before Home reloads the role (e.g. role changed on sync): never crash, hide the action.
            System.Diagnostics.Debug.WriteLine($"Home payment route unavailable: {ex.Message}");
            CanManagePayments = false;
        }
    }

    [RelayCommand]
    private async Task MeasureAsync() => await Shell.Current.GoToAsync("//main/CustomersPage");

    [RelayCommand]
    private async Task ViewAllOrdersAsync() => await OpenOrdersAsync("All");

    [RelayCommand]
    private async Task ViewActiveOrdersAsync() => await OpenOrdersAsync(OrderStatus.ActiveFilter);

    [RelayCommand]
    private async Task ViewReadyOrdersAsync() => await OpenOrdersAsync(OrderStatus.Ready);

    public static string OrdersRoute(string filter) =>
        $"//main/OrdersPage?{OrdersViewModel.FilterQueryKey}={Uri.EscapeDataString(filter)}";

    private bool _opening;

    private async Task OpenOrdersAsync(string filter)
    {
        if (_opening)
        {
            return; // double-tap: one navigation
        }

        _opening = true;
        try
        {
            await Shell.Current.GoToAsync(OrdersRoute(filter));
        }
        finally
        {
            _opening = false;
        }
    }

    // Bound per row via HomeAttentionItem.OpenCommand (no separate page-level command).
    private static async Task OpenAttentionAsync(HomeAttentionItem? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.OrderId))
        {
            return;
        }

        await Shell.Current.GoToAsync(
            $"{nameof(Views.OrderDetailPage)}?orderId={Uri.EscapeDataString(item.OrderId)}");
    }

    [RelayCommand]
    private async Task GoCustomersAsync() => await Shell.Current.GoToAsync("//main/CustomersPage");

    private static int _ordersListWarmed;

    /// <summary>
    /// Compile the Orders tab list query in the background once per process (after sign-in and migration,
    /// since Home only loads then), so the first Orders visit doesn't pay EF's query translation.
    /// </summary>
    private void WarmOrdersListOnce(string businessId)
    {
        if (Interlocked.Exchange(ref _ordersListWarmed, 1) != 0)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await _orders.SearchAsync(businessId, null, null, take: 1);
            }
            catch (Exception)
            {
                Interlocked.Exchange(ref _ordersListWarmed, 0); // try again on the next Home load
            }
        });
    }
}
