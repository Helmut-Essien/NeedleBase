using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Measurements;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Application.Contracts.Staff;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Common;
using NeedleBase.Domain.Enums;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Orders;

/// <summary>
/// New order at the desk (web-plan WC3, journey J8b steps 1–4). Role parity with the phone (verified 2 Dec 2026):
/// every signed-in role can create orders and see prices — the Api has no role check on create and the phone asks
/// every role for the price; only the deposit (a payment) is Owner/Manager. Three client ids (customer, order,
/// deposit) make every retry safe; if the order saves but the deposit doesn't, the deposit can be recorded from
/// this page with the same id.
/// </summary>
public class NewModel : AppPageModel
{
    private readonly INeedleBaseApi _api;

    public NewModel(INeedleBaseApi api)
    {
        _api = api;
    }

    [BindProperty] public string? ClientId { get; set; }
    [BindProperty] public string? CustomerClientId { get; set; }
    [BindProperty] public string? DepositClientId { get; set; }

    /// <summary>From the customer page's "New order" button.</summary>
    [BindProperty(SupportsGet = true, Name = "customer")] public string? PresetCustomerId { get; set; }

    [BindProperty] public string CustomerMode { get; set; } = "pick";
    [BindProperty] public string? CustomerSearchText { get; set; }
    [BindProperty] public string? CustomerId { get; set; }
    [BindProperty] public string? NewCustomerName { get; set; }
    [BindProperty] public string? NewCustomerPhone { get; set; }
    [BindProperty] public bool SaveAnyway { get; set; }

    [BindProperty] public List<LineInput> Lines { get; set; } = [];
    [BindProperty] public string? DueDate { get; set; }
    [BindProperty] public string? FittingDate { get; set; }
    [BindProperty] public string? AssignedToUserId { get; set; }
    [BindProperty] public string? OrderNotes { get; set; }

    [BindProperty] public string? DepositAmount { get; set; }
    [BindProperty] public string? DepositMethod { get; set; } = PaymentMethod.Cash;

    /// <summary>Set when the order saved but its deposit didn't: the retry posts from this page.</summary>
    [BindProperty] public string? SavedOrderId { get; set; }
    [BindProperty] public string? SavedOrderRef { get; set; }
    [BindProperty] public string? SavedCustomerName { get; set; }

    [TempData] public string? Flash { get; set; }

    public sealed class LineInput
    {
        public string? Garment { get; set; }
        public string? Quantity { get; set; }
        public string? UnitPrice { get; set; }
        public string? ProfileId { get; set; }
    }

    public IReadOnlyList<CustomerListItemDto> Customers { get; private set; } = [];
    public CustomerDetailDto? ChosenCustomer { get; private set; }
    public IReadOnlyList<MeasurementListItemDto> Measurements { get; private set; } = [];
    public IReadOnlyList<StaffNameDto> Staff { get; private set; } = [];
    public IReadOnlyList<CustomerListItemDto> Duplicates { get; private set; } = [];

    public string? FormError { get; private set; }
    public string? CustomerError { get; private set; }
    public string? NewCustomerNameError { get; private set; }
    public string? NewCustomerPhoneError { get; private set; }
    public IReadOnlyList<string?> LineErrors { get; private set; } = [];
    public string? DueDateError { get; private set; }
    public string? FittingDateError { get; private set; }
    public string? DepositError { get; private set; }
    public string? BlockedMessage { get; private set; }

    public bool ShowForm => Loaded && BlockedMessage is null;
    public bool IsNewCustomer => CustomerMode == "new";

    /// <summary>The deposit is a payment: Owner/Manager only (the Api refuses it for Tailors too).</summary>
    public bool CanDeposit => User.CanSeePayments();

    public bool DepositFailed => !string.IsNullOrWhiteSpace(SavedOrderId);

    public decimal Total => Lines.Sum(row =>
        (int.TryParse(row.Quantity, out var qty) ? qty : 0) * (EditModel.ParseMoney(row.UnitPrice) ?? 0m));

    public string TotalDisplay => Money.Format(Total);

    public decimal DepositParsed => CanDeposit ? EditModel.ParseMoney(DepositAmount) ?? 0m : 0m;

    public string LeftDisplay => Money.Format(Math.Max(0m, Total - DepositParsed));

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        ClientId = ClientIds.New();
        CustomerClientId = ClientIds.New();
        DepositClientId = ClientIds.New();
        if (!string.IsNullOrWhiteSpace(PresetCustomerId))
        {
            CustomerId = PresetCustomerId.Trim();
        }

        if (Lines.Count == 0)
        {
            Lines = [new LineInput()];
        }

        await PrepareAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostModeAsync(string mode, CancellationToken cancellationToken)
    {
        CustomerMode = mode == "new" ? "new" : "pick";
        // The request itself posted the previous mode; without this the rendered hidden
        // field echoes the attempted (old) value and the switch never sticks (J8b).
        ModelState.Remove(nameof(CustomerMode));
        await PrepareAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostFindAsync(CancellationToken cancellationToken)
    {
        await PrepareAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAddLineAsync(CancellationToken cancellationToken)
    {
        Lines.Add(new LineInput());
        await PrepareAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveLineAsync(int row, CancellationToken cancellationToken)
    {
        if (row >= 0 && row < Lines.Count && Lines.Count > 1)
        {
            Lines.RemoveAt(row);
        }

        await PrepareAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostDepositAsync(CancellationToken cancellationToken)
    {
        // The order is already saved; only the deposit is retried (same client id, so no double charge).
        if (!CanDeposit || string.IsNullOrWhiteSpace(SavedOrderId))
        {
            return Redirect("/Orders");
        }

        var amount = EditModel.ParseMoney(DepositAmount);
        if (amount is null || amount <= 0)
        {
            DepositError = "Enter the deposit amount.";
            await PrepareAsync(cancellationToken);
            return Page();
        }

        var result = await _api.RecordPaymentAsync(SavedOrderId, new RecordPaymentRequest
        {
            Id = ClientIds.KeepOrNew(DepositClientId),
            Amount = amount.Value,
            Method = PaymentMethod.IsValid(DepositMethod) ? DepositMethod! : PaymentMethod.Cash
        }, cancellationToken);
        if (!result.IsSuccess)
        {
            DepositError = result.Unreachable ? NeedleBase.Web.Pages.Customers.CustomerFormModel.OfflineFormMessage : result.Message;
            await PrepareAsync(cancellationToken);
            return Page();
        }

        Flash = $"Order #{SavedOrderRef} saved for {SavedCustomerName}. Deposit of {Money.Format(amount.Value)} recorded.";
        return Redirect($"/Orders/Details/{Uri.EscapeDataString(SavedOrderId)}");
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!await GateAsync(cancellationToken))
        {
            await PrepareAsync(cancellationToken);
            return Page();
        }

        ClientId = ClientIds.KeepOrNew(ClientId);
        CustomerClientId = ClientIds.KeepOrNew(CustomerClientId);
        DepositClientId = ClientIds.KeepOrNew(DepositClientId);

        var (customerId, customerRedirect) = await ResolveCustomerAsync(cancellationToken);
        if (customerRedirect is not null)
        {
            return customerRedirect;
        }

        if (customerId is null)
        {
            await PrepareAsync(cancellationToken);
            return Page();
        }

        var lines = ValidateLines();
        var due = ParseDay(DueDate, "due", out var dueError);
        DueDateError = dueError;
        var fitting = ParseDay(FittingDate, "fitting", out var fittingError);
        FittingDateError = fittingError;

        decimal? deposit = null;
        if (CanDeposit && !string.IsNullOrWhiteSpace(DepositAmount))
        {
            deposit = EditModel.ParseMoney(DepositAmount);
            if (deposit is null || deposit <= 0)
            {
                DepositError = "Enter the deposit amount, e.g. 300 or 1,250.50.";
            }
            else if (lines is not null && deposit.Value > Total)
            {
                DepositError = $"That's more than the {Money.Format(Total)} left to pay on this order.";
            }
        }

        if (lines is null || DueDateError is not null || FittingDateError is not null || DepositError is not null)
        {
            FormError ??= "Check the order details.";
            await PrepareAsync(cancellationToken);
            return Page();
        }

        var result = await _api.CreateOrderAsync(new CreateOrderRequest
        {
            Id = ClientId,
            CustomerId = customerId,
            DueDate = due,
            FittingDate = fitting,
            AssignedToUserId = string.IsNullOrWhiteSpace(AssignedToUserId) ? null : AssignedToUserId.Trim(),
            Notes = string.IsNullOrWhiteSpace(OrderNotes) ? null : OrderNotes.Trim(),
            Lines = lines
        }, cancellationToken);
        if (!result.IsSuccess)
        {
            var redirect = FailWrite(result);
            if (redirect is not null)
            {
                return redirect;
            }

            await PrepareAsync(cancellationToken);
            return Page();
        }

        var order = result.Value!;
        if (deposit is { } depositAmount)
        {
            var paid = await _api.RecordPaymentAsync(order.Id, new RecordPaymentRequest
            {
                Id = DepositClientId,
                Amount = depositAmount,
                Method = PaymentMethod.IsValid(DepositMethod) ? DepositMethod! : PaymentMethod.Cash
            }, cancellationToken);
            if (!paid.IsSuccess)
            {
                // The order is safe; keep this page so the deposit can be recorded with the same id.
                SavedOrderId = order.Id;
                SavedOrderRef = order.DisplayRef;
                SavedCustomerName = order.CustomerName;
                DepositError = paid.Unreachable
                    ? "Couldn't reach NeedleBase, so the deposit wasn't recorded."
                    : paid.Message;
                await PrepareAsync(cancellationToken);
                return Page();
            }

            Flash = $"Order #{order.DisplayRef} saved for {order.CustomerName}. Deposit of {Money.Format(depositAmount)} recorded.";
        }
        else
        {
            Flash = $"Order #{order.DisplayRef} saved for {order.CustomerName}.";
        }

        return Redirect($"/Orders/Details/{Uri.EscapeDataString(order.Id)}");
    }

    /// <summary>Resolves the customer for the order (existing pick or inline create). Null id = stay on the page.</summary>
    private async Task<(string? CustomerId, IActionResult? Redirect)> ResolveCustomerAsync(CancellationToken cancellationToken)
    {
        if (!IsNewCustomer)
        {
            if (string.IsNullOrWhiteSpace(CustomerId))
            {
                CustomerError = "Choose the customer, or pick New customer.";
                FormError = "Check the customer.";
                return (null, null);
            }

            return (CustomerId.Trim(), null);
        }

        NewCustomerNameError = string.IsNullOrWhiteSpace(NewCustomerName) ? "Name is required." : null;
        NewCustomerPhoneError = string.IsNullOrWhiteSpace(NewCustomerPhone)
            ? "Phone is required."
            : PhoneNumbers.Check(NewCustomerPhone);
        if (NewCustomerNameError is not null || NewCustomerPhoneError is not null)
        {
            FormError = "Check the new customer's name and phone.";
            return (null, null);
        }

        if (!SaveAnyway)
        {
            var matches = await _api.FindCustomersByPhoneAsync(NewCustomerPhone!.Trim(), null, cancellationToken);
            if (matches.IsSuccess && matches.Value is { Count: > 0 })
            {
                Duplicates = matches.Value;
                return (null, null);
            }
        }

        var created = await _api.CreateCustomerAsync(new CreateCustomerRequest
        {
            Id = CustomerClientId,
            Name = NewCustomerName!.Trim(),
            Phone = NewCustomerPhone!.Trim()
        }, cancellationToken);
        if (!created.IsSuccess)
        {
            if (created.Status == System.Net.HttpStatusCode.Unauthorized)
            {
                return (null, Fail(created));
            }

            FormError = created.Unreachable ? NeedleBase.Web.Pages.Customers.CustomerFormModel.OfflineFormMessage : created.Message;
            return (null, null);
        }

        return (created.Value!.Id, null);
    }

    /// <summary>Builds the API lines from the posted rows (blank rows dropped). Null = errors were set.</summary>
    private List<CreateOrderLineRequest>? ValidateLines()
    {
        var errors = new string?[Lines.Count];
        var built = new List<CreateOrderLineRequest>();
        for (var i = 0; i < Lines.Count; i++)
        {
            var row = Lines[i];
            var blank = string.IsNullOrWhiteSpace(row.Garment) && string.IsNullOrWhiteSpace(row.Quantity)
                && string.IsNullOrWhiteSpace(row.UnitPrice) && string.IsNullOrWhiteSpace(row.ProfileId);
            if (blank)
            {
                continue;
            }

            if (!GarmentTemplate.IsValid(row.Garment))
            {
                errors[i] = "Choose the garment.";
                continue;
            }

            var qty = 1;
            if (!string.IsNullOrWhiteSpace(row.Quantity)
                && (!int.TryParse(row.Quantity, NumberStyles.Integer, CultureInfo.InvariantCulture, out qty)
                    || qty < 1 || qty > FieldLimits.OrderLineQuantityMax))
            {
                errors[i] = $"Quantity must be between 1 and {FieldLimits.OrderLineQuantityMax}.";
                continue;
            }

            var price = EditModel.ParseMoney(row.UnitPrice);
            if (price is null)
            {
                errors[i] = "Enter the price for each garment, e.g. 150 or 1,250.50.";
                continue;
            }

            built.Add(new CreateOrderLineRequest
            {
                GarmentTemplate = row.Garment!,
                Quantity = qty,
                UnitPrice = price.Value,
                MeasurementProfileId = string.IsNullOrWhiteSpace(row.ProfileId) ? null : row.ProfileId.Trim(),
                Unit = MeasurementUnit.Centimetres
            });
        }

        LineErrors = errors;
        if (built.Count == 0 && errors.All(e => e is null))
        {
            FormError = "Add at least one garment: choose the garment and type the price.";
            return null;
        }

        return errors.Any(e => e is not null) ? null : built;
    }

    private static DateOnly? ParseDay(string? value, string field, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return day;
        }

        error = $"Choose the {field} date.";
        return null;
    }

    /// <summary>Maps a failed order create onto the page. Returns a redirect only for 401.</summary>
    private IActionResult? FailWrite(ApiResult<OrderDetailDto> result)
    {
        if (result.Status == System.Net.HttpStatusCode.Unauthorized)
        {
            return Fail(result);
        }

        if (result.Unreachable)
        {
            FormError = NeedleBase.Web.Pages.Customers.CustomerFormModel.OfflineFormMessage;
            return null;
        }

        if (result.Code == LicenseErrors.ReadOnly)
        {
            FormError = LicenseErrors.ReadOnlyMessageFor(User.Role());
            return null;
        }

        if (result.Code is not null && result.Code.Contains("CUSTOMER", StringComparison.OrdinalIgnoreCase))
        {
            CustomerError = "That customer wasn't found. Pick the customer again.";
            FormError = "Check the customer.";
            return null;
        }

        FormError = result.Message;
        return null;
    }

    private async Task<bool> GateAsync(CancellationToken cancellationToken)
    {
        var status = await ExpenseWeb.StatusAsync(HttpContext, _api, cancellationToken);
        BlockedMessage = WriteAccess.BlockedMessage(status, User);
        return BlockedMessage is null;
    }

    /// <summary>Staff, customer choices and the chosen customer's measurements (all best effort but the gate).</summary>
    private async Task PrepareAsync(CancellationToken cancellationToken)
    {
        if (BlockedMessage is null)
        {
            await GateAsync(cancellationToken);
        }

        var staffTask = _api.GetStaffNamesAsync(cancellationToken);
        var customersTask = IsNewCustomer
            ? Task.FromResult(ApiResult<PaginatedResponse<CustomerListItemDto>>.Offline())
            : _api.ListCustomersAsync(string.IsNullOrWhiteSpace(CustomerSearchText) ? null : CustomerSearchText.Trim(), 1, 30, cancellationToken);
        await Task.WhenAll(staffTask, customersTask);
        Staff = staffTask.Result.IsSuccess ? staffTask.Result.Value! : [];
        Customers = customersTask.Result.IsSuccess ? customersTask.Result.Value!.Data : [];

        if (!string.IsNullOrWhiteSpace(CustomerId))
        {
            var customerTask = _api.GetCustomerAsync(CustomerId.Trim(), cancellationToken);
            var measurementsTask = _api.ListCustomerMeasurementsAsync(CustomerId.Trim(), cancellationToken);
            await Task.WhenAll(customerTask, measurementsTask);
            ChosenCustomer = customerTask.Result.IsSuccess ? customerTask.Result.Value : null;
            Measurements = measurementsTask.Result.IsSuccess ? measurementsTask.Result.Value!.Data : [];
            if (ChosenCustomer is null && !IsNewCustomer)
            {
                CustomerError ??= "That customer wasn't found. Pick the customer again.";
            }
        }

        Loaded = true;
    }
}
