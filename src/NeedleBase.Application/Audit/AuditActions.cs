namespace NeedleBase.Application.Audit;

/// <summary>
/// Stable audit action codes (stored; clients filter on them). "entity.verb" for data changes, "auth.*"/"sync.*"/
/// "access.*" for security and activity events. Every new write path must map to one of these (see the
/// needlebase-architecture skill, "Audit trail").
/// </summary>
public static class AuditActions
{
    public const string CustomerCreated = "customer.created";
    public const string CustomerUpdated = "customer.updated";
    public const string CustomerDeleted = "customer.deleted";
    public const string CustomerRestored = "customer.restored";

    /// <summary>A spreadsheet of customers was saved (web-customers-plan C4). Count and file name only.</summary>
    public const string CustomersImported = "customer.imported";

    /// <summary>Customers added by a spreadsheet import were removed again.</summary>
    public const string CustomersImportUndone = "customer.import_undone";
    public const string MeasurementCreated = "measurement.created";
    public const string MeasurementUpdated = "measurement.updated";
    public const string MeasurementDeleted = "measurement.deleted";
    public const string MeasurementRestored = "measurement.restored";
    public const string OrderCreated = "order.created";
    public const string OrderUpdated = "order.updated";
    public const string OrderStatusChanged = "order.status_changed";
    public const string OrderAssigned = "order.assigned";

    /// <summary>One summary after a bulk status or assign (web-plan O3). Each order still has its own row.</summary>
    public const string OrderBulkChanged = "order.bulk_changed";
    public const string OrderLinesChanged = "order.lines_changed";
    public const string OrderDeleted = "order.deleted";
    public const string OrderRestored = "order.restored";
    public const string PaymentRecorded = "payment.recorded";
    public const string PaymentVoided = "payment.voided";
    public const string PaymentUpdated = "payment.updated";
    public const string PaymentDeleted = "payment.deleted";
    public const string ExpenseRecorded = "expense.recorded";
    public const string ExpenseVoided = "expense.voided";
    public const string ExpenseUpdated = "expense.updated";
    public const string ExpenseDeleted = "expense.deleted";
    public const string BusinessCreated = "business.created";
    public const string BusinessUpdated = "business.updated";
    public const string LicenseAttached = "business.license_attached";
    public const string StaffAdded = "staff.added";
    public const string StaffRoleChanged = "staff.role_changed";
    public const string StaffDeactivated = "staff.deactivated";
    public const string StaffReactivated = "staff.reactivated";
    public const string StaffRemoved = "staff.removed";
    public const string StaffInvited = "staff.invited";
    public const string StaffInviteRevoked = "staff.invite_revoked";
    public const string StaffOrdersReassigned = "staff.orders_reassigned";
    public const string WhatsAppOpened = "whatsapp.opened";
    public const string WhatsAppSent = "whatsapp.sent";
    public const string WhatsAppFailed = "whatsapp.failed";
    public const string WhatsAppSettingsChanged = "whatsapp.settings_changed";
    public const string WhatsAppConsentChanged = "whatsapp.consent_changed";
    public const string CustomerEmailConsentChanged = "customer.email_consent_changed";

    public const string LoginSucceeded = "auth.login";
    public const string LoginFailed = "auth.login_failed";
    public const string LoginThrottled = "auth.login_throttled";
    public const string LoginBlocked = "auth.login_blocked";
    public const string Logout = "auth.logout";
    public const string TokenReuse = "auth.token_reuse";
    public const string PasswordChanged = "auth.password_changed";
    public const string PasswordResetRequested = "auth.password_reset_requested";
    public const string PasswordReset = "auth.password_reset";
    public const string Registered = "auth.registered";
    public const string AccountDeleted = "auth.account_deleted";
    public const string BusinessClosed = "business.closed";

    public const string SyncPush = "sync.push";
    public const string SyncPull = "sync.pull";

    public const string PaymentsViewed = "access.payments_viewed";
    public const string ExpensesViewed = "access.expenses_viewed";
    /// <summary>Who owes me list viewed (web-owes OW1; throttled 1 h).</summary>
    public const string OwedViewed = "access.owed_viewed";

    /// <summary>A payment-reminder draft was opened (WhatsApp or the owner's own email; web-owes OW3).</summary>
    public const string ReminderOpened = "money.reminder_opened";

    /// <summary>A CSV file was downloaded (web-plan D1; throttled per person and document kind).</summary>
    public const string CsvDownloaded = "export.csv_downloaded";

    /// <summary>A PDF document (statement, report, job sheet) was downloaded.</summary>
    public const string PdfDownloaded = "document.pdf_downloaded";

    /// <summary>A date-range report PDF or accountant pack was downloaded (web-reports R5).</summary>
    public const string ReportDownloaded = "document.report_downloaded";

    /// <summary>Shop display link created (web-production P6; never log the plaintext token).</summary>
    public const string DisplayCreated = "production.display_created";

    /// <summary>Shop display link switched off.</summary>
    public const string DisplayRevoked = "production.display_revoked";

    /// <summary>Security events (sign-in, tokens): Owner only in the activity log.</summary>
    public static bool IsSecurity(string action) => action.StartsWith("auth.", StringComparison.Ordinal);

    public static bool IsPayment(string action) =>
        action.StartsWith("payment.", StringComparison.Ordinal) || action == PaymentsViewed;

    public static bool IsExpense(string action) =>
        action.StartsWith("expense.", StringComparison.Ordinal) || action == ExpensesViewed;

    public static string Display(string action) => action switch
    {
        CustomerCreated => "Customer added",
        CustomerUpdated => "Customer edited",
        CustomerDeleted => "Customer deleted",
        CustomerRestored => "Customer restored",
        CustomersImported => "Customers imported",
        CustomersImportUndone => "Import undone",
        MeasurementCreated => "Measurements added",
        MeasurementUpdated => "Measurements edited",
        MeasurementDeleted => "Measurements deleted",
        MeasurementRestored => "Measurements restored",
        OrderCreated => "Order created",
        OrderUpdated => "Order edited",
        OrderStatusChanged => "Status changed",
        OrderAssigned => "Order assigned",
        OrderBulkChanged => "Changed several orders",
        OrderLinesChanged => "Order items changed",
        OrderDeleted => "Order deleted",
        OrderRestored => "Order restored",
        PaymentRecorded => "Payment recorded",
        PaymentVoided => "Payment voided",
        PaymentUpdated => "Payment changed",
        PaymentDeleted => "Payment removed",
        ExpenseRecorded => "Expense recorded",
        ExpenseVoided => "Expense voided",
        ExpenseUpdated => "Expense changed",
        ExpenseDeleted => "Expense removed",
        BusinessCreated => "Business created",
        BusinessUpdated => "Business edited",
        LicenseAttached => "Licence key added",
        StaffAdded => "Team member added",
        StaffRoleChanged => "Role changed",
        StaffDeactivated => "Team member deactivated",
        StaffReactivated => "Team member reactivated",
        StaffRemoved => "Team member removed",
        StaffInvited => "Invite sent",
        StaffInviteRevoked => "Invite cancelled",
        StaffOrdersReassigned => "Orders reassigned",
        WhatsAppOpened => "WhatsApp opened",
        WhatsAppSent => "WhatsApp message sent",
        WhatsAppFailed => "WhatsApp message failed",
        WhatsAppSettingsChanged => "WhatsApp settings changed",
        WhatsAppConsentChanged => "WhatsApp consent changed",
        CustomerEmailConsentChanged => "Email updates consent changed",
        LoginSucceeded => "Signed in",
        LoginFailed => "Sign-in failed",
        LoginThrottled => "Sign-in slowed down",
        LoginBlocked => "Sign-in blocked",
        Logout => "Signed out",
        TokenReuse => "Session revoked (token reuse)",
        PasswordChanged => "Password changed",
        PasswordResetRequested => "Password reset requested",
        PasswordReset => "Password reset",
        Registered => "Account registered",
        AccountDeleted => "Account deleted",
        BusinessClosed => "Shop account closed",
        SyncPush => "Phone sent changes",
        SyncPull => "Phone synced",
        PaymentsViewed => "Viewed payments",
        ExpensesViewed => "Viewed expenses",
        OwedViewed => "Viewed who owes me",
        ReminderOpened => "Payment reminder opened",
        CsvDownloaded => "Downloaded a CSV file",
        PdfDownloaded => "Downloaded a PDF",
        ReportDownloaded => "Downloaded a report",
        DisplayCreated => "Shop display link created",
        DisplayRevoked => "Shop display switched off",
        _ => action
    };

    /// <summary>Plain label for a changed field ("DueDate" → "due date").</summary>
    public static string FieldLabel(string field) => field switch
    {
        "DueDate" => "due date",
        "FittingDate" => "fitting date",
        "TotalAmount" => "total",
        "UnitPrice" => "unit price",
        "AssignedToUserId" or "Assignee" => "assignee",
        "CustomerId" => "customer",
        "GarmentTemplate" => "garment",
        "MeasuredAtUtc" => "measured on",
        "RecordedAtUtc" => "payment date",
        "SpentOn" => "date spent",
        "IsVoided" => "voided",
        "VoidReason" => "void reason",
        "PhotoRef" => "photo",
        "Email" => "email",
        "DisplayRef" => "order ref",
        "IsActive" => "active",
        "CurrencyCode" => "currency",
        "MeasurementUnit" => "unit",
        "fields" => "measurement fields",
        "items" => "items",
        _ => field.ToLowerInvariant()
    };

    /// <summary>Filter groups for the activity page (value → actions prefix).</summary>
    public static readonly IReadOnlyList<(string Value, string Label)> Groups =
    [
        ("customer.", "Customers"),
        ("measurement.", "Measurements"),
        ("order.", "Orders"),
        ("payment.", "Payments"),
        ("expense.", "Expenses"),
        ("staff.", "Team"),
        ("business.", "Business details"),
        ("auth.", "Sign-in and security"),
        ("sync.", "Phone sync"),
        ("whatsapp.", "WhatsApp"),
        ("access.", "Sensitive views"),
        ("money.", "Money reminders"),
        ("export.", "CSV downloads"),
        ("document.", "PDF downloads"),
        ("production.", "Production")
    ];
}
