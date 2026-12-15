using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Audit;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Application.Payments;
using NeedleBase.Domain.Common;
using NeedleBase.Domain.Entities;

namespace NeedleBase.Application.Customers;

public sealed class CustomerImportService : ICustomerImportService
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IAuditLog _audit;

    public CustomerImportService(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, IAuditLog audit)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _audit = audit;
    }

    public ImportCall<byte[]> Template()
    {
        var denied = Denied<byte[]>();
        return denied ?? ImportCall<byte[]>.Success(CustomerImportRules.TemplateBytes);
    }

    public async Task<ImportCall<ImportPreviewDto>> PreviewAsync(Stream? content, string? fileName, CancellationToken cancellationToken = default)
    {
        var denied = Denied<ImportPreviewDto>();
        if (denied is not null)
        {
            return denied;
        }

        if (content is null)
        {
            return Fail<ImportPreviewDto>(CustomerImportRules.FileTypeCode, CustomerImportRules.FileTypeMessage, 400);
        }

        var readBytes = await ReadBytesAsync(content, cancellationToken).ConfigureAwait(false);
        if (readBytes.Code is not null)
        {
            return Fail<ImportPreviewDto>(readBytes.Code, readBytes.Detail!, 400);
        }

        var parsed = CustomerImportFile.Read(readBytes.Data!, fileName);
        if (parsed.Code is not null)
        {
            return Fail<ImportPreviewDto>(parsed.Code, parsed.Detail!, 400);
        }

        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var now = _clock.UtcNow;
        var import = CustomerImport.Create(
            IdGenerator.NewId(),
            _currentUser.BusinessId!,
            _currentUser.UserId!,
            CustomerImportRules.CleanFileName(fileName),
            parsed.Table!.Rows.Count,
            readBytes.Data!,
            now);
        _db.CustomerImports.Add(import);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ImportCall<ImportPreviewDto>.Success(ToPreview(import, parsed.Table));
    }

    public async Task<ImportCall<ImportValidationDto>> ValidateAsync(
        string importId, ImportMappingRequest? mapping, CancellationToken cancellationToken = default)
    {
        var denied = Denied<ImportValidationDto>();
        if (denied is not null)
        {
            return denied;
        }

        if (!ValidId(importId))
        {
            return NotFound<ImportValidationDto>();
        }

        await SweepAsync(cancellationToken).ConfigureAwait(false);
        return await _db.InTransactionAsync(async ct =>
        {
            await _db.LockCustomerImportAsync(importId, ct).ConfigureAwait(false);
            var row = await _db.CustomerImports.FirstOrDefaultAsync(i => i.Id == importId, ct).ConfigureAwait(false);
            if (row is null)
            {
                return (NotFound<ImportValidationDto>(), false);
            }

            var blocked = await BlockedAsync<ImportValidationDto>(row, ct).ConfigureAwait(false);
            if (blocked is not null)
            {
                return blocked.Value;
            }

            if (row.Status == CustomerImport.Committed)
            {
                return (Fail<ImportValidationDto>(RecordErrorMessages.Validation, CustomerImportRules.AlreadySavedMessage, 400), false);
            }

            if (row.Status == CustomerImport.Undone)
            {
                return (Fail<ImportValidationDto>(CustomerImportRules.UndoneCode, CustomerImportRules.UndoneMessage, 400), false);
            }

            if (row.Status != CustomerImport.Previewed)
            {
                return (Fail<ImportValidationDto>(CustomerImportRules.ExpiredCode, CustomerImportRules.ExpiredMessage, 400), false);
            }

            if (row.FileBytes is null)
            {
                row.Expire();
                await _db.SaveChangesAsync(ct).ConfigureAwait(false);
                return (Fail<ImportValidationDto>(CustomerImportRules.ExpiredCode, CustomerImportRules.ExpiredMessage, 400), true);
            }

            var parsed = CustomerImportFile.Read(row.FileBytes, row.FileName);
            if (parsed.Code is not null)
            {
                return (Fail<ImportValidationDto>(parsed.Code, parsed.Detail!, 400), false);
            }

            if (CustomerImportRules.MappingError(mapping, parsed.Table!.Columns.Count) is { } mappingError)
            {
                return (Fail<ImportValidationDto>(CustomerImportRules.MappingCode, mappingError, 400), false);
            }

            var classified = await ClassifyAsync(parsed.Table, mapping!, ct).ConfigureAwait(false);
            var problems = ProblemRows(classified);
            row.RememberMapping(JsonSerializer.Serialize(new CustomerImportStoredMap
            {
                Name = mapping!.Name!.Value,
                Phone = mapping.Phone!.Value,
                Email = mapping.Email,
                Notes = mapping.Notes
            }, Json));
            row.RememberResult(JsonSerializer.Serialize(new CustomerImportStored { Problems = problems.Count, ProblemRows = problems }, Json));
            await _db.SaveChangesAsync(ct).ConfigureAwait(false);
            return (ImportCall<ImportValidationDto>.Success(ToValidation(row.Id, classified)), true);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ImportCall<ImportCommitDto>> CommitAsync(string importId, string? duplicates, CancellationToken cancellationToken = default)
    {
        var denied = Denied<ImportCommitDto>();
        if (denied is not null)
        {
            return denied;
        }

        if (!CustomerImportRules.TryChoice(duplicates, out var fill))
        {
            return Fail<ImportCommitDto>(RecordErrorMessages.Validation, CustomerImportRules.BadChoiceMessage, 400);
        }

        if (!ValidId(importId))
        {
            return NotFound<ImportCommitDto>();
        }

        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var work = await _db.InTransactionAsync(async ct =>
        {
            await _db.LockCustomerImportAsync(importId, ct).ConfigureAwait(false);
            var row = await _db.CustomerImports.FirstOrDefaultAsync(i => i.Id == importId, ct).ConfigureAwait(false);
            if (row is null)
            {
                return (new CommitWork(NotFound<ImportCommitDto>(), false), false);
            }

            if (row.Status == CustomerImport.Committed && !PastUndo(row, _clock.UtcNow))
            {
                var stored = ReadStored(row.ResultJson);
                if (stored is null)
                {
                    return (new CommitWork(Fail<ImportCommitDto>(RecordErrorMessages.Validation, CustomerImportRules.AlreadySavedMessage, 400), false), false);
                }

                return (new CommitWork(ImportCall<ImportCommitDto>.Success(ToCommit(row.Id, stored)), false), false);
            }

            var blocked = await BlockedAsync<ImportCommitDto>(row, ct).ConfigureAwait(false);
            if (blocked is not null)
            {
                return (new CommitWork(blocked.Value.Result, false), blocked.Value.Commit);
            }

            if (row.Status == CustomerImport.Undone)
            {
                return (new CommitWork(Fail<ImportCommitDto>(CustomerImportRules.UndoneCode, CustomerImportRules.UndoneMessage, 400), false), false);
            }

            if (row.Status != CustomerImport.Previewed || row.FileBytes is null)
            {
                if (row.Status != CustomerImport.Expired)
                {
                    row.Expire();
                    await _db.SaveChangesAsync(ct).ConfigureAwait(false);
                    return (new CommitWork(Fail<ImportCommitDto>(CustomerImportRules.ExpiredCode, CustomerImportRules.ExpiredMessage, 400), false), true);
                }

                return (new CommitWork(Fail<ImportCommitDto>(CustomerImportRules.ExpiredCode, CustomerImportRules.ExpiredMessage, 400), false), false);
            }

            var map = ReadMap(row.MappingJson);
            if (map is null)
            {
                return (new CommitWork(Fail<ImportCommitDto>(CustomerImportRules.MappingCode, CustomerImportRules.MappingMessage, 400), false), false);
            }

            var parsed = CustomerImportFile.Read(row.FileBytes, row.FileName);
            if (parsed.Code is not null)
            {
                return (new CommitWork(Fail<ImportCommitDto>(parsed.Code, parsed.Detail!, 400), false), false);
            }

            var request = map.ToRequest();
            if (CustomerImportRules.MappingError(request, parsed.Table!.Columns.Count) is { } mappingError)
            {
                return (new CommitWork(Fail<ImportCommitDto>(CustomerImportRules.MappingCode, mappingError, 400), false), false);
            }

            var classified = await ClassifyAsync(parsed.Table, request, ct).ConfigureAwait(false);
            var saved = await SaveCustomersAsync(classified, fill, ct).ConfigureAwait(false);
            var storedResult = new CustomerImportStored
            {
                Added = saved.Added,
                Skipped = saved.Skipped,
                Filled = saved.Filled,
                Problems = saved.Problems,
                Choice = fill ? CustomerImportRules.FillChoice : CustomerImportRules.SkipChoice,
                Summary = CustomerImportRules.CommitSummary(saved.Added, saved.Skipped, saved.Filled, saved.Problems, fill),
                Created = saved.Created,
                ProblemRows = ProblemRows(classified)
            };
            row.MarkCommitted(JsonSerializer.Serialize(storedResult, Json), _clock.UtcNow);
            await _db.SaveChangesAsync(ct).ConfigureAwait(false);
            return (new CommitWork(ImportCall<ImportCommitDto>.Success(ToCommit(row.Id, storedResult)), true, row.FileName), true);
        }, cancellationToken).ConfigureAwait(false);

        if (work.WriteAudit)
        {
            await WriteImportedAsync(importId, work.FileName, work.Call.Value!, cancellationToken).ConfigureAwait(false);
        }

        return work.Call;
    }

    public async Task<ImportCall<ImportUndoDto>> UndoAsync(string importId, CancellationToken cancellationToken = default)
    {
        var denied = Denied<ImportUndoDto>();
        if (denied is not null)
        {
            return denied;
        }

        if (!ValidId(importId))
        {
            return NotFound<ImportUndoDto>();
        }

        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var work = await _db.InTransactionAsync(async ct =>
        {
            await _db.LockCustomerImportAsync(importId, ct).ConfigureAwait(false);
            var row = await _db.CustomerImports.FirstOrDefaultAsync(i => i.Id == importId, ct).ConfigureAwait(false);
            if (row is null)
            {
                return (new UndoWork(NotFound<ImportUndoDto>(), false), false);
            }

            if (row.Status == CustomerImport.Undone)
            {
                var previous = ReadStored(row.ResultJson);
                var alreadyRemoved = previous?.Removed ?? 0;
                var alreadyKept = previous?.Kept ?? 0;
                var summary = previous?.UndoSummary ?? CustomerImportRules.UndoSummary(alreadyRemoved, alreadyKept);
                return (new UndoWork(ImportCall<ImportUndoDto>.Success(new ImportUndoDto(row.Id, alreadyRemoved, alreadyKept, summary)), false), false);
            }

            var blocked = await BlockedAsync<ImportUndoDto>(row, ct).ConfigureAwait(false);
            if (blocked is not null)
            {
                return (new UndoWork(blocked.Value.Result, false), blocked.Value.Commit);
            }

            if (row.Status != CustomerImport.Committed)
            {
                return (new UndoWork(Fail<ImportUndoDto>(RecordErrorMessages.Validation, CustomerImportRules.NothingAddedMessage, 400), false), false);
            }

            var stored = ReadStored(row.ResultJson) ?? new CustomerImportStored();
            var createdIds = stored.Created.Select(c => c.CustomerId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            var busy = await BusyIdsAsync(createdIds, ct).ConfigureAwait(false);
            var remove = createdIds.Where(id => !busy.Contains(id)).ToList();
            var removed = 0;
            for (var i = 0; i < remove.Count; i += CustomerImportRules.PhoneLookupChunk)
            {
                var chunk = remove.Skip(i).Take(CustomerImportRules.PhoneLookupChunk).ToArray();
                var customers = await _db.Customers.Where(c => chunk.Contains(c.Id)).ToListAsync(ct).ConfigureAwait(false);
                removed += customers.Count;
                _db.Customers.RemoveRange(customers);
            }

            if (removed > 0)
            {
                await _db.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            var kept = createdIds.Count(id => busy.Contains(id));
            stored.Removed = removed;
            stored.Kept = kept;
            stored.Undone = true;
            stored.UndoSummary = CustomerImportRules.UndoSummary(removed, kept);
            row.MarkUndone(JsonSerializer.Serialize(stored, Json));
            await _db.SaveChangesAsync(ct).ConfigureAwait(false);
            return (new UndoWork(ImportCall<ImportUndoDto>.Success(new ImportUndoDto(row.Id, removed, kept, stored.UndoSummary)), true, row.FileName), true);
        }, cancellationToken).ConfigureAwait(false);

        if (work.WriteAudit)
        {
            await _audit.WriteAsync(
                new AuditEntry(
                    AuditActions.CustomersImportUndone,
                    "Removed " + work.Call.Value!.Removed.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " customers from an import of " + work.FileName + ". "
                        + work.Call.Value.Kept.ToString(System.Globalization.CultureInfo.InvariantCulture) + " kept.",
                    _currentUser.BusinessId,
                    _currentUser.UserId,
                    _currentUser.Role,
                    "customer_import",
                    importId),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        return work.Call;
    }

    public async Task<ImportCall<IReadOnlyList<ImportCheckedRowDto>>> ProblemsAsync(string importId, CancellationToken cancellationToken = default)
    {
        var denied = Denied<IReadOnlyList<ImportCheckedRowDto>>();
        if (denied is not null)
        {
            return denied;
        }

        if (!ValidId(importId))
        {
            return NotFound<IReadOnlyList<ImportCheckedRowDto>>();
        }

        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var row = await _db.CustomerImports.AsNoTracking()
            .Where(i => i.Id == importId)
            .Select(i => new ImportHead(i.Status, i.CreatedAtUtc, i.CommittedAtUtc, i.ResultJson))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            return NotFound<IReadOnlyList<ImportCheckedRowDto>>();
        }

        if (ShouldExpire(row, _clock.UtcNow))
        {
            await _db.InTransactionAsync(async ct =>
            {
                await _db.LockCustomerImportAsync(importId, ct).ConfigureAwait(false);
                var tracked = await _db.CustomerImports.FirstOrDefaultAsync(i => i.Id == importId, ct).ConfigureAwait(false);
                if (tracked is not null && ShouldExpire(tracked, _clock.UtcNow))
                {
                    tracked.Expire();
                    await _db.SaveChangesAsync(ct).ConfigureAwait(false);
                    return (true, true);
                }

                return (false, false);
            }, cancellationToken).ConfigureAwait(false);
            if (row.CommittedAtUtc is null)
            {
                return Fail<IReadOnlyList<ImportCheckedRowDto>>(CustomerImportRules.ExpiredCode, CustomerImportRules.ExpiredMessage, 400);
            }
        }

        if (row.Status == CustomerImport.Expired && row.CommittedAtUtc is null)
        {
            return Fail<IReadOnlyList<ImportCheckedRowDto>>(CustomerImportRules.ExpiredCode, CustomerImportRules.ExpiredMessage, 400);
        }

        var stored = ReadStored(row.ResultJson);
        IReadOnlyList<ImportCheckedRowDto> problems = stored is null
            ? []
            : stored.ProblemRows.Select(p => new ImportCheckedRowDto(p.Row, p.Name, p.Phone, p.Email, p.Notes, p.Problem)).ToList();
        return ImportCall<IReadOnlyList<ImportCheckedRowDto>>.Success(problems);
    }

    private async Task<IReadOnlyList<ClassifiedImportRow>> ClassifyAsync(ImportTable table, ImportMappingRequest mapping, CancellationToken cancellationToken)
    {
        var phones = new List<string>();
        var phoneIndex = mapping.Phone!.Value;
        foreach (var row in table.Rows)
        {
            var phone = (uint)phoneIndex < (uint)row.Cells.Count ? row.Cells[phoneIndex].Trim() : string.Empty;
            if (PhoneNumbers.Check(phone) is null)
            {
                phones.Add(PhoneNumbers.Normalize(phone));
            }
        }

        var existing = new Dictionary<string, ImportExistingCustomer>(StringComparer.Ordinal);
        var distinct = phones.Distinct(StringComparer.Ordinal).ToArray();
        for (var i = 0; i < distinct.Length; i += CustomerImportRules.PhoneLookupChunk)
        {
            var chunk = distinct.Skip(i).Take(CustomerImportRules.PhoneLookupChunk).ToArray();
            var found = await _db.Customers.AsNoTracking()
                .Where(c => chunk.Contains(c.Phone))
                .OrderBy(c => c.Id)
                .Select(c => new ImportExistingCustomer(c.Id, c.Name, c.Phone, c.Email, c.Notes))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var customer in found)
            {
                existing.TryAdd(PhoneNumbers.Normalize(customer.Phone), customer);
            }
        }

        return CustomerImportRules.Classify(table.Rows, mapping, existing);
    }

    private async Task<SaveCounts> SaveCustomersAsync(IReadOnlyList<ClassifiedImportRow> rows, bool fill, CancellationToken cancellationToken)
    {
        var tracked = new Dictionary<string, Customer>(StringComparer.Ordinal);
        if (fill)
        {
            var ids = rows.Where(r => r.Kind == ImportRowKind.Duplicate && r.ExistingId is not null)
                .Select(r => r.ExistingId!)
                .Distinct()
                .ToArray();
            for (var i = 0; i < ids.Length; i += CustomerImportRules.PhoneLookupChunk)
            {
                var chunk = ids.Skip(i).Take(CustomerImportRules.PhoneLookupChunk).ToArray();
                var found = await _db.Customers.Where(c => chunk.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
                foreach (var customer in found)
                {
                    tracked[customer.Id] = customer;
                }
            }
        }

        var now = _clock.UtcNow;
        var businessId = _currentUser.BusinessId!;
        var created = new List<CustomerImportStoredCreated>();
        var added = 0;
        var skipped = 0;
        var filled = 0;
        var problems = 0;
        var pending = 0;
        foreach (var row in rows)
        {
            if (row.Kind == ImportRowKind.New)
            {
                var customer = Customer.Create(IdGenerator.NewId(), businessId, row.Name, row.Phone, row.Notes, null, now, row.Email);
                _db.Customers.Add(customer);
                created.Add(new CustomerImportStoredCreated { Row = row.Row, CustomerId = customer.Id });
                added++;
                pending++;
            }
            else if (row.Kind == ImportRowKind.Duplicate)
            {
                if (fill && row.ExistingId is not null && tracked.TryGetValue(row.ExistingId, out var existing) && Fill(existing, row, now))
                {
                    filled++;
                    pending++;
                }
                else
                {
                    skipped++;
                }
            }
            else
            {
                problems++;
            }

            if (pending >= CustomerImportRules.BatchSize)
            {
                await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                pending = 0;
            }
        }

        if (pending > 0)
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new SaveCounts(added, skipped, filled, problems, created);
    }

    private static bool Fill(Customer existing, ClassifiedImportRow row, DateTimeOffset now)
    {
        var nextEmail = string.IsNullOrWhiteSpace(existing.Email) ? row.Email : existing.Email;
        var nextNotes = string.IsNullOrWhiteSpace(existing.Notes) ? row.Notes : existing.Notes;
        var emailSame = string.Equals(existing.Email ?? string.Empty, nextEmail ?? string.Empty, StringComparison.Ordinal);
        var notesSame = string.Equals(existing.Notes ?? string.Empty, nextNotes ?? string.Empty, StringComparison.Ordinal);
        if (emailSame && notesSame)
        {
            return false;
        }

        existing.Update(existing.Name, existing.Phone, nextNotes, existing.PhotoRef, now, nextEmail);
        return true;
    }

    private async Task<HashSet<string>> BusyIdsAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        var busy = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < ids.Count; i += CustomerImportRules.PhoneLookupChunk)
        {
            var chunk = ids.Skip(i).Take(CustomerImportRules.PhoneLookupChunk).ToArray();
            var orders = await _db.Orders.AsNoTracking().Where(o => chunk.Contains(o.CustomerId)).Select(o => o.CustomerId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
            var measurements = await _db.MeasurementProfiles.AsNoTracking().Where(m => chunk.Contains(m.CustomerId)).Select(m => m.CustomerId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
            var payments = await _db.Payments.AsNoTracking().Where(p => chunk.Contains(p.CustomerId)).Select(p => p.CustomerId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var id in orders)
            {
                busy.Add(id);
            }

            foreach (var id in measurements)
            {
                busy.Add(id);
            }

            foreach (var id in payments)
            {
                busy.Add(id);
            }
        }

        return busy;
    }

    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var previewCutoff = now - CustomerImport.PreviewLifetime;
        var undoCutoff = now - CustomerImport.UndoWindow;
        await _db.CustomerImports
            .Where(i => i.Status == CustomerImport.Previewed && i.CreatedAtUtc <= previewCutoff)
            .ExecuteUpdateAsync(
                s => s.SetProperty(i => i.Status, CustomerImport.Expired).SetProperty(i => i.FileBytes, (byte[]?)null),
                cancellationToken)
            .ConfigureAwait(false);
        await _db.CustomerImports
            .Where(i => i.Status == CustomerImport.Committed && i.CommittedAtUtc != null && i.CommittedAtUtc <= undoCutoff)
            .ExecuteUpdateAsync(
                s => s.SetProperty(i => i.Status, CustomerImport.Expired).SetProperty(i => i.FileBytes, (byte[]?)null),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Persists expiry and returns the error tuple when this import can no longer be changed. Null when it is still open.</summary>
    private async Task<(ImportCall<T> Result, bool Commit)?> BlockedAsync<T>(CustomerImport row, CancellationToken cancellationToken)
    {
        if (!ShouldExpire(row, _clock.UtcNow))
        {
            return null;
        }

        row.Expire();
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (Fail<T>(CustomerImportRules.ExpiredCode, CustomerImportRules.ExpiredMessage, 400), true);
    }

    private async Task WriteImportedAsync(string importId, string? fileName, ImportCommitDto committed, CancellationToken cancellationToken)
    {
        await _audit.WriteAsync(
            new AuditEntry(
                AuditActions.CustomersImported,
                "Imported " + committed.Added.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " customers from " + (string.IsNullOrEmpty(fileName) ? "customers.csv" : fileName) + ".",
                _currentUser.BusinessId,
                _currentUser.UserId,
                _currentUser.Role,
                "customer_import",
                importId),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static ImportPreviewDto ToPreview(CustomerImport import, ImportTable table)
    {
        var suggested = CustomerImportRules.Suggest(table.Columns);
        var rows = new List<ImportPreviewRowDto>(Math.Min(CustomerImportRules.PreviewRows, table.Rows.Count));
        foreach (var row in table.Rows)
        {
            if (rows.Count == CustomerImportRules.PreviewRows)
            {
                break;
            }

            rows.Add(new ImportPreviewRowDto(row.Number, row.Cells));
        }

        return new ImportPreviewDto(
            import.Id,
            import.FileName,
            table.Columns,
            suggested,
            rows,
            new ImportStatsDto(table.Rows.Count, table.Columns.Count));
    }

    private static ImportValidationDto ToValidation(string importId, IReadOnlyList<ClassifiedImportRow> rows)
    {
        var mapped = new List<ImportCheckedRowDto>(rows.Count);
        var news = 0;
        var already = 0;
        var problems = 0;
        foreach (var row in rows)
        {
            if (row.Kind == ImportRowKind.New)
            {
                news++;
            }
            else if (row.Kind == ImportRowKind.Duplicate)
            {
                already++;
            }
            else
            {
                problems++;
            }

            mapped.Add(new ImportCheckedRowDto(row.Row, row.Name, row.Phone, row.Email, row.Notes, row.Result));
        }

        return new ImportValidationDto(importId, news, already, problems, mapped);
    }

    private static ImportCommitDto ToCommit(string importId, CustomerImportStored stored) =>
        new(importId, stored.Added, stored.Skipped, stored.Filled, stored.Problems, stored.Summary);

    private static List<CustomerImportStoredProblem> ProblemRows(IReadOnlyList<ClassifiedImportRow> rows)
    {
        var list = new List<CustomerImportStoredProblem>();
        foreach (var row in rows)
        {
            if (row.Kind is not (ImportRowKind.Problem or ImportRowKind.InFile))
            {
                continue;
            }

            list.Add(new CustomerImportStoredProblem
            {
                Row = row.Row,
                Name = row.Name,
                Phone = row.Phone,
                Email = row.Email,
                Notes = row.Notes,
                Problem = row.Result
            });
        }

        return list;
    }

    private static bool ShouldExpire(CustomerImport row, DateTimeOffset now) =>
        (row.Status == CustomerImport.Previewed && now >= row.CreatedAtUtc + CustomerImport.PreviewLifetime)
        || (row.Status == CustomerImport.Committed && row.CommittedAtUtc is { } committed && now >= committed + CustomerImport.UndoWindow);

    private static bool ShouldExpire(ImportHead row, DateTimeOffset now) =>
        (row.Status == CustomerImport.Previewed && now >= row.CreatedAtUtc + CustomerImport.PreviewLifetime)
        || (row.Status == CustomerImport.Committed && row.CommittedAtUtc is { } committed && now >= committed + CustomerImport.UndoWindow);

    private static bool PastUndo(CustomerImport row, DateTimeOffset now) =>
        row.CommittedAtUtc is { } committed && now >= committed + CustomerImport.UndoWindow;

    private static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= FieldLimits.Id;

    private ImportCall<T>? Denied<T>()
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId) || string.IsNullOrEmpty(_currentUser.UserId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        if (!PaymentRules.CanManage(_currentUser.Role))
        {
            return Fail<T>(CustomerImportRules.ForbiddenCode, CustomerImportRules.ForbiddenMessage, 403);
        }

        return null;
    }

    private static ImportCall<T> NotFound<T>() =>
        Fail<T>(CustomerImportRules.NotFoundCode, CustomerImportRules.NotFoundMessage, 404);

    private static ImportCall<T> Fail<T>(string code, string detail, int status) =>
        ImportCall<T>.Fail(code, detail, status);

    private static async Task<(byte[]? Data, string? Code, string? Detail)> ReadBytesAsync(Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var block = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(block, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > CustomerImportRules.MaxFileBytes)
            {
                return (null, CustomerImportRules.TooBigCode, CustomerImportRules.TooBigMessage);
            }

            buffer.Write(block, 0, read);
        }

        return (buffer.ToArray(), null, null);
    }

    private static CustomerImportStored? ReadStored(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new CustomerImportStored();
        }

        try
        {
            return JsonSerializer.Deserialize<CustomerImportStored>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static CustomerImportStoredMap? ReadMap(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<CustomerImportStoredMap>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record CommitWork(ImportCall<ImportCommitDto> Call, bool WriteAudit, string? FileName = null);

    private sealed record UndoWork(ImportCall<ImportUndoDto> Call, bool WriteAudit, string? FileName = null);

    private sealed record SaveCounts(int Added, int Skipped, int Filled, int Problems, List<CustomerImportStoredCreated> Created);

    private sealed record ImportHead(string Status, DateTimeOffset CreatedAtUtc, DateTimeOffset? CommittedAtUtc, string? ResultJson);
}

internal sealed class CustomerImportStoredMap
{
    public int Name { get; set; }
    public int Phone { get; set; }
    public int? Email { get; set; }
    public int? Notes { get; set; }

    public ImportMappingRequest ToRequest() => new()
    {
        Name = Name,
        Phone = Phone,
        Email = Email,
        Notes = Notes
    };
}

internal sealed class CustomerImportStored
{
    public int Added { get; set; }
    public int Skipped { get; set; }
    public int Filled { get; set; }
    public int Problems { get; set; }
    public string Choice { get; set; } = CustomerImportRules.SkipChoice;
    public string Summary { get; set; } = string.Empty;
    public List<CustomerImportStoredCreated> Created { get; set; } = [];
    public List<CustomerImportStoredProblem> ProblemRows { get; set; } = [];
    public int Removed { get; set; }
    public int Kept { get; set; }
    public bool Undone { get; set; }
    public string? UndoSummary { get; set; }
}

internal sealed class CustomerImportStoredCreated
{
    public int Row { get; set; }
    public string CustomerId { get; set; } = string.Empty;
}

internal sealed class CustomerImportStoredProblem
{
    public int Row { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public string Problem { get; set; } = string.Empty;
}
