using NeedleBase.Application.Common;
using NeedleBase.Domain.Common;

namespace NeedleBase.Application.Customers;

/// <summary>
/// Regulars and "not seen lately" (web-customers-plan C3). The page and the CSV need office tools
/// and an owner or manager. The Regular tag on the list does not: it uses <see cref="RegularOrders"/> only.
/// </summary>
public static class CustomerInsightRules
{
    public const string Regulars = "regulars";
    public const string Lapsed = "lapsed";
    public const int RegularOrders = 3;
    public const int WindowMonths = 12;
    public const int DefaultDays = 90;

    public static readonly int[] DayChoices = [90, 180, 365];

    public const string ForbiddenCode = "INSIGHTS_FORBIDDEN";
    public const string ForbiddenMessage = "Only the owner or a manager can see regulars.";

    public const string EmptyRegulars = "No regulars yet — customers with 3 or more orders in a year show here.";

    public static readonly string[] CsvHeaders = ["Name", "Phone", "Orders", "Spent", "Last visit"];

    public static string EmptyLapsed(int days) => $"Everyone has been back in the last {days} days.";

    /// <summary>Blank means regulars. Anything else that is not regulars or lapsed is refused.</summary>
    public static bool TryKind(string? kind, out string normalized)
    {
        if (string.IsNullOrWhiteSpace(kind))
        {
            normalized = Regulars;
            return true;
        }

        normalized = kind.Trim().ToLowerInvariant() switch
        {
            "regulars" => Regulars,
            "lapsed" => Lapsed,
            _ => string.Empty
        };
        return normalized.Length > 0;
    }

    /// <summary>A missing value is 90 days. Any other number is refused (the page sends only 90, 180 or 365).</summary>
    public static bool TryDays(int? days, out int normalized)
    {
        if (days is null)
        {
            normalized = DefaultDays;
            return true;
        }

        if (Array.IndexOf(DayChoices, days.Value) >= 0)
        {
            normalized = days.Value;
            return true;
        }

        normalized = 0;
        return false;
    }

    /// <summary>Start of the Accra day 12 months ago. An order at this instant still counts.</summary>
    public static DateTimeOffset RegularWindowStart(DateOnly today) =>
        BusinessTime.StartOfDayUtc(today.AddMonths(-WindowMonths));

    /// <summary>Start of the Accra day N days ago. A visit at this instant has been back, so it is not lapsed.</summary>
    public static DateTimeOffset LapsedBefore(DateOnly today, int days) =>
        BusinessTime.StartOfDayUtc(today.AddDays(-days));

    /// <summary>
    /// The "We miss you" draft. No first name starts "Hello, this is {Shop}."
    /// A blank shop name is NeedleBase.
    /// </summary>
    public static string MissYou(string? firstName, string? shop)
    {
        var place = string.IsNullOrWhiteSpace(shop) ? "NeedleBase" : shop.Trim();
        var hello = string.IsNullOrWhiteSpace(firstName) ? "Hello" : $"Hello {firstName.Trim()}";
        var text = $"{hello}, this is {place}. It's been a while — we'd love to make something for you again. Come and see our new styles. Thank you.";
        return TextCut.Max(text, NeedleBase.Application.WhatsApp.WhatsAppLinks.MaxText);
    }

    public static string FileSlug(string kind) => kind == Lapsed ? "not-seen-lately" : "regulars";

    /// <summary>
    /// Who belongs on the list, already sorted.
    /// Regulars: <see cref="RegularOrders"/> or more in the window, highest lifetime spend first.
    /// Not seen lately: a last visit strictly before the cutoff, and at least one order that is not cancelled, oldest visit first.
    /// </summary>
    public static List<CustomerInsightPick> Select(
        string kind,
        DateTimeOffset? lapsedBefore,
        IReadOnlyList<CustomerInsightInput> people)
    {
        var lapsed = kind == Lapsed;
        IEnumerable<CustomerInsightInput> matched = lapsed
            ? people.Where(p => p.LifetimeOrders >= 1 && p.LastVisit is { } at && lapsedBefore is { } cut && at < cut)
            : people.Where(p => p.RecentOrders >= RegularOrders);

        matched = lapsed
            ? matched
                .OrderBy(p => p.LastVisit)
                .ThenBy(p => p.Name, StringComparer.Ordinal)
                .ThenBy(p => p.Id, StringComparer.Ordinal)
            : matched
                .OrderByDescending(p => p.Spend)
                .ThenBy(p => p.Name, StringComparer.Ordinal)
                .ThenBy(p => p.Id, StringComparer.Ordinal);

        return matched
            .Select(p => new CustomerInsightPick(
                p.Id,
                p.Name,
                p.Phone,
                lapsed ? p.LifetimeOrders : p.RecentOrders,
                p.Spend,
                p.LastVisit))
            .ToList();
    }
}

/// <summary>One customer after the grouped order and payment queries, before the list is filtered.</summary>
public sealed record CustomerInsightInput(
    string Id,
    string Name,
    string Phone,
    int RecentOrders,
    int LifetimeOrders,
    DateTimeOffset? LastVisit,
    decimal Spend);

/// <summary>One customer chosen for the insights list. <see cref="OrderCount"/> is the 12-month count for regulars, and the lifetime count for not seen lately.</summary>
public sealed record CustomerInsightPick(
    string Id,
    string Name,
    string Phone,
    int OrderCount,
    decimal Spend,
    DateTimeOffset? LastVisit);
