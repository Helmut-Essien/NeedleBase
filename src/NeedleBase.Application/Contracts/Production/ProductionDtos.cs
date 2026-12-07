namespace NeedleBase.Application.Contracts.Production;

/// <summary>
/// One Accra day on the production calendar (web-production P3). Entries are already split into
/// due, fitting and overdue so the page never has to re-bucket them.
/// </summary>
public sealed record ProductionCalendarDto(
    DateOnly From,
    DateOnly To,
    DateOnly Today,
    IReadOnlyList<ProductionCalendarDayDto> Days);

public sealed record ProductionCalendarDayDto(DateOnly Date, IReadOnlyList<ProductionCalendarEntryDto> Entries);

/// <summary>
/// <see cref="Kind"/> is <c>due</c>, <c>fitting</c> or <c>overdue</c>. <see cref="Label"/> is the full
/// sentence for the link (colour is never the only signal).
/// </summary>
public sealed record ProductionCalendarEntryDto(
    string OrderId,
    string DisplayRef,
    string CustomerFirstName,
    string Status,
    string Kind,
    string? AssigneeInitials,
    string Label);

/// <summary>
/// Next few days of open work (web-production P4). One row per person, then Unassigned.
/// <see cref="ComfortPieces"/> is the fixed "Busy" line (more pieces than this on a day).
/// </summary>
public sealed record ProductionWorkloadDto(
    DateOnly From,
    int Days,
    int ComfortPieces,
    IReadOnlyList<ProductionWorkloadRowDto> Rows);

public sealed record ProductionWorkloadRowDto(
    string? UserId,
    string Name,
    IReadOnlyList<ProductionWorkloadCellDto> Cells,
    int OverdueOrders,
    int OverduePieces);

public sealed record ProductionWorkloadCellDto(DateOnly Date, int Orders, int Pieces, bool Busy)
{
    public string Text
    {
        get
        {
            if (Orders == 0 && Pieces == 0)
            {
                return "—";
            }

            var orders = Orders == 1 ? "1 order" : $"{Orders} orders";
            var pieces = Pieces == 1 ? "1 piece" : $"{Pieces} pieces";
            return Busy ? $"{orders} · {pieces} · Busy" : $"{orders} · {pieces}";
        }
    }
}

/// <summary>
/// One order's job sheet (web-production P5). There is no phone and no money on this type, so the
/// print page and the PDF cannot show either even if a later edit forgets to hide a field.
/// </summary>
public sealed record JobSheetDto(
    string OrderId,
    string DisplayRef,
    string CustomerFirstName,
    string? DueDisplay,
    string? FittingDisplay,
    string? OrderNotes,
    IReadOnlyList<JobSheetLineDto> Lines);

public sealed record JobSheetLineDto(
    string Garment,
    int Quantity,
    string Unit,
    string? Notes,
    IReadOnlyList<string> Measurements);
