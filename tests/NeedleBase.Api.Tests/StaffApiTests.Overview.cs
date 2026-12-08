using System.Net;
using System.Net.Http.Json;
using System.Text;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Licensing;
using NeedleBase.Application.Reports;
using NeedleBase.Application.Staff;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Api.Tests;

/// <summary>Staff S2–S4: Team overview Right now (+ Busy), permissions, Finished + CSV.</summary>
public sealed partial class StaffApiTests
{
    [Fact]
    public async Task Overview_now_counts_active_work_and_puts_unassigned_first()
    {
        var owner = await RegisterAsync("s2now");
        var (kofiId, _) = await AddMemberAsync(owner.Token, BusinessRole.Tailor);
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);

        await CreateOrderWithDueAsync(owner.Token, kofiId, today.AddDays(-2), quantity: 2);
        await CreateOrderWithDueAsync(owner.Token, kofiId, today.AddDays(3), quantity: 1);
        await CreateOrderWithDueAsync(owner.Token, null, today.AddDays(1), quantity: 3);

        using var response = await SendAsync(HttpMethod.Get, "/api/staff/overview/now", owner.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<StaffNowOverviewDto>(JsonOptions))!;
        Assert.False(dto.JustYou);
        Assert.Equal(StaffTeamRules.UnassignedName, dto.People[0].Name);
        Assert.Null(dto.People[0].UserId);
        Assert.Equal(1, dto.People[0].ActiveOrders);
        Assert.Equal(3, dto.People[0].Pieces);

        var kofi = Assert.Single(dto.People, p => p.UserId == kofiId);
        Assert.Equal(2, kofi.ActiveOrders);
        Assert.Equal(3, kofi.Pieces);
        Assert.Equal(1, kofi.Overdue);
        Assert.Equal(1, kofi.DueThisWeek);
        Assert.Equal(today.AddDays(-2), kofi.NextDue);

        Assert.Equal(StaffTeamRules.AveragePieces(dto.People), dto.AveragePieces);
        foreach (var p in dto.People)
        {
            Assert.Equal(StaffTeamRules.IsBusy(p.Pieces, dto.AveragePieces), p.IsBusy);
        }
    }

    [Fact]
    public async Task Overview_now_marks_busy_above_one_and_a_half_times_average()
    {
        var owner = await RegisterAsync("s4busy");
        var (kofiId, _) = await AddMemberAsync(owner.Token, BusinessRole.Tailor);
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);

        await CreateOrderWithDueAsync(owner.Token, kofiId, today.AddDays(2), quantity: 10);
        await CreateOrderWithDueAsync(owner.Token, null, today.AddDays(1), quantity: 2);

        using var response = await SendAsync(HttpMethod.Get, "/api/staff/overview/now", owner.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<StaffNowOverviewDto>(JsonOptions))!;
        Assert.False(dto.JustYou);
        // Unassigned 2 + Owner 0 + Kofi 10 → average 4; Busy when pieces > 6.
        Assert.Equal(4, dto.AveragePieces);
        var kofi = Assert.Single(dto.People, p => p.UserId == kofiId);
        Assert.Equal(10, kofi.Pieces);
        Assert.True(kofi.IsBusy);
        Assert.DoesNotContain(dto.People, p => p.UserId != kofiId && p.IsBusy);
    }

    [Fact]
    public async Task Overview_now_omits_deactivated_and_solo_is_just_you()
    {
        var owner = await RegisterAsync("s2solo");
        using (var solo = await SendAsync(HttpMethod.Get, "/api/staff/overview/now", owner.Token))
        {
            Assert.Equal(HttpStatusCode.OK, solo.StatusCode);
            var dto = (await solo.Content.ReadFromJsonAsync<StaffNowOverviewDto>(JsonOptions))!;
            Assert.True(dto.JustYou);
            Assert.Empty(dto.People);
        }

        var (leaverId, _) = await AddMemberAsync(owner.Token, BusinessRole.Tailor);
        await CreateOrderWithDueAsync(owner.Token, leaverId, null, quantity: 1);
        await AssertStatus(HttpStatusCode.OK, HttpMethod.Post, $"/api/staff/{leaverId}/deactivate", owner.Token);

        using var after = await SendAsync(HttpMethod.Get, "/api/staff/overview/now", owner.Token);
        var now = (await after.Content.ReadFromJsonAsync<StaffNowOverviewDto>(JsonOptions))!;
        Assert.DoesNotContain(now.People, p => p.UserId == leaverId);
        // Their open order is still assigned to them, so it is not Unassigned; solo owner with no other active staff → JustYou.
        Assert.True(now.JustYou);
    }

    [Fact]
    public async Task Overview_now_and_permissions_forbid_tailor_and_permissions_match_rules()
    {
        var owner = await RegisterAsync("s2perm");
        var (_, tailor) = await AddMemberAsync(owner.Token, BusinessRole.Tailor);
        var managerToken = (await AddMemberAsync(owner.Token, BusinessRole.Manager)).Tokens.AccessToken!;

        await AssertStatus(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/staff/overview/now", tailor.AccessToken!);
        await AssertStatus(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/staff/permissions", tailor.AccessToken!);

        using var ok = await SendAsync(HttpMethod.Get, "/api/staff/permissions", managerToken);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var dto = (await ok.Content.ReadFromJsonAsync<StaffPermissionsDto>(JsonOptions))!;
        var expected = StaffTeamRules.Permissions();
        Assert.Equal(expected.Rows.Count, dto.Rows.Count);
        for (var i = 0; i < expected.Rows.Count; i++)
        {
            Assert.Equal(expected.Rows[i].Action, dto.Rows[i].Action);
            Assert.Equal(expected.Rows[i].Owner, dto.Rows[i].Owner);
            Assert.Equal(expected.Rows[i].Manager, dto.Rows[i].Manager);
            Assert.Equal(expected.Rows[i].Tailor, dto.Rows[i].Tailor);
        }

        Assert.Contains(dto.Rows, r => r.Action == "Invite people and change roles" && r.Owner && !r.Manager && !r.Tailor);
        Assert.Contains(dto.Rows, r => r.Action == "See and record payments" && r.Owner && r.Manager && !r.Tailor);
    }

    [Fact]
    public async Task Overview_finished_credits_ready_by_and_labels_former_staff()
    {
        var owner = await RegisterAsync("s3fin");
        var (kofiId, _) = await AddMemberAsync(owner.Token, BusinessRole.Tailor);
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        var due = today.AddDays(7);

        var onTimeId = await CreateOrderWithDueAsync(owner.Token, kofiId, due, quantity: 2);
        var lateId = await CreateOrderWithDueAsync(owner.Token, kofiId, today.AddDays(-1), quantity: 1);
        Assert.Equal(HttpStatusCode.OK, await SetStatusAsync(owner.Token, onTimeId, OrderStatus.Ready));
        Assert.Equal(HttpStatusCode.OK, await SetStatusAsync(owner.Token, lateId, OrderStatus.Ready));
        Assert.Equal(HttpStatusCode.OK, await SetStatusAsync(owner.Token, onTimeId, OrderStatus.Collected));

        await AssertStatus(HttpStatusCode.OK, HttpMethod.Post, $"/api/staff/{kofiId}/deactivate", owner.Token);

        var from = FilterDates.Format(ReportRules.FirstOfMonth(today));
        var to = FilterDates.Format(today);
        using var response = await SendAsync(HttpMethod.Get, $"/api/staff/overview/finished?from={from}&to={to}", owner.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<StaffFinishedOverviewDto>(JsonOptions))!;
        var kofi = Assert.Single(dto.People, p => p.UserId == kofiId);
        Assert.True(kofi.IsFormer);
        Assert.Equal(2, kofi.Ready);
        Assert.Equal(1, kofi.Collected);
        Assert.Equal(3, kofi.Pieces);
        Assert.Equal(1, kofi.OnTimeCount);
        Assert.Equal(2, kofi.OnTimeEligible);
        Assert.NotNull(dto.FiguresStartDate);
    }

    [Fact]
    public async Task Overview_finished_forbids_starter_and_tailor_and_csv_lists_former_label()
    {
        var owner = await RegisterAsync("s3csv");
        var (kofiId, tailor) = await AddMemberAsync(owner.Token, BusinessRole.Tailor);
        var today = BusinessTime.Today(DateTimeOffset.UtcNow);
        var orderId = await CreateOrderWithDueAsync(owner.Token, kofiId, today.AddDays(3), quantity: 1);
        Assert.Equal(HttpStatusCode.OK, await SetStatusAsync(owner.Token, orderId, OrderStatus.Ready));

        await AssertStatus(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/staff/overview/finished", tailor.AccessToken!);

        await AssertStatus(HttpStatusCode.OK, HttpMethod.Post, $"/api/staff/{kofiId}/deactivate", owner.Token);

        await SetPlanAsync(owner.BusinessId, PlanCodes.Starter);
        using (var starter = await SendAsync(HttpMethod.Get, "/api/staff/overview/finished", owner.Token))
        {
            Assert.Equal(HttpStatusCode.Forbidden, starter.StatusCode);
            Assert.Equal(OfficeToolsRules.NotAllowedCode, await CodeAsync(starter));
        }

        await SetPlanAsync(owner.BusinessId, PlanCodes.Workshop);
        var from = FilterDates.Format(ReportRules.FirstOfMonth(today));
        var to = FilterDates.Format(today);
        using var csv = await SendAsync(HttpMethod.Get, $"/api/staff/overview/finished.csv?from={from}&to={to}", owner.Token);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        var text = Encoding.UTF8.GetString(await csv.Content.ReadAsByteArrayAsync());
        Assert.Contains("Person,Ready,Collected,Pieces,On time,Average days", text);
        Assert.Contains(StaffTeamRules.FormerLabel, text);
        Assert.Contains("100%", text);
    }

    [Fact]
    public async Task Overview_finished_rejects_a_range_longer_than_12_months()
    {
        var owner = await RegisterAsync("s3rng");
        using var response = await SendAsync(
            HttpMethod.Get,
            "/api/staff/overview/finished?from=2024-01-01&to=2025-02-01",
            owner.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(StaffTeamRules.RangeInvalidCode, await CodeAsync(response));
    }

    [Fact]
    public async Task Overview_finished_rejects_malformed_dates()
    {
        var owner = await RegisterAsync("s3bad");
        using var response = await SendAsync(
            HttpMethod.Get,
            "/api/staff/overview/finished?from=not-a-date&to=2026-12-01",
            owner.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(StaffTeamRules.RangeInvalidCode, await CodeAsync(response));
    }

    private async Task<string> CreateOrderWithDueAsync(string token, string? assignee, DateOnly? due, int quantity)
    {
        var phone = "+23324" + Random.Shared.Next(1000000, 9999999).ToString();
        using var customerResponse = await SendAsync(HttpMethod.Post, "/api/customers", token,
            new CreateCustomerRequest("Efua Mensah", phone, null, null));
        Assert.Equal(HttpStatusCode.Created, customerResponse.StatusCode);
        var customer = (await customerResponse.Content.ReadFromJsonAsync<CustomerDetailDto>(JsonOptions))!;
        var unit = 100m;
        using var response = await SendAsync(HttpMethod.Post, "/api/orders", token, new CreateOrderRequest
        {
            CustomerId = customer.Id,
            TotalAmount = unit * quantity,
            AssignedToUserId = assignee,
            DueDate = due,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Dress,
                    Quantity = quantity,
                    UnitPrice = unit,
                    Unit = MeasurementUnit.Centimetres,
                    MeasurementFields = new Dictionary<string, decimal?>()
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<OrderDetailDto>(JsonOptions))!;
        return created.Id;
    }
}
