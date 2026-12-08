using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Contracts.Licensing;
using NeedleBase.Domain.Common;
using NeedleBase.Web.Pages.Customers;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Tests;

/// <summary>WC2: New/Edit customer forms + the minimal customer page (FakeApi, no network).</summary>
public class CustomerFormTests
{
    private static NewModel NewPage(FakeApi api, string role = "Owner") => Pages.With(new NewModel(api), role, "/Customers/New");

    private static EditModel EditPage(FakeApi api, string role = "Owner") =>
        Pages.With(new EditModel(api) { Id = "c1" }, role, "/Customers/Edit/c1");

    [Fact]
    public async Task New_get_mints_a_client_id_and_shows_the_form()
    {
        var page = NewPage(new FakeApi());
        await page.OnGetAsync(default);
        Assert.True(ClientIds.IsUsable(page.ClientId));
        Assert.True(page.ShowForm);
    }

    [Fact]
    public async Task New_post_saves_with_the_kept_client_id_and_opens_the_customer()
    {
        var api = new FakeApi();
        var page = NewPage(api);
        page.ClientId = "fixed-client-id";
        page.Name = "Efua Mensah";
        page.Phone = "024 555 0123";

        var result = await page.OnPostAsync(default);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/Customers/Details/fixed-client-id", redirect.Url);
        var saved = Assert.Single(api.CreatedCustomers);
        Assert.Equal("fixed-client-id", saved.Id);
        Assert.Equal("Efua Mensah", saved.Name);
    }

    [Fact]
    public async Task New_post_duplicate_number_warns_then_save_anyway_saves()
    {
        var api = new FakeApi();
        api.PhoneMatches = (_, _) => ApiResult<IReadOnlyList<NeedleBase.Application.Contracts.Customers.CustomerListItemDto>>.Ok(
            [Data.CustomerItem("c9", "Ama Serwaa")]);
        var page = NewPage(api);
        page.Name = "Efua Mensah";
        page.Phone = "024 555 0123";

        var first = await page.OnPostAsync(default);
        Assert.IsType<PageResult>(first);
        Assert.Empty(api.CreatedCustomers);
        var match = Assert.Single(page.Duplicates);
        Assert.Equal("Ama Serwaa", match.Name);

        page.SaveAnyway = true;
        var second = await page.OnPostAsync(default);
        Assert.IsType<RedirectResult>(second);
        Assert.Single(api.CreatedCustomers);
    }

    [Fact]
    public async Task New_post_invalid_phone_uses_the_shared_wording_and_saves_nothing()
    {
        var api = new FakeApi();
        var page = NewPage(api);
        page.Name = "Efua Mensah";
        page.Phone = "abc";

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal(PhoneNumbers.FormatMessage, page.PhoneError);
        Assert.Empty(api.CreatedCustomers);
    }

    [Fact]
    public async Task New_post_records_ticked_consents_after_the_save()
    {
        var api = new FakeApi();
        var page = NewPage(api);
        page.Name = "Efua Mensah";
        page.Phone = "024 555 0123";
        page.EmailOptIn = true;
        page.WhatsAppOptIn = true;

        await page.OnPostAsync(default);

        Assert.Contains(api.EmailConsentChanges, c => c is { OptedIn: true });
        Assert.Contains(api.ConsentChanges, c => c is { OptedIn: true });
    }

    [Fact]
    public async Task New_post_read_only_shop_blocks_and_saves_nothing()
    {
        var api = new FakeApi();
        api.Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(new SubscriptionStatusDto { IsReadOnly = true });
        var page = NewPage(api);
        page.Name = "Efua Mensah";
        page.Phone = "024 555 0123";

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.False(page.ShowForm);
        Assert.NotNull(page.BlockedMessage);
        Assert.Empty(api.CreatedCustomers);
    }

    [Fact]
    public async Task New_post_offline_keeps_the_input_and_says_nothing_was_saved()
    {
        var api = new FakeApi();
        api.CreateCustomer = _ => ApiResult<NeedleBase.Application.Contracts.Customers.CustomerDetailDto>.Offline();
        var page = NewPage(api);
        page.Name = "Efua Mensah";
        page.Phone = "024 555 0123";

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal(CustomerFormModel.OfflineFormMessage, page.FormError);
        Assert.Equal("Efua Mensah", page.Name);
    }

    [Fact]
    public async Task Edit_get_prefills_and_carries_the_saved_stamp()
    {
        var page = EditPage(new FakeApi());
        var result = await page.OnGetAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Efua Mensah", page.Name);
        Assert.Equal("+233245550123", page.LoadedPhone);
        Assert.False(string.IsNullOrWhiteSpace(page.BaseModified));
        Assert.True(page.ShowForm);
    }

    [Fact]
    public async Task Edit_get_missing_customer_shows_an_error_not_a_form()
    {
        var api = new FakeApi();
        api.Customer = _ => Data.Problem<NeedleBase.Application.Contracts.Customers.CustomerDetailDto>(HttpStatusCode.NotFound, detail: "Customer not found.");
        var page = EditPage(api);

        await page.OnGetAsync(default);

        Assert.False(page.ShowForm);
        Assert.NotNull(page.PageError);
    }

    [Fact]
    public async Task Edit_post_unchanged_consents_send_no_consent_calls()
    {
        var api = new FakeApi();
        var page = EditPage(api);
        await page.OnGetAsync(default);

        var result = await page.OnPostAsync(default);

        Assert.IsType<RedirectResult>(result);
        Assert.NotNull(api.LastUpdateCustomer);
        Assert.Empty(api.EmailConsentChanges);
        Assert.Empty(api.ConsentChanges);
    }

    [Fact]
    public async Task Edit_post_changed_email_choice_records_it()
    {
        var api = new FakeApi();
        var page = EditPage(api);
        await page.OnGetAsync(default);
        page.EmailOptIn = true; // loaded state is off

        await page.OnPostAsync(default);

        Assert.Contains(api.EmailConsentChanges, c => c is { CustomerId: "c1", OptedIn: true });
    }

    [Fact]
    public async Task Edit_post_stale_save_shows_the_conflict_message()
    {
        var api = new FakeApi();
        api.UpdateCustomer = (_, _) => ApiResult<NeedleBase.Application.Contracts.Customers.CustomerDetailDto>.Fail(
            new ApiProblem(409, NeedleBase.Application.Common.StaleUpdate.Code, null, "Changed by someone else.", new Dictionary<string, string[]>()));
        var page = EditPage(api);
        await page.OnGetAsync(default);

        var result = await page.OnPostAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal(CustomerFormModel.ConflictMessage, page.ConflictError);
    }

    [Fact]
    public async Task Edit_post_tailor_keeps_the_saved_notes()
    {
        var api = new FakeApi();
        api.Customer = id => ApiResult<NeedleBase.Application.Contracts.Customers.CustomerDetailDto>.Ok(Data.Customer(id, notes: "Allergic to wool"));
        var page = EditPage(api, role: "Tailor");
        await page.OnGetAsync(default);
        page.Notes = null; // tailors never see or post the field

        var result = await page.OnPostAsync(default);

        Assert.IsType<RedirectResult>(result);
        Assert.Equal("Allergic to wool", api.LastUpdateCustomer!.Notes);
    }

    [Fact]
    public async Task New_post_tailor_never_sends_consent_choices()
    {
        var api = new FakeApi();
        var page = NewPage(api, role: "Tailor");
        page.Name = "Efua Mensah";
        page.Phone = "024 555 0123";
        page.EmailOptIn = true; // even if a forged post ticks them, Tailors can't record choices
        page.WhatsAppOptIn = true;

        Assert.False(page.CanConsents);
        var result = await page.OnPostAsync(default);

        Assert.IsType<RedirectResult>(result);
        Assert.Single(api.CreatedCustomers);
        Assert.Empty(api.EmailConsentChanges);
        Assert.Empty(api.ConsentChanges);
    }

    [Fact]
    public async Task Details_shows_the_customer_and_hides_edit_when_read_only()
    {
        var api = new FakeApi();
        api.Subscription = () => ApiResult<SubscriptionStatusDto>.Ok(new SubscriptionStatusDto { IsReadOnly = true });
        var page = Pages.With(new DetailsModel(api) { Id = "c1" }, "Owner", "/Customers/Details/c1");

        var result = await page.OnGetAsync(default);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Efua Mensah", page.Customer!.Name);
        Assert.False(page.CanEdit);
        Assert.Null(page.RecordPaymentHref);
        Assert.Equal("Email updates: not agreed", page.EmailUpdatesText);
    }
}
