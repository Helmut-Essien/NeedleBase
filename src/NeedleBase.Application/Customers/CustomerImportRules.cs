using System.Text;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Domain.Common;
using CustomerImportEntity = NeedleBase.Domain.Entities.CustomerImport;

namespace NeedleBase.Application.Customers;

/// <summary>
/// Spreadsheet import rules (web-customers-plan C4). Pure: no database. The screen copy lives here so the API and
/// the later wizard cannot drift.
/// </summary>
public static class CustomerImportRules
{
    public const int MaxRows = 5_000;
    public const int MaxColumns = 64;
    public const int MaxFileBytes = 2 * 1024 * 1024;
    public const int RequestBytes = 2_200_000;
    public const int ZipReadBudget = 8 * 1024 * 1024;
    public const int BatchSize = 200;
    public const int PreviewRows = 50;
    public const int PhoneLookupChunk = 400;

    public const string ForbiddenCode = "IMPORT_FORBIDDEN";
    public const string NotFoundCode = "IMPORT_NOT_FOUND";
    public const string ExpiredCode = "IMPORT_EXPIRED";
    public const string FileTypeCode = "IMPORT_FILE_TYPE";
    public const string TooBigCode = "IMPORT_TOO_BIG";
    public const string MappingCode = "IMPORT_MAPPING";
    public const string EmptyCode = "IMPORT_EMPTY";
    public const string UndoneCode = "IMPORT_UNDONE";

    public const string ForbiddenMessage = "Only the owner or a manager can import customers.";
    public const string NotFoundMessage = "This upload could not be found. Upload the file again.";
    public const string ExpiredMessage = "This upload has expired. Upload the file again.";
    public const string FileTypeMessage = "Choose a CSV or Excel (.xlsx) file.";
    public const string TooBigMessage = "The file is too big. Split it into files of up to 5,000 customers.";
    public const string TooManyColumnsMessage = "The file has too many columns.";
    public const string MappingMessage = "Choose which column has the name and which has the phone number.";
    public const string EmptyMessage = "The file has no customers.";
    public const string UndoneMessage = "This import was undone. Upload the file again.";
    public const string NothingAddedMessage = "Nothing has been added yet.";
    public const string AlreadySavedMessage = "This import is already saved.";
    public const string BadChoiceMessage = "Choose skip, or fill in a missing email or notes.";

    public const string NewResult = "New";
    public const string NameMissing = "Invalid: name missing";
    public const string NameTooLong = "Too long: name";
    public const string PhoneInvalid = "Invalid: phone";
    public const string EmailInvalid = "Invalid: email";
    public const string NotesTooLong = "Too long: notes";

    public const string SkipChoice = "skip";
    public const string FillChoice = "fill";

    public const string TemplateFileName = "needlebase-customers-template.csv";
    public const string ProblemsFileName = "needlebase-import-problems.csv";

    /// <summary>Read-only shop on the import page (C5). The API still uses the usual licence detail.</summary>
    public const string ReadOnlyPageMessage =
        "Your plan has ended. You can still view customers, but not import new ones.";

    public const string UploadHelp =
        "Use a spreadsheet with one customer per row: name and phone are needed; email and notes are optional.";

    public const string UnmappedLabel = "Not in this file";

    public const string SkipLabel = "Skip them";
    public const string FillLabel = "Fill in missing email or notes only";

    public static readonly string[] ProblemHeaders = ["Row", "Name", "Phone", "Email", "Notes", "Problem"];

    public static readonly string[] StepNames = ["Upload", "Match columns", "Check", "Done"];

    public static string StepHeading(int step1Based) =>
        "Step " + step1Based.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + " of 4: " + StepNames[Math.Clamp(step1Based, 1, 4) - 1];

    public static string CheckCounts(int news, int already, int problems) =>
        news.ToString(System.Globalization.CultureInfo.InvariantCulture) + " new · "
        + already.ToString(System.Globalization.CultureInfo.InvariantCulture) + " already in NeedleBase · "
        + problems.ToString(System.Globalization.CultureInfo.InvariantCulture) + " with problems";

    public static string UndoConfirm(int added) =>
        "Remove the " + added.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + " customers added by this import? Customers who already have orders or measurements will be kept.";

    /// <summary>True when the check-step table should list the row (invalid, too long, or duplicate in file — not already in NeedleBase).</summary>
    public static bool IsProblemRow(string? result) =>
        !string.IsNullOrEmpty(result)
        && !string.Equals(result, NewResult, StringComparison.Ordinal)
        && !result.StartsWith("Duplicate (same phone", StringComparison.Ordinal);

    private static readonly string[] NameAliases = ["name", "customer", "client", "client name", "customer name", "full name"];
    private static readonly string[] PhoneAliases = ["phone", "mobile", "tel", "telephone", "phone number", "mobile number"];
    private static readonly string[] PhoneExactOnly = ["number"];
    private static readonly string[] EmailAliases = ["email", "e-mail", "e mail"];
    private static readonly string[] NoteAliases = ["notes", "note", "comment", "comments"];

    private static readonly byte[] Template = BuildTemplate();

    public static byte[] TemplateBytes => Template;

    public static ImportMappingDto Suggest(IReadOnlyList<string> columns) =>
        new(
            Match(columns, NameAliases, []),
            Match(columns, PhoneAliases, PhoneExactOnly),
            Match(columns, EmailAliases, []),
            Match(columns, NoteAliases, []));

    public static string ColumnLabel(string? header, int index1Based)
    {
        var trimmed = header?.Trim() ?? string.Empty;
        return trimmed.Length == 0 ? "Column " + index1Based.ToString(System.Globalization.CultureInfo.InvariantCulture) : trimmed;
    }

    /// <summary>Null when name and phone are mapped to two different columns in range. Email and notes may be absent.</summary>
    public static string? MappingError(ImportMappingRequest? request, int columnCount)
    {
        if (request?.Name is not int name || request.Phone is not int phone)
        {
            return MappingMessage;
        }

        if (!InRange(name, columnCount) || !InRange(phone, columnCount) || name == phone)
        {
            return MappingMessage;
        }

        if (request.Email is int email && (!InRange(email, columnCount) || email == name || email == phone))
        {
            return MappingMessage;
        }

        if (request.Notes is int notes
            && (!InRange(notes, columnCount) || notes == name || notes == phone || notes == request.Email))
        {
            return MappingMessage;
        }

        return null;
    }

    public static bool TryChoice(string? value, out bool fill)
    {
        fill = false;
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Equals(SkipChoice, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (value.Trim().Equals(FillChoice, StringComparison.OrdinalIgnoreCase))
        {
            fill = true;
            return true;
        }

        return false;
    }

    public static IReadOnlyList<ClassifiedImportRow> Classify(
        IReadOnlyList<ImportSourceRow> rows,
        ImportMappingRequest mapping,
        IReadOnlyDictionary<string, ImportExistingCustomer> existingByPhone)
    {
        var nameIndex = mapping.Name!.Value;
        var phoneIndex = mapping.Phone!.Value;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var results = new List<ClassifiedImportRow>(rows.Count);
        foreach (var row in rows)
        {
            var name = Cell(row, nameIndex);
            var phone = Cell(row, phoneIndex);
            var email = mapping.Email is int emailIndex ? EmptyToNull(Cell(row, emailIndex)) : null;
            var notes = mapping.Notes is int notesIndex ? EmptyToNull(Cell(row, notesIndex)) : null;
            var reason = FirstProblem(name, phone, email, notes);
            if (reason is not null)
            {
                results.Add(new ClassifiedImportRow(row.Number, name, phone, email, notes, string.Empty, ImportRowKind.Problem, reason, null));
                continue;
            }

            var key = PhoneNumbers.Normalize(phone);
            if (existingByPhone.TryGetValue(key, out var existing) && PhoneNumbers.Same(existing.Phone, phone))
            {
                results.Add(new ClassifiedImportRow(
                    row.Number, name, phone, email, notes, key, ImportRowKind.Duplicate,
                    "Duplicate (same phone as " + existing.Name + ")", existing.Id));
                continue;
            }

            if (seen.TryGetValue(key, out var earlier))
            {
                results.Add(new ClassifiedImportRow(
                    row.Number, name, phone, email, notes, key, ImportRowKind.InFile,
                    "Duplicate in file (row " + earlier.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")", null));
                continue;
            }

            seen[key] = row.Number;
            results.Add(new ClassifiedImportRow(row.Number, name, phone, email, notes, key, ImportRowKind.New, NewResult, null));
        }

        return results;
    }

    public static string CommitSummary(int added, int skipped, int filled, int problems, bool fill)
    {
        var lead = added == 1 ? "1 customer added" : added.ToString(System.Globalization.CultureInfo.InvariantCulture) + " customers added";
        if (!fill)
        {
            return lead
                + ". " + skipped.ToString(System.Globalization.CultureInfo.InvariantCulture) + " skipped (already in NeedleBase). "
                + problems.ToString(System.Globalization.CultureInfo.InvariantCulture) + " not added (problems).";
        }

        return lead
            + ". " + filled.ToString(System.Globalization.CultureInfo.InvariantCulture) + " already in NeedleBase, with a missing email or notes filled in. "
            + skipped.ToString(System.Globalization.CultureInfo.InvariantCulture) + " skipped (already complete). "
            + problems.ToString(System.Globalization.CultureInfo.InvariantCulture) + " not added (problems).";
    }

    public static string UndoSummary(int removed, int kept)
    {
        var lead = removed == 1 ? "1 customer removed" : removed.ToString(System.Globalization.CultureInfo.InvariantCulture) + " customers removed";
        return lead + ". " + kept.ToString(System.Globalization.CultureInfo.InvariantCulture) + " kept because they already have orders or measurements.";
    }

    public static string CleanFileName(string? name)
    {
        var file = Path.GetFileName(name ?? string.Empty);
        var sb = new StringBuilder(file.Length);
        foreach (var ch in file)
        {
            if (!char.IsControl(ch))
            {
                sb.Append(ch);
            }
        }

        var text = sb.ToString().Trim();
        if (text.Length == 0)
        {
            return "customers.csv";
        }

        if (text.Length <= CustomerImportFileNameMax())
        {
            return text;
        }

        var ext = Path.GetExtension(text);
        if (ext.Length is 0 or > 8)
        {
            return text[..CustomerImportFileNameMax()];
        }

        return text[..(CustomerImportFileNameMax() - ext.Length)] + ext;
    }

    public static bool AllowedExtension(string? fileName)
    {
        var ext = Path.GetExtension(fileName ?? string.Empty);
        return ext.Equals(".csv", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase);
    }

    private static int CustomerImportFileNameMax() => CustomerImportEntity.FileNameMax;

    private static string? FirstProblem(string name, string phone, string? email, string? notes)
    {
        if (name.Length == 0)
        {
            return NameMissing;
        }

        if (name.Length > FieldLimits.CustomerName)
        {
            return NameTooLong;
        }

        if (PhoneNumbers.Check(phone) is not null)
        {
            return PhoneInvalid;
        }

        if (EmailAddresses.CheckOptional(email) is not null)
        {
            return EmailInvalid;
        }

        if (notes is { Length: > FieldLimits.Notes })
        {
            return NotesTooLong;
        }

        return null;
    }

    private static string Cell(ImportSourceRow row, int index) =>
        (uint)index < (uint)row.Cells.Count ? row.Cells[index].Trim() : string.Empty;

    private static string? EmptyToNull(string value) => value.Length == 0 ? null : value;

    private static bool InRange(int index, int columnCount) => index >= 0 && index < columnCount;

    private static int? Match(IReadOnlyList<string> columns, string[] aliases, string[] exactOnly)
    {
        var normalized = new string[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            normalized[i] = NormalizeHeader(columns[i]);
        }

        for (var i = 0; i < normalized.Length; i++)
        {
            if (ContainsExact(aliases, normalized[i]) || ContainsExact(exactOnly, normalized[i]))
            {
                return i;
            }
        }

        for (var i = 0; i < normalized.Length; i++)
        {
            if (ContainsPhrase(normalized[i], aliases))
            {
                return i;
            }
        }

        return null;
    }

    private static bool ContainsExact(string[] aliases, string header)
    {
        foreach (var alias in aliases)
        {
            if (header.Equals(alias, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsPhrase(string header, string[] aliases)
    {
        foreach (var alias in aliases)
        {
            var start = 0;
            while (start <= header.Length - alias.Length)
            {
                var at = header.IndexOf(alias, start, StringComparison.Ordinal);
                if (at < 0)
                {
                    break;
                }

                var before = at == 0 || header[at - 1] == ' ';
                var end = at + alias.Length;
                var after = end == header.Length || header[end] == ' ';
                if (before && after)
                {
                    return true;
                }

                start = at + 1;
            }
        }

        return false;
    }

    internal static string NormalizeHeader(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var ch in value.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                if (sb.Length > 0)
                {
                    pendingSpace = true;
                }

                continue;
            }

            if (pendingSpace)
            {
                sb.Append(' ');
                pendingSpace = false;
            }

            sb.Append(char.ToLowerInvariant(ch));
        }

        return sb.ToString();
    }

    private static byte[] BuildTemplate()
    {
        const string text =
            "Name,Phone,Email,Notes\r\nAma Mensah,024 555 0123,ama@example.com,Prefers Saturday\r\nKojo Boateng,020 111 2233,,\r\n";
        var body = Encoding.UTF8.GetBytes(text);
        var bytes = new byte[body.Length + 3];
        bytes[0] = 0xEF;
        bytes[1] = 0xBB;
        bytes[2] = 0xBF;
        body.CopyTo(bytes, 3);
        return bytes;
    }
}

public enum ImportRowKind
{
    New,
    Duplicate,
    InFile,
    Problem
}

public sealed record ImportExistingCustomer(string Id, string Name, string Phone, string? Email, string? Notes);

public sealed record ClassifiedImportRow(
    int Row,
    string Name,
    string Phone,
    string? Email,
    string? Notes,
    string NormalizedPhone,
    ImportRowKind Kind,
    string Result,
    string? ExistingId);
