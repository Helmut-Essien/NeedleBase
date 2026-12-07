using NeedleBase.Mobile.Data.Sync;

namespace NeedleBase.Mobile.Helpers;

/// <summary>
/// After saving a customer or measurement: a short toast instead of an alert that needs a tap. Free shows its
/// "no backup" reminder once per phone (first save); after that it is always on the More tab (Save a copy).
/// </summary>
public static class SaveFeedback
{
    public const string FreeToast = "Saved on this phone";
    public const string SyncingToast = "Saved. Syncing now";
    public const string OfflineToast = "Saved on this device. It will sync when you're online";
    public const string FreeReminderTitle = "Saved on this phone";
    public const string FreeBackupReminder =
        "Free records stay on this phone only. NeedleBase doesn't back them up, so use Save a copy in More whenever you want your own copy.";
    public const string ReminderShownKey = "free_backup_reminder_shown";

    public static string ToastText(bool isFree, bool isOnline) =>
        isFree ? FreeToast : isOnline ? SyncingToast : OfflineToast;

    public static bool ShouldShowBackupReminder(bool isFree, bool alreadyShown) => isFree && !alreadyShown;

    public static Func<bool> IsOnline { get; set; } = () =>
    {
        try
        {
            return Connectivity.Current.NetworkAccess == NetworkAccess.Internet;
        }
        catch
        {
            return false;
        }
    };

    public static Func<bool> ReminderShown { get; set; } = () =>
    {
        try
        {
            return Preferences.Default.Get(ReminderShownKey, false);
        }
        catch
        {
            return false;
        }
    };

    public static Action MarkReminderShown { get; set; } = () =>
    {
        try
        {
            Preferences.Default.Set(ReminderShownKey, true);
        }
        catch
        {
            // Unit tests / no preferences store: the reminder may show again, which is harmless.
        }
    };

    /// <summary>Alerts shown here (replaceable in tests).</summary>
    public static Func<string, string, Task> Alert { get; set; } = (title, message) =>
        Shell.Current is null ? Task.CompletedTask : Shell.Current.DisplayAlertAsync(title, message, "OK");

    public static Func<string, Task> Toast { get; set; } = text => AppToast.ShowAsync(text);

    public static async Task ShowAsync()
    {
        var isFree = LocalFreeModeGate.IsActive;
        if (ShouldShowBackupReminder(isFree, ReminderShown()))
        {
            MarkReminderShown();
            await Alert(FreeReminderTitle, FreeBackupReminder);
            return;
        }

        await Toast(ToastText(isFree, IsOnline()));
    }
}
