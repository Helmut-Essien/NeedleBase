namespace NeedleBase.Application.Licensing;

/// <summary>
/// Free (phone only) caps. Lifetime counters: deleting a customer or order never frees a slot.
/// Not a Platform plan — Free never calls Platform.
/// </summary>
public static class FreePlanLimits
{
    public const int MaxCustomersEver = 10;
    public const int MaxOrdersEver = 20;

    /// <summary>Compact meter for Home / More, e.g. <c>7/10 customers</c>.</summary>
    public static string CustomerMeter(int used) =>
        $"{Math.Clamp(used, 0, MaxCustomersEver)}/{MaxCustomersEver} customers";

    /// <summary>Compact meter for Home / More, e.g. <c>3/20 orders</c>.</summary>
    public static string OrderMeter(int used) =>
        $"{Math.Clamp(used, 0, MaxOrdersEver)}/{MaxOrdersEver} orders";

    /// <summary>One-line meters: <c>7/10 customers · 3/20 orders</c>.</summary>
    public static string UsageMeters(int customersUsed, int ordersUsed) =>
        $"{CustomerMeter(customersUsed)} · {OrderMeter(ordersUsed)}";

    public static string CustomerLimitMessage(int used) =>
        used >= MaxCustomersEver
            ? $"Free on this phone allows {MaxCustomersEver} customers. You've used them all. Delete does not free a slot. To keep adding, go online with a licence key — your records come with you."
            : $"Free on this phone: {used} of {MaxCustomersEver} customers used.";

    public static string OrderLimitMessage(int used) =>
        used >= MaxOrdersEver
            ? $"Free on this phone allows {MaxOrdersEver} orders. You've used them all. Delete does not free a slot. To keep adding, go online with a licence key — your records come with you."
            : $"Free on this phone: {used} of {MaxOrdersEver} orders used.";

    /// <summary>Said with every Free limit refusal: the way forward (the phone also offers Go online / See plans).</summary>
    public const string GoOnlineHint =
        "To keep adding, go online with a licence key — everything on this phone comes with you. No key yet? See plans in More.";

    public static string CustomerLimitReachedMessage =>
        $"Free on this phone allows {MaxCustomersEver} customers ever. You've reached that limit. Deleting a customer does not free a slot. {GoOnlineHint}";

    public static string OrderLimitReachedMessage =>
        $"Free on this phone allows {MaxOrdersEver} orders ever. You've reached that limit. Deleting an order does not free a slot. {GoOnlineHint}";

    /// <summary>Gentle Home nudge once 80% of either Free limit is used (8/10 customers or 16/20 orders); null before that.</summary>
    public static string? NearLimitNudge(int customersUsed, int ordersUsed)
    {
        var customersNear = customersUsed * 5 >= MaxCustomersEver * 4;
        var ordersNear = ordersUsed * 5 >= MaxOrdersEver * 4;
        if (!customersNear && !ordersNear)
        {
            return null;
        }

        var full = customersUsed >= MaxCustomersEver || ordersUsed >= MaxOrdersEver;
        var what = customersNear && ordersNear
            ? $"{CustomerMeter(customersUsed)} and {OrderMeter(ordersUsed)}"
            : customersNear ? CustomerMeter(customersUsed) : OrderMeter(ordersUsed);
        return full
            ? $"You've used {what} on Free. Go online with a licence key to keep adding — your records come with you."
            : $"You've used {what} on Free. When you need more, go online with a licence key — your records come with you.";
    }
}
