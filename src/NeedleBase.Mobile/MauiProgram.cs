using CommunityToolkit.Maui;
using MauiIcons.Material;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NeedleBase.Mobile.Configuration;
using NeedleBase.Mobile.Data.Data;
using NeedleBase.Mobile.Data.Services;
using NeedleBase.Mobile.Data.Sync;
using NeedleBase.Mobile.Services;
using NeedleBase.Mobile.ViewModels;
using NeedleBase.Mobile.Views;

namespace NeedleBase.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .UseMaterialMauiIcons()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Services.Configure<ApiSettings>(options =>
        {
            // DEBUG Android: loopback + `adb reverse tcp:5036 tcp:5036` (NeedleBase Api + Mobile).
            // Emulator without reverse: use http://10.0.2.2:5036/ instead.
#if DEBUG
            options.BaseUrl = "http://localhost:5036/";
            // Landing page (NeedleBase.Web); Android needs `adb reverse tcp:5272 tcp:5272`.
            options.SiteBaseUrl = "http://localhost:5272/";
#else
            // Release: from the build-time MSBuild property NeedleBaseReleaseApiBaseUrl
            // (placeholder .invalid host unless set; see NeedleBase.Mobile.csproj).
            options.BaseUrl = ApiEndpoint.ReleaseBaseUrl()
                ?? "https://" + ApiEndpoint.PlaceholderHost + "/";
            options.SiteBaseUrl = ApiEndpoint.ReleaseSiteBaseUrl()
                ?? "https://" + ApiEndpoint.SitePlaceholderHost + "/";
#endif
        });

        var dbPath = Path.Combine(FileSystem.AppDataDirectory, "needlebase.db3");
        builder.Services.AddSingleton(new LocalDbOptions { DbPath = dbPath });
        builder.Services.AddDbContext<LocalDbContext>((sp, options) =>
        {
            var path = sp.GetRequiredService<LocalDbOptions>().DbPath;
            options.UseSqlite(NeedleBase.Mobile.Data.Data.LocalDbConnection.Build(path));
        });

        builder.Services.AddHttpClient("AuthClient", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        builder.Services.AddTransient<TokenRefreshHandler>();
        builder.Services.AddHttpClient(HttpSyncApi.ClientName, client => client.Timeout = TimeSpan.FromSeconds(60))
            .AddHttpMessageHandler<TokenRefreshHandler>();
        builder.Services.AddSingleton(Connectivity.Current);
        builder.Services.AddSingleton<ISyncApi, HttpSyncApi>();
        builder.Services.AddSingleton<SyncEngine>();
        builder.Services.AddSingleton<NeedleBase.Mobile.Data.Services.WhatsAppConsentSync>();
        builder.Services.AddSingleton<SyncService>(sp =>
        {
            var sync = new SyncService(sp.GetRequiredService<SyncEngine>(), sp.GetRequiredService<IAuthService>(), sp.GetRequiredService<IConnectivity>());
            var consent = sp.GetRequiredService<NeedleBase.Mobile.Data.Services.WhatsAppConsentSync>();
            sync.AfterRun = async (businessId, ct) =>
            {
                await consent.PushAsync(businessId, sp.GetRequiredService<StaffApi>(), ct).ConfigureAwait(false);
                // Tailor on this phone (e.g. demoted): drop synced expense copies; queued ones stay (real money).
                var user = await sp.GetRequiredService<IAuthService>().GetCachedUserAsync().ConfigureAwait(false);
                if (user is not null && !NeedleBase.Application.Expenses.ExpenseRules.CanManage(user.Role))
                {
                    await sp.GetRequiredService<IExpenseLocalService>().PurgeHiddenAsync(businessId, ct).ConfigureAwait(false);
                }
            };
            sync.ExtraPending = businessId => consent.PendingCountAsync(businessId);
            consent.Changed += (_, _) => sync.Trigger();
            return sync;
        });
        builder.Services.AddSingleton<SyncStatusViewModel>();
        builder.Services.AddTransient<SyncDetailsPage>();

        builder.Services.AddSingleton<ISecureStorageService, MauiSecureStorageService>();
        builder.Services.AddSingleton<IAuthService, AuthService>();
        builder.Services.AddSingleton<INavigationService, NavigationService>();
        builder.Services.AddSingleton<ILocalDatabaseService, LocalDatabaseService>();
        builder.Services.AddSingleton<IFreeModeLocalService, FreeModeLocalService>();
        builder.Services.AddSingleton<IFreeUpgradeLocalService, FreeUpgradeLocalService>();
        builder.Services.AddSingleton<IFreeCopyService, FreeCopyService>();
        builder.Services.AddSingleton<ICustomerLocalService, CustomerLocalService>();
        builder.Services.AddSingleton<IMeasurementLocalService, MeasurementLocalService>();
        builder.Services.AddSingleton<IOrderLocalService, OrderLocalService>();
        builder.Services.AddSingleton<IPaymentLocalService, PaymentLocalService>();
        builder.Services.AddSingleton<IExpenseLocalService, ExpenseLocalService>();
        builder.Services.AddSingleton<IReportLocalService, ReportLocalService>();
        builder.Services.AddSingleton<SubscriptionStatusStore>();
        builder.Services.AddSingleton<ShopExportApi>();
        // In-app updates (sideload builds; docs/android-release.md "Updates"). Play builds compile the installer out.
        builder.Services.AddHttpClient(NeedleBase.Mobile.Services.Updates.AppUpdateService.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromMinutes(15); // whole APK on a slow connection; resumable if it drops
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"NeedleBase-Android/{AppInfo.Current.VersionString}");
        });
#if ANDROID
        builder.Services.AddSingleton<NeedleBase.Mobile.Services.Updates.IApkInstaller, NeedleBase.Mobile.AndroidApkInstaller>();
#else
        builder.Services.AddSingleton<NeedleBase.Mobile.Services.Updates.IApkInstaller, NeedleBase.Mobile.Services.Updates.UnsupportedApkInstaller>();
#endif
        builder.Services.AddSingleton(sp => new NeedleBase.Mobile.Services.Updates.AppUpdateService(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<NeedleBase.Mobile.Services.Updates.IApkInstaller>(),
            Preferences.Default,
            sp.GetRequiredService<IConnectivity>(),
            NeedleBase.Mobile.Configuration.UpdateEndpoint.ManifestUrl())
        {
            BeforeInstall = _ => sp.GetRequiredService<SyncService>().SyncNowAsync()
        });
        builder.Services.AddSingleton<AppStartupService>();
        builder.Services.AddSingleton<AccessRevokedService>();

        builder.Services.AddTransient<LoginViewModel>();
        builder.Services.AddTransient<FreeSetupViewModel>();
        builder.Services.AddTransient<FreeUpgradeViewModel>();
        builder.Services.AddTransient<RegisterViewModel>();
        builder.Services.AddSingleton<HomeViewModel>();
        builder.Services.AddSingleton<CustomersViewModel>();
        builder.Services.AddSingleton<OrdersViewModel>();
        builder.Services.AddTransient<CustomerEditViewModel>();
        builder.Services.AddTransient<CustomerDetailViewModel>();
        builder.Services.AddTransient<MeasurementEditViewModel>();
        builder.Services.AddTransient<CreateOrderViewModel>();
        builder.Services.AddTransient<OrderDetailViewModel>(sp => new OrderDetailViewModel(
            sp.GetRequiredService<NeedleBase.Mobile.Data.Services.IOrderLocalService>(), sp.GetRequiredService<IAuthService>(),
            sp.GetService<NeedleBase.Mobile.Data.Services.IPaymentLocalService>(), sp.GetService<IWhatsAppOpenedApi>(),
            sp.GetService<IStaffDirectory>(), sp.GetService<IExpenseLocalService>()));
        builder.Services.AddSingleton<PaymentsViewModel>();
        builder.Services.AddTransient<ExpensesViewModel>(sp => new ExpensesViewModel(
            sp.GetRequiredService<IAuthService>(), sp.GetRequiredService<IExpenseLocalService>())
        {
            SyncForRefresh = () => sp.GetRequiredService<SyncService>().SyncForRefreshAsync()
        });
        builder.Services.AddTransient<RecordExpenseViewModel>(sp => new RecordExpenseViewModel(
            sp.GetRequiredService<IExpenseLocalService>(), sp.GetRequiredService<IAuthService>(),
            sp.GetService<NeedleBase.Mobile.Data.Services.IOrderLocalService>())
        {
            SyncNow = () => sp.GetRequiredService<SyncService>().SyncForRefreshAsync()
        });
        builder.Services.AddTransient<ExpenseDetailViewModel>(sp => new ExpenseDetailViewModel(
            sp.GetRequiredService<IExpenseLocalService>(), sp.GetRequiredService<IAuthService>(), sp.GetService<IStaffDirectory>()));
        builder.Services.AddTransient<RecordPaymentViewModel>();
        builder.Services.AddTransient<EditOrderViewModel>(sp => new EditOrderViewModel(
            sp.GetRequiredService<NeedleBase.Mobile.Data.Services.IOrderLocalService>(), sp.GetRequiredService<IAuthService>(),
            sp.GetService<IStaffDirectory>()));
        builder.Services.AddTransient<PaymentReceiptViewModel>();

        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<FreeSetupPage>();
        builder.Services.AddTransient<FreeUpgradePage>();
        builder.Services.AddTransient<RegisterPage>();
        builder.Services.AddTransient<TermsPage>();
        builder.Services.AddTransient<PrivacyPage>();
        builder.Services.AddSingleton<HomePage>();
        builder.Services.AddSingleton<CustomersPage>();
        builder.Services.AddSingleton<OrdersPage>();
        builder.Services.AddTransient<CustomerEditPage>();
        builder.Services.AddTransient<CustomerDetailPage>();
        builder.Services.AddTransient<MeasurementEditPage>();
        builder.Services.AddTransient<CreateOrderPage>();
        builder.Services.AddTransient<OrderDetailPage>();
        builder.Services.AddSingleton<PaymentsPage>();
        builder.Services.AddTransient<RecordPaymentPage>();
        builder.Services.AddTransient<EditOrderPage>();
        builder.Services.AddTransient<PaymentReceiptPage>();
        builder.Services.AddTransient<ExpensesPage>();
        builder.Services.AddTransient<RecordExpensePage>();
        builder.Services.AddTransient<ExpenseDetailPage>();
        builder.Services.AddSingleton<MorePage>();
        builder.Services.AddSingleton<StaffApi>();
        builder.Services.AddSingleton<IStaffApi>(sp => sp.GetRequiredService<StaffApi>());
        builder.Services.AddSingleton<IStaffNamesApi>(sp => sp.GetRequiredService<StaffApi>());
        builder.Services.AddSingleton<IStaffDirectory, StaffDirectory>();
        builder.Services.AddSingleton<IWhatsAppOpenedApi>(sp => sp.GetRequiredService<StaffApi>());
        builder.Services.AddSingleton<IWhatsAppAdminApi>(sp => sp.GetRequiredService<StaffApi>());
        builder.Services.AddSingleton<NeedleBase.Mobile.Data.Services.IWhatsAppConsentApi>(sp => sp.GetRequiredService<StaffApi>());
        builder.Services.AddSingleton<NeedleBase.Mobile.Data.Services.ICustomerEmailConsentApi>(sp => sp.GetRequiredService<StaffApi>());
        builder.Services.AddTransient<WhatsAppSettingsViewModel>();
        builder.Services.AddTransient<WhatsAppSettingsPage>();
        builder.Services.AddTransient<StaffViewModel>();
        builder.Services.AddTransient<StaffPage>();
        builder.Services.AddTransient<ReportsViewModel>();
        builder.Services.AddTransient<ReportsPage>();
        builder.Services.AddTransient<ChangePasswordViewModel>();
        builder.Services.AddTransient<ChangePasswordPage>();
        builder.Services.AddTransient<DeleteAccountViewModel>();
        builder.Services.AddTransient<DeleteAccountPage>();
        builder.Services.AddTransient<AcceptInviteViewModel>();
        builder.Services.AddTransient<AcceptInvitePage>();
        builder.Services.AddTransient<ForgotPasswordViewModel>();
        builder.Services.AddTransient<ForgotPasswordPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
