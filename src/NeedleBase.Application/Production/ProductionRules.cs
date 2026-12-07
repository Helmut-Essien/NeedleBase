namespace NeedleBase.Application.Production;

/// <summary>Shared limits and copy for the production calendar, workload and job sheets (web-production P1–P5).</summary>
public static class ProductionRules
{
    public const int MaxSpanDays = 62;
    public const int MaxWorkloadDays = 14;
    public const int DefaultWorkloadDays = 7;
    public const int ComfortPieces = 5;
    public const int MaxJobSheets = 50;

    public const string Due = "due";
    public const string Fitting = "fitting";
    public const string Overdue = "overdue";

    public const string WorkloadForbiddenCode = "WORKLOAD_FORBIDDEN";
    public const string WorkloadForbiddenMessage = "Only the owner or a manager can see the workload.";

    public const string RangeInvalidMessage = "Choose a range of 62 days or less.";
    public const string WorkloadDaysMessage = "Choose 1 to 14 days.";
    public const string TooManySheetsMessage = "Choose up to 50 orders.";
    public const string NoSheetsMessage = "Nothing is due this week.";
    public const string ChooseOrderMessage = "Choose an order.";

    public const string UpsellTitle = "Calendar, workload and job sheets come with the Workshop plan.";

    public const string ShowingFirst = "Showing the first 50 orders.";
}