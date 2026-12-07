using System.Globalization;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Production;

/// <summary>One open order the calendar can place on a day. Already limited to the caller's own work when they are a Tailor.</summary>
public sealed record CalendarOrder(
    string OrderId,
    string DisplayRef,
    string CustomerName,
    string Status,
    DateOnly? DueDate,
    DateOnly? FittingDate,
    string? AssigneeName);

/// <summary>One open order counted on the workload. Pieces is the sum of line quantities (0 when the order has no lines).</summary>
public sealed record WorkloadOrder(string? AssignedToUserId, DateOnly? DueDate, int Pieces);

/// <summary>
/// Calendar days and workload counts (web-production P3–P4). Pure: the service loads indexed rows and calls this.
/// Dates are Accra calendar days (<see cref="NeedleBase.Application.Common.BusinessTime"/>); overdue means due before the Accra today the caller passes.
/// </summary>
public static class ProductionPlanner
{
    private static readonly CultureInfo Ghana = CultureInfo.GetCultureInfo("en-GH");

    public static string FormatDay(DateOnly day) => day.ToString("dd MMM yyyy", Ghana);

    public static string? Initials(string? name)
    {
        var parts = (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts[0].Length == 0)
        {
            return null;
        }

        var first = char.ToUpperInvariant(parts[0][0]);
        if (parts.Length == 1 || parts[1].Length == 0)
        {
            return first.ToString();
        }

        return string.Concat(first, char.ToUpperInvariant(parts[1][0]));
    }

    public static ProductionCalendarDto Calendar(DateOnly from, DateOnly to, DateOnly today, IReadOnlyList<CalendarOrder> orders)
    {
        var days = new List<ProductionCalendarDayDto>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var entries = new List<ProductionCalendarEntryDto>();
            foreach (var order in orders)
            {
                if (order.DueDate == day)
                {
                    entries.Add(Entry(order, ProductionRules.Due));
                }

                if (order.FittingDate == day)
                {
                    entries.Add(Entry(order, ProductionRules.Fitting));
                }

                if (day == today && order.DueDate is { } due && due < today)
                {
                    entries.Add(Entry(order, ProductionRules.Overdue));
                }
            }

            entries.Sort(static (a, b) =>
            {
                var byKind = Rank(a.Kind).CompareTo(Rank(b.Kind));
                return byKind != 0 ? byKind : string.CompareOrdinal(a.DisplayRef, b.DisplayRef);
            });
            days.Add(new ProductionCalendarDayDto(day, entries));
        }

        return new ProductionCalendarDto(from, to, today, days);
    }

    /// <summary>
    /// Active staff first (by name), then anyone else who still has open work, so a former member's
    /// orders stay visible. Unassigned is added by <see cref="Workload"/>.
    /// </summary>
    public static IReadOnlyList<(string UserId, string Name)> Roster(
        IReadOnlyList<(string UserId, string Name)> active,
        IReadOnlyList<WorkloadOrder> orders,
        IReadOnlyDictionary<string, string> names)
    {
        var list = active
            .Where(a => !string.IsNullOrEmpty(a.UserId))
            .GroupBy(a => a.UserId, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var known = new HashSet<string>(list.Select(a => a.UserId), StringComparer.Ordinal);
        var former = orders
            .Select(o => o.AssignedToUserId)
            .Where(id => !string.IsNullOrEmpty(id) && !known.Contains(id!))
            .Distinct(StringComparer.Ordinal)
            .Select(id => (UserId: id!, Name: names.TryGetValue(id!, out var name) && name.Length > 0 ? name : "Former team member"))
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase);
        return list.Concat(former).ToList();
    }

    public static ProductionWorkloadDto Workload(
        DateOnly from,
        int dayCount,
        DateOnly today,
        IReadOnlyList<(string UserId, string Name)> active,
        IReadOnlyList<WorkloadOrder> orders,
        IReadOnlyDictionary<string, string> names)
    {
        var dates = Enumerable.Range(0, dayCount).Select(from.AddDays).ToList();
        var roster = Roster(active, orders, names);
        var rows = roster.Select(person => Row(person.UserId, person.Name, dates, today, orders)).ToList();
        rows.Add(Row(null, "Unassigned", dates, today, orders));
        return new ProductionWorkloadDto(from, dayCount, ProductionRules.ComfortPieces, rows);
    }

    private static ProductionWorkloadRowDto Row(
        string? userId,
        string name,
        IReadOnlyList<DateOnly> dates,
        DateOnly today,
        IReadOnlyList<WorkloadOrder> orders)
    {
        var mine = orders.Where(o => userId is null
            ? string.IsNullOrEmpty(o.AssignedToUserId)
            : string.Equals(o.AssignedToUserId, userId, StringComparison.Ordinal)).ToList();
        var cells = dates.Select(day =>
        {
            var due = mine.Where(o => o.DueDate == day).ToList();
            var pieces = due.Sum(o => o.Pieces);
            return new ProductionWorkloadCellDto(day, due.Count, pieces, pieces > ProductionRules.ComfortPieces);
        }).ToList();
        var overdue = mine.Where(o => o.DueDate is { } due && due < today).ToList();
        return new ProductionWorkloadRowDto(userId, name, cells, overdue.Count, overdue.Sum(o => o.Pieces));
    }

    private static ProductionCalendarEntryDto Entry(CalendarOrder order, string kind)
    {
        var first = PersonName.FirstName(order.CustomerName) ?? "Customer";
        var assignee = string.IsNullOrWhiteSpace(order.AssigneeName) ? null : order.AssigneeName.Trim();
        var when = kind switch
        {
            ProductionRules.Fitting => order.FittingDate is { } fitting ? $"fitting {FormatDay(fitting)}" : "fitting",
            ProductionRules.Overdue => order.DueDate is { } due ? $"overdue, due {FormatDay(due)}" : "overdue",
            _ => order.DueDate is { } due ? $"due {FormatDay(due)}" : "no due date"
        };
        var who = assignee is null ? "unassigned" : $"assigned to {assignee}";
        var label = $"Order {order.DisplayRef}, {first}, {when}, {OrderStatus.DisplayName(order.Status)}, {who}";
        return new ProductionCalendarEntryDto(
            order.OrderId,
            order.DisplayRef,
            first,
            order.Status,
            kind,
            Initials(assignee),
            label);
    }

    private static int Rank(string kind) => kind switch
    {
        ProductionRules.Overdue => 0,
        ProductionRules.Due => 1,
        _ => 2
    };
}

/// <summary>Builds a <see cref="JobSheetDto"/> from order fields. Measurements use the same labels as the order screen.</summary>
public static class JobSheetModel
{
    public static JobSheetDto Create(
        string orderId,
        string displayRef,
        string? customerName,
        DateOnly? due,
        DateOnly? fitting,
        string? orderNotes,
        IReadOnlyList<JobSheetLineInput> lines)
    {
        return new JobSheetDto(
            orderId,
            displayRef,
            PersonName.FirstName(customerName) ?? "Customer",
            due is { } dueDay ? "Due " + ProductionPlanner.FormatDay(dueDay) : null,
            fitting is { } fittingDay ? "Fitting " + ProductionPlanner.FormatDay(fittingDay) : null,
            string.IsNullOrWhiteSpace(orderNotes) ? null : orderNotes.Trim(),
            lines.Select(ToLine).ToList());
    }

    private static JobSheetLineDto ToLine(JobSheetLineInput line)
    {
        var fields = line.Fields ?? new Dictionary<string, decimal?>();
        var display = new OrderLineDto("line", line.GarmentTemplate, line.Quantity, 0m, 0m, null, line.Unit, fields, null, 0);
        return new JobSheetLineDto(
            display.GarmentDisplay,
            line.Quantity,
            line.Unit,
            string.IsNullOrWhiteSpace(line.Notes) ? null : line.Notes.Trim(),
            display.MeasurementValues.Select(v => $"{v.Label}: {v.Value}").ToList());
    }
}

public sealed record JobSheetLineInput(
    string GarmentTemplate,
    int Quantity,
    string Unit,
    string? Notes,
    IReadOnlyDictionary<string, decimal?>? Fields);
