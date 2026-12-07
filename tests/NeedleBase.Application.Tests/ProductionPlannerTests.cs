using System.Reflection;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Production;
using NeedleBase.TestSupport;

namespace NeedleBase.Application.Tests;

/// <summary>Calendar days, workload counts and job-sheet content (web-production P3–P5).</summary>
public class ProductionPlannerTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    [Fact]
    public void Due_today_is_not_overdue_and_uses_the_accra_day()
    {
        var today = BusinessTime.Today(new DateTimeOffset(2026, 12, 7, 23, 30, 0, TimeSpan.Zero));
        var calendar = ProductionPlanner.Calendar(today, today, today,
            [new CalendarOrder("o1", "ABCD1234", "Efua Mensah", "Sewing", today, null, "Kofi Mensah")]);

        var entry = Assert.Single(Assert.Single(calendar.Days).Entries);
        Assert.Equal(ProductionRules.Due, entry.Kind);
        Assert.Equal("Efua", entry.CustomerFirstName);
        Assert.Equal("KM", entry.AssigneeInitials);
        Assert.Equal("Order ABCD1234, Efua, due 07 Dec 2026, Sewing, assigned to Kofi Mensah", entry.Label);
    }

    [Fact]
    public void Overdue_lands_on_today_and_a_same_day_fitting_is_a_second_entry()
    {
        var yesterday = Today.AddDays(-1);
        var calendar = ProductionPlanner.Calendar(yesterday, Today, Today,
        [
            new CalendarOrder("o1", "AAAA1111", "Efua Mensah", "Sewing", yesterday, Today, "Kofi")
        ]);

        var dueDay = calendar.Days[0];
        Assert.Equal(ProductionRules.Due, Assert.Single(dueDay.Entries).Kind);
        Assert.Equal([ProductionRules.Overdue, ProductionRules.Fitting], calendar.Days[1].Entries.Select(e => e.Kind).ToArray());
    }

    [Fact]
    public void Busy_starts_above_five_pieces_and_unassigned_is_last()
    {
        var orders = new WorkloadOrder[]
        {
            new("u1", Today, 5),
            new("u2", Today, 6),
            new(null, Today, 1),
            new("gone", Today, 3),
            new("u1", Today.AddDays(-1), 2)
        };
        var workload = ProductionPlanner.Workload(Today, 7, Today, [("u2", "Ama"), ("u1", "Kofi")], orders, new Dictionary<string, string>());

        Assert.Equal(["Ama", "Kofi", "Former team member", "Unassigned"], workload.Rows.Select(r => r.Name).ToArray());
        Assert.Equal(5, workload.ComfortPieces);
        var kofi = workload.Rows[1];
        Assert.False(kofi.Cells[0].Busy);
        Assert.Equal(5, kofi.Cells[0].Pieces);
        Assert.Equal(1, kofi.OverdueOrders);
        Assert.True(workload.Rows[0].Cells[0].Busy);
        Assert.Equal(6, workload.Rows[0].Cells[0].Pieces);
        var former = workload.Rows[2];
        Assert.Equal(3, former.Cells[0].Pieces);
        Assert.Equal(1, workload.Rows[3].Cells[0].Orders);
        Assert.Equal("1 order · 1 piece", workload.Rows[3].Cells[0].Text);
        Assert.Contains("Busy", workload.Rows[0].Cells[0].Text);
    }

    [Fact]
    public void Job_sheet_has_the_first_name_and_measurements_and_no_phone_or_money()
    {
        foreach (var type in new[] { typeof(JobSheetDto), typeof(JobSheetLineDto) })
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                Assert.DoesNotContain("phone", property.Name, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("amount", property.Name, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("total", property.Name, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("price", property.Name, StringComparison.OrdinalIgnoreCase);
            }
        }

        var sheet = JobSheetModel.Create(
            "o1", "ABCD1234", "Efua Mensah", Today, Today.AddDays(1), "Rush",
            [new JobSheetLineInput("dress", 2, "cm", "Leave a hem", new Dictionary<string, decimal?> { ["bust"] = 92 })]);
        Assert.Equal("Efua", sheet.CustomerFirstName);
        Assert.Equal("Due 07 Dec 2026", sheet.DueDisplay);
        Assert.Equal("Fitting 08 Dec 2026", sheet.FittingDisplay);
        Assert.Equal(["Bust: 92 cm"], sheet.Lines[0].Measurements);
        Assert.Equal("Dress", sheet.Lines[0].Garment);

        var text = PdfText.Extract(JobSheetPdf.Build("Ama Stitches", [sheet], truncated: false));
        Assert.Contains("Job sheet · Order #ABCD1234", text);
        Assert.Contains("Customer: Efua", text);
        Assert.Contains("Bust: 92 cm", text);
        Assert.Contains("Measurements (cm)", text);
        Assert.Contains("Notes", text);
        Assert.DoesNotContain("GH₵", text);
        Assert.DoesNotContain("233", text);
        Assert.DoesNotContain("Mensah", text);
    }
}
