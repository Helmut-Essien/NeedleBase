namespace NeedleBase.Mobile.Services.Updates;

/// <summary>
/// Heuristic metered vs unmetered for update downloads: Wi‑Fi/Ethernet = unmetered; cellular-only = metered.
/// </summary>
public static class UpdateNetwork
{
    public static bool IsOnline(IConnectivity connectivity) =>
        connectivity.NetworkAccess == NetworkAccess.Internet;

    /// <summary>True when online and at least one Wi‑Fi or Ethernet profile is present.</summary>
    public static bool IsUnmetered(IConnectivity connectivity)
    {
        if (!IsOnline(connectivity))
        {
            return false;
        }

        foreach (var profile in connectivity.ConnectionProfiles)
        {
            if (profile is ConnectionProfile.WiFi or ConnectionProfile.Ethernet)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Online but not unmetered (typically cellular).</summary>
    public static bool IsMetered(IConnectivity connectivity) =>
        IsOnline(connectivity) && !IsUnmetered(connectivity);
}
