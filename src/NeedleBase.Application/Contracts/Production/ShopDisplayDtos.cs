using System.ComponentModel.DataAnnotations;
using System.Globalization;
using NeedleBase.Application.Common;
using NeedleBase.Domain.Entities;

namespace NeedleBase.Application.Contracts.Production;

/// <summary>Active shop-display link metadata (never includes the secret).</summary>
public sealed record DisplayTokenDto(
    string Id,
    string Name,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastUsedAtUtc)
{
    public string CreatedDisplay => BusinessTime.ToLocal(CreatedAtUtc).ToString("dd MMM yyyy", Ghana);
    public string LastUsedDisplay => LastUsedAtUtc is { } at
        ? BusinessTime.ToLocal(at).ToString("dd MMM yyyy, HH:mm", Ghana)
        : "Not opened yet";

    private static readonly CultureInfo Ghana = CultureInfo.GetCultureInfo("en-GH");
}

/// <summary>Create response: plaintext <see cref="Token"/> is shown once.</summary>
public sealed record DisplayTokenCreatedDto(
    string Id,
    string Name,
    string Token,
    string UrlPath,
    DateTimeOffset CreatedAtUtc);

public sealed class CreateDisplayTokenRequest
{
    [MaxLength(DisplayToken.NameMax)]
    public string? Name { get; set; }
}

/// <summary>One row on the TV board (no money, no phone, first name only).</summary>
public sealed record ShopDisplayOrderDto(
    string DisplayRef,
    string CustomerFirstName,
    DateOnly? DueDate)
{
    public string DueDateDisplay => DueDate is { } d
        ? d.ToString("dd MMM", CultureInfo.GetCultureInfo("en-GH"))
        : "";
}

/// <summary>Board payload for <c>GET api/production/display</c>.</summary>
public sealed record ShopDisplayBoardDto(
    string ShopName,
    DateOnly Today,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<ShopDisplayOrderDto> DueToday,
    int DueTodayTotal,
    bool DueTodayTruncated,
    IReadOnlyList<ShopDisplayOrderDto> Overdue,
    int OverdueTotal,
    bool OverdueTruncated,
    IReadOnlyList<ShopDisplayOrderDto> Ready,
    int ReadyTotal,
    bool ReadyTruncated)
{
    public string UpdatedDisplay =>
        BusinessTime.ToLocal(UpdatedAtUtc).ToString("HH:mm", CultureInfo.GetCultureInfo("en-GH"));

    public bool IsEmpty => DueTodayTotal == 0 && OverdueTotal == 0 && ReadyTotal == 0;
}
