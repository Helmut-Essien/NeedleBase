using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Options;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Licensing;
using NeedleBase.Mobile.Configuration;
using NeedleBase.Mobile.Helpers;
using NeedleBase.Mobile.Messaging;
using NeedleBase.Mobile.Services;

namespace NeedleBase.Mobile.ViewModels;

/// <summary>Free → online: register with a licence key and keep records already on this phone.</summary>
public partial class FreeUpgradeViewModel : BaseViewModel
{
    public const string IntroText =
        "Create your NeedleBase account with a licence key. Customers, measurements, orders and payments already on this phone move to your online shop and sync when you're connected. Free limits no longer apply.";

    private readonly IAuthService _authService;
    private readonly INavigationService _navigation;
    private readonly string? _siteBaseUrl;
    private bool _completed;

    public FreeUpgradeViewModel(IAuthService authService, INavigationService navigation, IOptions<ApiSettings>? apiSettings = null)
    {
        _authService = authService;
        _navigation = navigation;
        _siteBaseUrl = apiSettings?.Value.SiteBaseUrl;
        Title = "Go online";

        WeakReferenceMessenger.Default.Register<ClearAuthSensitiveStateMessage>(
            this,
            static (recipient, _) => ((FreeUpgradeViewModel)recipient).ClearSensitiveFields());
    }

    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string password = string.Empty;

    /// <summary>One field; split into first name + surname for the account (<see cref="PersonName.Split"/>).</summary>
    [ObservableProperty] private string yourName = string.Empty;

    [ObservableProperty] private string businessName = string.Empty;
    [ObservableProperty] private string? businessPhone;
    [ObservableProperty] private string? licenseKey;

    [ObservableProperty] private bool acceptTerms;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTermsError))]
    private string? termsError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(IsKeyError))]
    private string? errorMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPasswordError))]
    private string? passwordError;

    public bool HasTermsError => !string.IsNullOrWhiteSpace(TermsError);
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasPasswordError => !string.IsNullOrWhiteSpace(PasswordError);

    /// <summary>The error is about the key itself: repeat "See plans" right under it.</summary>
    public bool IsKeyError =>
        ErrorMessage is not null &&
        (ErrorMessage == LicenseErrors.MessageFor(LicenseErrors.KeyInvalid) ||
         ErrorMessage == LicenseErrors.MessageFor(LicenseErrors.KeyRequired));

    /// <summary>False only when a Release build has no real website address (then See plans is hidden).</summary>
    public bool CanSeePlans => FreeUpsell.PlansUrl(_siteBaseUrl) is not null;

    public string SeePlansText => FreeUpsell.SeePlansText;

    public async Task PrepareAsync()
    {
        if (string.IsNullOrWhiteSpace(BusinessName))
        {
            var user = await _authService.GetCachedUserAsync();
            if (!string.IsNullOrWhiteSpace(user?.BusinessName))
            {
                BusinessName = user.BusinessName;
            }
        }
    }

    public void ClearSensitiveFields()
    {
        Password = string.Empty;
        LicenseKey = null;
    }

    [RelayCommand]
    private Task SeePlansAsync() => FreeUpsell.OpenPlansAsync(_siteBaseUrl);

    [RelayCommand]
    private async Task UpgradeAsync()
    {
        // Busy or already online: a second tap must never try to register the same shop again.
        if (IsBusy || _completed)
        {
            return;
        }

        ErrorMessage = null;
        TermsError = null;
        PasswordError = null;

        var (firstName, surname) = PersonName.Split(YourName);
        if (string.IsNullOrWhiteSpace(LicenseKey))
        {
            ErrorMessage = LicenseErrors.MessageFor(LicenseErrors.KeyRequired);
            return;
        }

        if (string.IsNullOrWhiteSpace(Email) ||
            string.IsNullOrWhiteSpace(Password) ||
            string.IsNullOrWhiteSpace(firstName) ||
            string.IsNullOrWhiteSpace(BusinessName))
        {
            ErrorMessage = "Fill in your email, a password, your name and the shop name.";
            return;
        }

        if (!PasswordRules.IsStrongEnough(Password))
        {
            PasswordError = PasswordRules.Hint;
            return;
        }

        if (!AcceptTerms)
        {
            TermsError = "Please agree to the Terms and Conditions before going online.";
            return;
        }

        IsBusy = true;
        try
        {
            var request = new RegisterBusinessRequest(
                Email.Trim(),
                Password,
                firstName,
                surname,
                BusinessName.Trim(),
                string.IsNullOrWhiteSpace(BusinessPhone) ? null : BusinessPhone.Trim(),
                LicenseKey.Trim());

            var user = await _authService.UpgradeFromFreeAsync(request);
            if (user is null)
            {
                ErrorMessage = _authService.LastErrorMessage
                    ?? "Couldn't go online with those details. Check your licence key and connection.";
                return;
            }

            _completed = true;
            ClearSensitiveFields();
            await _navigation.ShowMainAfterGoingOnlineAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = "Couldn't go online. Check your connection and try again.";
            System.Diagnostics.Debug.WriteLine(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>True once the shop is online (the form is done; further taps do nothing).</summary>
    public bool IsCompleted => _completed;

    [RelayCommand]
    private Task BackAsync() => Shell.Current.GoToAsync("..");
}
