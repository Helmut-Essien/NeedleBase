using System.Globalization;
using System.Text;

namespace NeedleBase.Application.Documents;

/// <summary>
/// One CSV cell. Text cells are guarded against spreadsheet formula injection (a leading <c>= + - @</c>, tab or
/// carriage return gets a <c>'</c> in front); numbers and dates are written plainly (invariant culture) so a
/// negative amount stays a number.
/// </summary>
public readonly record struct CsvCell
{
    private CsvCell(string value, bool raw)
    {
        Value = value;
        IsRaw = raw;
    }

    public string Value { get; }

    /// <summary>True for numbers and dates the writer made itself (never guarded).</summary>
    public bool IsRaw { get; }

    public static CsvCell Text(string? value) => new(value ?? string.Empty, raw: false);

    /// <summary>Money as a plain number: <c>1250.00</c> (two decimals, no currency sign, no thousands separator).</summary>
    public static CsvCell Amount(decimal value) => new(value.ToString("0.00", CultureInfo.InvariantCulture), raw: true);

    public static CsvCell Amount(decimal? value) => value is { } v ? Amount(v) : Empty;

    public static CsvCell Number(int value) => new(value.ToString(CultureInfo.InvariantCulture), raw: true);

    /// <summary>Sortable date: <c>yyyy-MM-dd</c>.</summary>
    public static CsvCell Date(DateOnly value) => new(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), raw: true);

    public static CsvCell Date(DateOnly? value) => value is { } v ? Date(v) : Empty;

    /// <summary>A UTC instant as its Accra calendar date (<c>yyyy-MM-dd</c>).</summary>
    public static CsvCell Date(DateTimeOffset utc) => Date(DateOnly.FromDateTime(Common.BusinessTime.ToLocal(utc).DateTime));

    public static CsvCell Empty { get; } = new(string.Empty, raw: true);

    public static implicit operator CsvCell(string? value) => Text(value);
}

/// <summary>
/// Streams a CSV file for spreadsheets (decided rules W4 in web-plan.md): UTF-8 with a byte-order mark so Excel on
/// Windows shows "GH₵" correctly, comma-separated, CRLF line ends, one header row, quotes only where needed, and a
/// row cap so a huge shop can never build an endless file. Rows go straight to the output stream (no buffering of
/// the whole file).
/// </summary>
public sealed class CsvWriter : IAsyncDisposable
{
    /// <summary>Default most data rows in one file (the header is not counted).</summary>
    public const int DefaultMaxRows = 10_000;

    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];
    private readonly StreamWriter _writer;
    private readonly int _columns;
    private bool _started;

    public CsvWriter(Stream output, IReadOnlyList<string> headers, int maxRows = DefaultMaxRows)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(headers);
        if (headers.Count == 0)
        {
            throw new ArgumentException("A CSV file needs at least one column.", nameof(headers));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxRows, 1);
        _writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 16 * 1024, leaveOpen: true)
        {
            NewLine = "\r\n",
        };
        Headers = headers;
        _columns = headers.Count;
        MaxRows = maxRows;
    }

    public IReadOnlyList<string> Headers { get; }
    public int MaxRows { get; }
    public int RowsWritten { get; private set; }

    /// <summary>True once a row was refused because the cap was reached (tell the user the file is not complete).</summary>
    public bool Truncated { get; private set; }

    /// <summary>Writes one data row (the header goes first automatically). Returns false, writing nothing, once the cap is reached.</summary>
    public async Task<bool> WriteRowAsync(IReadOnlyList<CsvCell> cells, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Count != _columns)
        {
            throw new ArgumentException($"Expected {_columns} cells but got {cells.Count}.", nameof(cells));
        }

        await StartAsync(cancellationToken).ConfigureAwait(false);
        if (RowsWritten >= MaxRows)
        {
            Truncated = true;
            return false;
        }

        await WriteLineAsync(cells.Select(Format), cancellationToken).ConfigureAwait(false);
        RowsWritten++;
        return true;
    }

    /// <summary>Writes the BOM and header even when there are no rows, then flushes.</summary>
    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        await StartAsync(cancellationToken).ConfigureAwait(false);
        await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await FlushAsync().ConfigureAwait(false);
        await _writer.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>The text exactly as written for one cell (guarded and quoted as needed).</summary>
    public static string Format(CsvCell cell)
    {
        var value = cell.Value ?? string.Empty;
        if (!cell.IsRaw && NeedsFormulaGuard(value))
        {
            value = "'" + value;
        }

        return NeedsQuotes(value) ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    internal static bool NeedsFormulaGuard(string value) =>
        value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r';

    private static bool NeedsQuotes(string value) =>
        value.Length > 0 && (value.IndexOfAny([',', '"', '\r', '\n']) >= 0 || value[0] == ' ' || value[^1] == ' ');

    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        await _writer.BaseStream.WriteAsync(Bom, cancellationToken).ConfigureAwait(false);
        await WriteLineAsync(Headers.Select(h => Format(CsvCell.Text(h))), cancellationToken).ConfigureAwait(false);
    }

    private Task WriteLineAsync(IEnumerable<string> cells, CancellationToken cancellationToken) =>
        _writer.WriteLineAsync(string.Join(',', cells).AsMemory(), cancellationToken);
}
