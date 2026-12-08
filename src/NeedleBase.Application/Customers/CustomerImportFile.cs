using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace NeedleBase.Application.Customers;

/// <summary>One parsed spreadsheet. Row numbers are the spreadsheet's own numbers; blank rows are already dropped.</summary>
public sealed record ImportSourceRow(int Number, IReadOnlyList<string> Cells);

public sealed record ImportTable(IReadOnlyList<string> Columns, IReadOnlyList<ImportSourceRow> Rows);

public sealed record ImportRead(ImportTable? Table, string? Code, string? Detail)
{
    public static ImportRead Ok(ImportTable table) => new(table, null, null);

    public static ImportRead Fail(string code, string detail) => new(null, code, detail);
}

/// <summary>
/// Reads a CSV or the first sheet of an .xlsx file. No extra package: Excel is zip plus XML, and Windows-1252
/// is a small map for bytes that are not valid UTF-8.
/// </summary>
public static class CustomerImportFile
{
    public static ImportRead Read(byte[] bytes, string? fileName)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (!CustomerImportRules.AllowedExtension(fileName))
        {
            return ImportRead.Fail(CustomerImportRules.FileTypeCode, CustomerImportRules.FileTypeMessage);
        }

        if (bytes.Length == 0)
        {
            return ImportRead.Fail(CustomerImportRules.EmptyCode, CustomerImportRules.EmptyMessage);
        }

        if (bytes.Length > CustomerImportRules.MaxFileBytes)
        {
            return ImportRead.Fail(CustomerImportRules.TooBigCode, CustomerImportRules.TooBigMessage);
        }

        var excelName = Path.GetExtension(fileName ?? string.Empty).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);
        if (excelName || IsZip(bytes))
        {
            return ReadXlsx(bytes);
        }

        var text = DecodeText(bytes);
        return FromGrid(ParseCsv(text));
    }

    internal static ImportRead FromGrid(IReadOnlyList<(int Number, IReadOnlyList<string> Cells)> grid)
    {
        var kept = new List<(int Number, IReadOnlyList<string> Cells)>();
        foreach (var row in grid)
        {
            if (IsBlank(row.Cells))
            {
                continue;
            }

            if (row.Cells.Count > CustomerImportRules.MaxColumns)
            {
                return ImportRead.Fail(CustomerImportRules.TooBigCode, CustomerImportRules.TooManyColumnsMessage);
            }

            kept.Add(row);
            if (kept.Count > CustomerImportRules.MaxRows + 1)
            {
                return ImportRead.Fail(CustomerImportRules.TooBigCode, CustomerImportRules.TooBigMessage);
            }
        }

        if (kept.Count <= 1)
        {
            return ImportRead.Fail(CustomerImportRules.EmptyCode, CustomerImportRules.EmptyMessage);
        }

        var width = 0;
        foreach (var row in kept)
        {
            if (row.Cells.Count > width)
            {
                width = row.Cells.Count;
            }
        }

        if (width > CustomerImportRules.MaxColumns)
        {
            return ImportRead.Fail(CustomerImportRules.TooBigCode, CustomerImportRules.TooManyColumnsMessage);
        }

        var header = kept[0].Cells;
        var columns = new string[width];
        for (var i = 0; i < width; i++)
        {
            columns[i] = CustomerImportRules.ColumnLabel(i < header.Count ? header[i] : string.Empty, i + 1);
        }

        var data = new List<ImportSourceRow>(kept.Count - 1);
        for (var r = 1; r < kept.Count; r++)
        {
            var source = kept[r].Cells;
            var cells = new string[width];
            for (var i = 0; i < width; i++)
            {
                cells[i] = i < source.Count ? source[i] : string.Empty;
            }

            data.Add(new ImportSourceRow(kept[r].Number, cells));
        }

        return ImportRead.Ok(new ImportTable(columns, data));
    }

    private static bool IsBlank(IReadOnlyList<string> cells)
    {
        foreach (var cell in cells)
        {
            if (!string.IsNullOrWhiteSpace(cell))
            {
                return false;
            }
        }

        return true;
    }

    private static List<(int Number, IReadOnlyList<string> Cells)> ParseCsv(string text)
    {
        var delimiter = PickDelimiter(text);
        var grid = new List<(int, IReadOnlyList<string>)>();
        var field = new StringBuilder();
        var record = new List<string>();
        var inQuotes = false;
        var number = 1;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }

                continue;
            }

            if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == delimiter)
            {
                record.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                record.Add(field.ToString());
                field.Clear();
                grid.Add((number, record));
                record = [];
                number++;
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || record.Count > 0)
        {
            record.Add(field.ToString());
            grid.Add((number, record));
        }

        return grid;
    }

    private static char PickDelimiter(string text)
    {
        var quotes = false;
        var commas = 0;
        var semis = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                if (quotes && i + 1 < text.Length && text[i + 1] == '"')
                {
                    i++;
                    continue;
                }

                quotes = !quotes;
                continue;
            }

            if (quotes)
            {
                continue;
            }

            if (c is '\n' or '\r')
            {
                break;
            }

            if (c == ',')
            {
                commas++;
            }
            else if (c == ';')
            {
                semis++;
            }
        }

        return commas == 0 && semis > 0 ? ';' : ',';
    }

    private static string DecodeText(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return StrictUtf8(bytes.AsSpan(3)) ?? Windows1252.GetString(bytes.AsSpan(3));
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        return StrictUtf8(bytes) ?? Windows1252.GetString(bytes);
    }

    private static string? StrictUtf8(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static bool IsZip(byte[] bytes) =>
        bytes.Length >= 4 && bytes[0] == 0x50 && bytes[1] == 0x4B && bytes[2] is 0x03 or 0x05 or 0x07;

    private static ImportRead ReadXlsx(byte[] bytes)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read, leaveOpen: false);
            var used = 0;
            var workbook = ReadEntry(zip, "xl/workbook.xml", ref used);
            if (workbook is null)
            {
                return used > CustomerImportRules.ZipReadBudget
                    ? ImportRead.Fail(CustomerImportRules.TooBigCode, CustomerImportRules.TooBigMessage)
                    : ImportRead.Fail(CustomerImportRules.FileTypeCode, CustomerImportRules.FileTypeMessage);
            }

            var rels = ReadEntry(zip, "xl/_rels/workbook.xml.rels", ref used);
            if (rels is null || used > CustomerImportRules.ZipReadBudget)
            {
                return OverBudget(used);
            }

            var sheetPath = FirstSheetPath(workbook, rels);
            if (sheetPath is null)
            {
                return ImportRead.Fail(CustomerImportRules.FileTypeCode, CustomerImportRules.FileTypeMessage);
            }

            var shared = new List<string>();
            var sharedBytes = ReadEntry(zip, "xl/sharedStrings.xml", ref used);
            if (used > CustomerImportRules.ZipReadBudget)
            {
                return OverBudget(used);
            }

            if (sharedBytes is not null)
            {
                foreach (var item in XDocument.Parse(Encoding.UTF8.GetString(sharedBytes)).Descendants())
                {
                    if (item.Name.LocalName != "si")
                    {
                        continue;
                    }

                    var sb = new StringBuilder();
                    foreach (var text in item.Descendants())
                    {
                        if (text.Name.LocalName == "t")
                        {
                            sb.Append(text.Value);
                        }
                    }

                    shared.Add(sb.ToString());
                }
            }

            var sheetBytes = ReadEntry(zip, sheetPath, ref used);
            if (sheetBytes is null || used > CustomerImportRules.ZipReadBudget)
            {
                return OverBudget(used);
            }

            return FromGrid(ReadSheet(XDocument.Parse(Encoding.UTF8.GetString(sheetBytes)), shared));
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or DecoderFallbackException)
        {
            return ImportRead.Fail(CustomerImportRules.FileTypeCode, CustomerImportRules.FileTypeMessage);
        }
    }

    private static ImportRead OverBudget(int used) =>
        used > CustomerImportRules.ZipReadBudget
            ? ImportRead.Fail(CustomerImportRules.TooBigCode, CustomerImportRules.TooBigMessage)
            : ImportRead.Fail(CustomerImportRules.FileTypeCode, CustomerImportRules.FileTypeMessage);

    private static List<(int Number, IReadOnlyList<string> Cells)> ReadSheet(XDocument sheet, IReadOnlyList<string> shared)
    {
        var grid = new List<(int, IReadOnlyList<string>)>();
        var fallback = 0;
        foreach (var row in sheet.Descendants())
        {
            if (row.Name.LocalName != "row")
            {
                continue;
            }

            fallback++;
            var number = fallback;
            var marker = row.Attribute("r")?.Value;
            if (int.TryParse(marker, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
            {
                number = parsed;
            }

            var byColumn = new Dictionary<int, string>();
            var max = -1;
            foreach (var cell in row.Elements())
            {
                if (cell.Name.LocalName != "c")
                {
                    continue;
                }

                var index = ColumnIndex(cell.Attribute("r")?.Value);
                if (index < 0)
                {
                    index = max + 1;
                }

                if (index >= CustomerImportRules.MaxColumns)
                {
                    byColumn[CustomerImportRules.MaxColumns] = "x";
                    max = CustomerImportRules.MaxColumns;
                    continue;
                }

                byColumn[index] = CellText(cell, shared);
                if (index > max)
                {
                    max = index;
                }
            }

            if (max < 0)
            {
                grid.Add((number, []));
                continue;
            }

            var cells = new string[max + 1];
            for (var i = 0; i <= max; i++)
            {
                cells[i] = byColumn.TryGetValue(i, out var value) ? value : string.Empty;
            }

            grid.Add((number, cells));
        }

        return grid;
    }

    private static string CellText(XElement cell, IReadOnlyList<string> shared)
    {
        var type = cell.Attribute("t")?.Value ?? string.Empty;
        if (type == "inlineStr")
        {
            var sb = new StringBuilder();
            foreach (var text in cell.Descendants())
            {
                if (text.Name.LocalName == "t")
                {
                    sb.Append(text.Value);
                }
            }

            return sb.ToString();
        }

        var cached = string.Empty;
        foreach (var child in cell.Elements())
        {
            if (child.Name.LocalName == "v")
            {
                cached = child.Value;
                break;
            }
        }

        if (type == "s" && int.TryParse(cached, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index)
            && (uint)index < (uint)shared.Count)
        {
            return shared[index];
        }

        return cached;
    }

    private static int ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return -1;
        }

        var col = 0;
        foreach (var ch in reference)
        {
            if (!char.IsLetter(ch))
            {
                break;
            }

            col = (col * 26) + (char.ToUpperInvariant(ch) - 'A' + 1);
        }

        return col == 0 ? -1 : col - 1;
    }

    private static string? FirstSheetPath(byte[] workbook, byte[] rels)
    {
        var book = XDocument.Parse(Encoding.UTF8.GetString(workbook));
        string? id = null;
        foreach (var sheet in book.Descendants())
        {
            if (sheet.Name.LocalName != "sheet")
            {
                continue;
            }

            foreach (var attribute in sheet.Attributes())
            {
                if (attribute.Name.LocalName == "id")
                {
                    id = attribute.Value;
                    break;
                }
            }

            break;
        }

        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var relationships = XDocument.Parse(Encoding.UTF8.GetString(rels));
        foreach (var rel in relationships.Descendants())
        {
            if (rel.Name.LocalName != "Relationship")
            {
                continue;
            }

            var relId = rel.Attribute("Id")?.Value;
            if (!string.Equals(relId, id, StringComparison.Ordinal))
            {
                continue;
            }

            var target = rel.Attribute("Target")?.Value?.Replace('\\', '/');
            if (string.IsNullOrEmpty(target) || target.Contains("..", StringComparison.Ordinal))
            {
                return null;
            }

            var path = target.TrimStart('/');
            if (!path.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
            {
                path = "xl/" + path;
            }

            return path;
        }

        return null;
    }

    private static byte[]? ReadEntry(ZipArchive zip, string path, ref int used)
    {
        ZipArchiveEntry? entry = null;
        foreach (var candidate in zip.Entries)
        {
            if (string.Equals(candidate.FullName.Replace('\\', '/'), path, StringComparison.OrdinalIgnoreCase))
            {
                entry = candidate;
                break;
            }
        }

        if (entry is null)
        {
            return null;
        }

        using var input = entry.Open();
        using var buffer = new MemoryStream();
        var block = new byte[81920];
        int read;
        while ((read = input.Read(block, 0, block.Length)) > 0)
        {
            used += read;
            if (used > CustomerImportRules.ZipReadBudget)
            {
                return null;
            }

            buffer.Write(block, 0, read);
        }

        return buffer.ToArray();
    }
}

/// <summary>Windows-1252 for bytes that are not valid UTF-8. ɛ and ɔ are not in this set.</summary>
internal static class Windows1252
{
    private static readonly char[] High =
    [
        '\u20AC', '\u0081', '\u201A', '\u0192', '\u201E', '\u2026', '\u2020', '\u2021',
        '\u02C6', '\u2030', '\u0160', '\u2039', '\u0152', '\u008D', '\u017D', '\u008F',
        '\u0090', '\u2018', '\u2019', '\u201C', '\u201D', '\u2022', '\u2013', '\u2014',
        '\u02DC', '\u2122', '\u0161', '\u203A', '\u0153', '\u009D', '\u017E', '\u0178'
    ];

    public static string GetString(ReadOnlySpan<byte> bytes)
    {
        var chars = new char[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            var b = bytes[i];
            chars[i] = b < 0x80 || b >= 0xA0 ? (char)b : High[b - 0x80];
        }

        return new string(chars);
    }
}
