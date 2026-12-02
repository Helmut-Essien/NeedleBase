using NeedleBase.Application.Common;
using NeedleBase.Domain.Common;

namespace NeedleBase.Web.Services;

/// <summary>
/// Hidden client ids for create forms (web-plan WC1). A form mints one id when first shown and posts it back in a
/// hidden field, so a double click, a refresh or a retry after a timeout replays the same create and the Api
/// returns the row already saved instead of making a second one. A new id is minted only after a successful save
/// ("Record another") or when the posted one is missing or unusable.
/// </summary>
public static class ClientIds
{
    /// <summary>A fresh client id for a new form.</summary>
    public static string New() => IdGenerator.NewId();

    /// <summary>True when a posted id can be sent as-is (present and within the Api's length limit).</summary>
    public static bool IsUsable(string? id) =>
        !string.IsNullOrWhiteSpace(id) && id.Trim().Length <= FieldLimits.Id;

    /// <summary>Keeps a posted id (double submit / validation re-render); mints one only when unusable.</summary>
    public static string KeepOrNew(string? posted) => IsUsable(posted) ? posted!.Trim() : New();
}
