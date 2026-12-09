using System.Security.Cryptography;
using System.Text;

namespace NeedleBase.Mobile.Services.Updates;

/// <summary>Stable install id + percentage rollout for optional sideload updates.</summary>
public static class UpdateRollout
{
    public const string InstallIdKey = "updates.install_id";

    /// <summary>Creates or returns a persistent install GUID (preferences).</summary>
    public static string GetOrCreateInstallId(IPreferences preferences)
    {
        var existing = preferences.Get(InstallIdKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(existing))
        {
            return existing;
        }

        var id = Guid.NewGuid().ToString("N");
        preferences.Set(InstallIdKey, id);
        return id;
    }

    /// <summary>
    /// Optional updates: true when <paramref name="rolloutPercent"/> is 100 or the install hashes into the cohort.
    /// Required updates should not call this (always offered).
    /// </summary>
    public static bool IsEligible(string installId, int versionCode, int rolloutPercent)
    {
        if (rolloutPercent >= 100)
        {
            return true;
        }

        if (rolloutPercent <= 0)
        {
            return false;
        }

        var bucket = Bucket(installId, versionCode);
        return bucket < rolloutPercent;
    }

    /// <summary>0..99 stable bucket for this install + versionCode.</summary>
    public static int Bucket(string installId, int versionCode)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(installId + ":" + versionCode.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        // First two bytes → 0..65535, then mod 100 for an even-ish spread.
        var value = (bytes[0] << 8) | bytes[1];
        return value % 100;
    }
}
