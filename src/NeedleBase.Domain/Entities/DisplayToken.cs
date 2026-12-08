namespace NeedleBase.Domain.Entities;

/// <summary>
/// Long-lived shop-display link (web-production P6). Server-only: not synced. Only a SHA-256 hash of the
/// secret is stored; the plaintext is shown once when created.
/// </summary>
public sealed class DisplayToken : Entity, IBusinessScoped
{
    public const int NameMax = 40;
    public const int TokenHashMax = 64;
    public const int MaxActivePerShop = 5;
    public const string DefaultName = "Shop TV";

    public string BusinessId { get; private set; } = string.Empty;
    public string Name { get; private set; } = DefaultName;
    public string TokenHash { get; private set; } = string.Empty;
    public string CreatedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? LastUsedAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }

    private DisplayToken()
    {
    }

    public bool IsActive => RevokedAtUtc is null;

    public static DisplayToken Create(
        string id,
        string businessId,
        string name,
        string tokenHash,
        string createdByUserId,
        DateTimeOffset utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(businessId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdByUserId);
        if (tokenHash.Length > TokenHashMax)
        {
            throw new ArgumentException("Token hash is too long.", nameof(tokenHash));
        }

        var trimmed = string.IsNullOrWhiteSpace(name) ? DefaultName : name.Trim();
        if (trimmed.Length > NameMax)
        {
            throw new ArgumentException($"Name can be at most {NameMax} characters.", nameof(name));
        }

        return new DisplayToken
        {
            Id = id,
            BusinessId = businessId,
            Name = trimmed,
            TokenHash = tokenHash,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = utcNow
        };
    }

    public void Touch(DateTimeOffset utcNow) => LastUsedAtUtc = utcNow;

    /// <summary>One-way; a second revoke keeps the first time.</summary>
    public void Revoke(DateTimeOffset utcNow) => RevokedAtUtc ??= utcNow;
}
