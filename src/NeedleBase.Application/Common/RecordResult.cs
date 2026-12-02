using NeedleBase.Application.Contracts.Errors;

namespace NeedleBase.Application.Common;

/// <summary>
/// Typed failure for customer, measurement and device order use cases (server services and device local services).
/// Callers switch on this, never on English text; the stable wire code is <see cref="RecordErrorMessages.Code"/>.
/// Device order results use it too (mapped from <c>OrderError</c> by <c>OrderErrorMapping.ToRecord</c>); the server
/// order service keeps <c>OrderResult</c>/<c>OrderError</c>.
/// </summary>
public enum RecordError
{
    None = 0,
    CustomerNotFound,
    MeasurementNotFound,
    CustomerConflict,
    MeasurementConflict,
    PhoneInvalid,
    Stale,
    Validation,
    StorageFull,
    OrderNotFound,
    OrderConflict,
    OrderLocked,
    OrderStatusInvalid,
    AssigneeInvalid,
    TotalMismatch,
    PaymentNotFound,
    PaymentConflict,
    PaymentInvalid,
    /// <summary>The amount is more than what's left to pay (entry rule; sync stores real overpayments).</summary>
    PaymentExceedsBalance,
    /// <summary>The order is cancelled: no new payments.</summary>
    PaymentOrderLocked,
    /// <summary>Only the owner or a manager can record or void payments.</summary>
    PaymentForbidden,
    /// <summary>No such expense in this shop.</summary>
    ExpenseNotFound,
    /// <summary>Same expense id already saved with different content.</summary>
    ExpenseConflict,
    /// <summary>Amount, category, date, note or void reason not acceptable.</summary>
    ExpenseInvalid,
    /// <summary>Only the owner or a manager can see or record expenses.</summary>
    ExpenseForbidden,
    /// <summary>Expenses aren't on this plan (Starter, trial, unknown plan).</summary>
    ExpensesNotAllowed,
    /// <summary>The linked order isn't an order of this shop.</summary>
    ExpenseOrderInvalid,
    /// <summary>List filter not acceptable (month, category).</summary>
    ExpenseFilterInvalid,
    /// <summary>Only the owner or a manager can see money owed.</summary>
    MoneyForbidden,
    /// <summary>Who-owes-me list filter not acceptable (age, status, sort, amount).</summary>
    MoneyFilterInvalid,
    /// <summary>Statements and office extras aren't on this plan (Workshop and above).</summary>
    OfficeToolsNotAllowed,
    /// <summary>The shop's license has lapsed past its grace period: new changes are paused (viewing still works).</summary>
    SubscriptionReadOnly,
    /// <summary>Free on this phone: lifetime customer cap reached (deletes do not free a slot).</summary>
    FreeCustomerLimit,
    /// <summary>Free on this phone: lifetime order cap reached (deletes do not free a slot).</summary>
    FreeOrderLimit,
    /// <summary>PDF receipts aren't on this plan (Workshop and above).</summary>
    PdfReceiptsNotAllowed
}

/// <summary>A failure without a value type; converts to any <see cref="RecordResult{T}"/>.</summary>
public readonly record struct RecordFailure(RecordError Error, string? Detail);

/// <summary>
/// Result of a customer/measurement use case: the value, or a typed <see cref="Error"/> with optional
/// user-safe <see cref="Detail"/> (e.g. the domain's validation sentence). Deconstructs to (value, message) for
/// display only; branch on <see cref="Error"/>.
/// </summary>
public readonly record struct RecordResult<T>(T? Value, RecordError Error, string? Detail = null)
{
    public bool IsSuccess => Error == RecordError.None && Value is not null;

    /// <summary>Stable code (e.g. <c>CUSTOMER_NOT_FOUND</c>), null on success.</summary>
    public string? Code => Error == RecordError.None ? null : RecordErrorMessages.Code(Error);

    /// <summary>User-facing sentence, null on success.</summary>
    public string? Message => Error == RecordError.None ? null : Detail ?? RecordErrorMessages.For(Error);

    public void Deconstruct(out T? value, out string? message)
    {
        value = Value;
        message = Message;
    }

    public static implicit operator RecordResult<T>(T? value) =>
        value is null ? new(default, RecordError.Validation) : new(value, RecordError.None);

    public static implicit operator RecordResult<T>(RecordFailure failure) => new(default, failure.Error, failure.Detail);
}

public static class RecordResult
{
    public static RecordFailure Fail(RecordError error, string? detail = null) => new(error, detail);
}
