using NeedleBase.Application.Licensing;

namespace NeedleBase.Application.Abstractions;

/// <summary>Plan gates used by Api feature endpoints (web-plan D3).</summary>
public static class PlanAccessExtensions
{
    public static async Task<bool> HasOfficeToolsAsync(
        this IPlanAccess plans,
        string businessId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plans);
        return OfficeToolsRules.HasOfficeTools(await plans.GetEntitlementsAsync(businessId, cancellationToken).ConfigureAwait(false));
    }

    public static async Task<bool> HasShopDisplayAsync(
        this IPlanAccess plans,
        string businessId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plans);
        return OfficeToolsRules.HasShopDisplay(await plans.GetEntitlementsAsync(businessId, cancellationToken).ConfigureAwait(false));
    }
}
