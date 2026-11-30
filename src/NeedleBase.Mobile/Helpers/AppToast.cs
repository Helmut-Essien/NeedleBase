using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;

namespace NeedleBase.Mobile.Helpers;

/// <summary>Non-blocking message at the bottom of the screen (no-op in unit tests, where there is no Shell).</summary>
public static class AppToast
{
    public static async Task ShowAsync(string text, bool longer = false)
    {
        if (Shell.Current is null)
        {
            return;
        }

        try
        {
            await Toast.Make(text, longer ? ToastDuration.Long : ToastDuration.Short, 14).Show();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Toast failed: {ex.Message}");
        }
    }
}
