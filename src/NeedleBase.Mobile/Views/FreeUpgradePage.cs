using NeedleBase.Domain.Common;
using NeedleBase.Domain.Entities;
using NeedleBase.Mobile.Helpers;
using NeedleBase.Mobile.ViewModels;

namespace NeedleBase.Mobile.Views;

/// <summary>Free → online with a licence key; keeps records already on this phone.</summary>
public sealed class FreeUpgradePage : ContentPage
{
    private readonly PasswordField _password;

    public FreeUpgradePage(FreeUpgradeViewModel vm)
    {
        BindingContext = vm;
        Shell.SetNavBarIsVisible(this, false);
        NavigationPage.SetHasNavigationBar(this, false);
        BackgroundColor = Ui.C("AppBackground", Colors.White);

        var email = Ui.Entry("you@business.com", nameof(FreeUpgradeViewModel.Email), "Email", Keyboard.Email);
        email.AutomationId = "FreeUpgradeEmail";
        email.MaxLength = Invitation.EmailMax;

        // One password box with Show/Hide (no confirm box): the toggle lets people check what they typed.
        _password = new PasswordField(
            "Choose a password", nameof(FreeUpgradeViewModel.Password), "Password", "FreeUpgradePassword");

        var name = Ui.Entry("e.g. Ama Mensah", nameof(FreeUpgradeViewModel.YourName), "Your name");
        name.AutomationId = "FreeUpgradeYourName";
        name.MaxLength = Invitation.NameMax;
        var shop = Ui.Entry("Shop name", nameof(FreeUpgradeViewModel.BusinessName), "Shop name");
        shop.AutomationId = "FreeUpgradeShopName";
        shop.MaxLength = FieldLimits.CustomerName;
        var phone = Ui.Entry("+233… (optional)", nameof(FreeUpgradeViewModel.BusinessPhone), "Business phone optional", Keyboard.Telephone);
        phone.MaxLength = FieldLimits.Phone;
        var key = Ui.Entry("Your licence key", nameof(FreeUpgradeViewModel.LicenseKey), "Licence key");
        key.AutomationId = "FreeUpgradeLicenseKey";
        key.MaxLength = 128;

        var seePlans = Ui.TextLink(FreeUpsell.SeePlansText, vm.SeePlansCommand, "FreeUpgradeSeePlans", FreeUpsell.SeePlansDescription);
        seePlans.SetBinding(IsVisibleProperty, nameof(FreeUpgradeViewModel.CanSeePlans));

        var error = Ui.Body();
        error.TextColor = Ui.C("SemanticError", Colors.Red);
        error.SetBinding(Label.TextProperty, nameof(FreeUpgradeViewModel.ErrorMessage));
        error.SetBinding(IsVisibleProperty, nameof(FreeUpgradeViewModel.HasError));

        // Key not recognised / missing: offer See plans right under the error too.
        var errorSeePlans = Ui.TextLink(FreeUpsell.SeePlansText, vm.SeePlansCommand, "FreeUpgradeErrorSeePlans", FreeUpsell.SeePlansDescription);
        errorSeePlans.IsVisible = false;
        void SyncErrorLink() => errorSeePlans.IsVisible = vm.IsKeyError && vm.CanSeePlans;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(FreeUpgradeViewModel.ErrorMessage) or nameof(FreeUpgradeViewModel.IsKeyError))
            {
                SyncErrorLink();
            }
        };

        var termsError = Ui.Body();
        termsError.TextColor = Ui.C("SemanticError", Colors.Red);
        termsError.SetBinding(Label.TextProperty, nameof(FreeUpgradeViewModel.TermsError));
        termsError.SetBinding(IsVisibleProperty, nameof(FreeUpgradeViewModel.HasTermsError));

        var passwordError = Ui.Body();
        passwordError.TextColor = Ui.C("SemanticError", Colors.Red);
        passwordError.SetBinding(Label.TextProperty, nameof(FreeUpgradeViewModel.PasswordError));
        passwordError.SetBinding(IsVisibleProperty, nameof(FreeUpgradeViewModel.HasPasswordError));

        var termsCheck = new CheckBox { VerticalOptions = LayoutOptions.Center };
        termsCheck.SetBinding(CheckBox.IsCheckedProperty, nameof(FreeUpgradeViewModel.AcceptTerms), BindingMode.TwoWay);
        SemanticProperties.SetDescription(termsCheck, "Agree to Terms and Conditions");
        var terms = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                termsCheck,
                new Label
                {
                    Text = "I agree to the Terms and Conditions",
                    TextColor = Ui.C("Charcoal", Colors.Black),
                    FontSize = 14,
                    VerticalOptions = LayoutOptions.Center
                }
            }
        };

        var busy = new ActivityIndicator { Color = Ui.C("Primary", Colors.Green) };
        busy.SetBinding(ActivityIndicator.IsRunningProperty, nameof(FreeUpgradeViewModel.IsBusy));
        busy.SetBinding(IsVisibleProperty, nameof(FreeUpgradeViewModel.IsBusy));

        var go = Ui.Primary("Go online and keep my records", nameof(FreeUpgradeViewModel.UpgradeCommand));
        go.AutomationId = "FreeUpgradeSubmit";
        SemanticProperties.SetDescription(go, "Register the online shop with your licence key and keep Free records");
        go.SetBinding(IsEnabledProperty, nameof(FreeUpgradeViewModel.CanSubmit));

        var back = new Button
        {
            Text = "Back",
            BackgroundColor = Colors.Transparent,
            TextColor = Ui.C("PrimaryDark", Colors.DarkGreen),
            FontAttributes = FontAttributes.Bold,
            FontSize = 15,
            HeightRequest = 48,
            Command = vm.BackCommand
        };
        SemanticProperties.SetDescription(back, "Back to More");

        var body = new VerticalStackLayout
        {
            Padding = new Thickness(16, 40, 16, 28),
            Spacing = 0,
            Children =
            {
                Ui.Heading("Go online"),
                Ui.Body(FreeUpgradeViewModel.IntroText),
                Ui.FieldLabel("Licence key"),
                Ui.Field(key),
                seePlans,
                Ui.FieldLabel("Email"),
                Ui.Field(email),
                Ui.FieldLabel("Password"),
                _password,
                passwordError,
                Ui.FieldLabel("Your name"),
                Ui.Field(name),
                Ui.FieldLabel("Shop name"),
                Ui.Field(shop),
                Ui.FieldLabel("Business phone (optional)"),
                Ui.Field(phone),
                terms,
                termsError,
                error,
                errorSeePlans,
                busy,
                go,
                back
            }
        };

        Content = new ScrollView { Content = body };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (BindingContext is FreeUpgradeViewModel vm)
        {
            await vm.PrepareAsync();
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _password.Remask();
    }
}
