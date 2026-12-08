using System.IO.Compression;
using System.Text;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Customers;
using NeedleBase.Domain.Common;

namespace NeedleBase.Application.Tests;

public class CustomerImportRulesTests
{
    [Theory]
    [InlineData("Name", 0)]
    [InlineData("Customer", 0)]
    [InlineData("Client name", 0)]
    [InlineData("Full Name", 0)]
    public void Suggest_matches_name_aliases(string header, int expected)
    {
        var suggested = CustomerImportRules.Suggest([header, "Other"]);
        Assert.Equal(expected, suggested.Name);
    }

    [Theory]
    [InlineData("Phone", 0)]
    [InlineData("Mobile", 0)]
    [InlineData("Tel", 0)]
    [InlineData("Phone number", 0)]
    [InlineData("number", 0)]
    public void Suggest_matches_phone_aliases(string header, int expected)
    {
        var suggested = CustomerImportRules.Suggest([header, "Name"]);
        Assert.Equal(expected, suggested.Phone);
    }

    [Fact]
    public void Suggest_does_not_treat_order_number_as_phone()
    {
        var suggested = CustomerImportRules.Suggest(["Order number", "Name", "Mobile"]);
        Assert.Equal(2, suggested.Phone);
        Assert.Equal(1, suggested.Name);
    }

    [Theory]
    [InlineData("Email", 0)]
    [InlineData("E-mail", 0)]
    [InlineData("E Mail", 0)]
    public void Suggest_matches_email_aliases(string header, int expected)
    {
        Assert.Equal(expected, CustomerImportRules.Suggest([header]).Email);
    }

    [Theory]
    [InlineData("Notes", 0)]
    [InlineData("Comment", 0)]
    [InlineData("Comments", 0)]
    public void Suggest_matches_notes_aliases(string header, int expected)
    {
        Assert.Equal(expected, CustomerImportRules.Suggest([header]).Notes);
    }

    [Fact]
    public void Suggest_picks_the_first_matching_column()
    {
        var suggested = CustomerImportRules.Suggest(["Phone", "Mobile", "Name", "Client"]);
        Assert.Equal(0, suggested.Phone);
        Assert.Equal(2, suggested.Name);
    }

    [Fact]
    public void Empty_header_becomes_Column_n()
    {
        Assert.Equal("Column 2", CustomerImportRules.ColumnLabel("  ", 2));
        Assert.Equal("Name", CustomerImportRules.ColumnLabel("Name", 1));
    }

    [Fact]
    public void Mapping_needs_name_and_phone_on_different_columns()
    {
        Assert.Equal(CustomerImportRules.MappingMessage, CustomerImportRules.MappingError(new ImportMappingRequest(), 2));
        Assert.Equal(CustomerImportRules.MappingMessage, CustomerImportRules.MappingError(new ImportMappingRequest { Name = 0, Phone = 0 }, 2));
        Assert.Null(CustomerImportRules.MappingError(new ImportMappingRequest { Name = 0, Phone = 1 }, 2));
    }

    [Fact]
    public void Classify_reports_one_reason_in_order()
    {
        var rows = new[]
        {
            new ImportSourceRow(2, ["", "024 555 0001"]),
            new ImportSourceRow(3, [new string('A', FieldLimits.CustomerName + 1), "024 555 0002"]),
            new ImportSourceRow(4, ["Ama", "not-a-phone"]),
            new ImportSourceRow(5, ["Kojo", "024 555 0003", "bad email"]),
            new ImportSourceRow(6, ["Yaa", "024 555 0004", "", new string('N', FieldLimits.Notes + 1)])
        };
        var mapping = new ImportMappingRequest { Name = 0, Phone = 1, Email = 2, Notes = 3 };
        var classified = CustomerImportRules.Classify(rows, mapping, new Dictionary<string, ImportExistingCustomer>());
        Assert.Equal(CustomerImportRules.NameMissing, classified[0].Result);
        Assert.Equal(CustomerImportRules.NameTooLong, classified[1].Result);
        Assert.Equal(CustomerImportRules.PhoneInvalid, classified[2].Result);
        Assert.Equal(CustomerImportRules.EmailInvalid, classified[3].Result);
        Assert.Equal(CustomerImportRules.NotesTooLong, classified[4].Result);
    }

    [Fact]
    public void Classify_marks_db_and_in_file_duplicates()
    {
        var rows = new[]
        {
            new ImportSourceRow(2, ["Ama", "024 555 0123"]),
            new ImportSourceRow(3, ["Ama Again", "+233245550123"]),
            new ImportSourceRow(4, ["Existing", "020 111 2233"])
        };
        var mapping = new ImportMappingRequest { Name = 0, Phone = 1 };
        var existing = new Dictionary<string, ImportExistingCustomer>
        {
            [PhoneNumbers.Normalize("020 111 2233")] = new("c1", "Efua Mensah", PhoneNumbers.Normalize("020 111 2233"), null, null)
        };
        var classified = CustomerImportRules.Classify(rows, mapping, existing);
        Assert.Equal(ImportRowKind.New, classified[0].Kind);
        Assert.Equal(ImportRowKind.InFile, classified[1].Kind);
        Assert.Equal("Duplicate in file (row 2)", classified[1].Result);
        Assert.Equal(ImportRowKind.Duplicate, classified[2].Kind);
        Assert.Contains("Efua Mensah", classified[2].Result, StringComparison.Ordinal);
    }

    [Fact]
    public void Commit_summary_uses_singular_for_one_customer()
    {
        Assert.Equal(
            "1 customer added. 2 skipped (already in NeedleBase). 3 not added (problems).",
            CustomerImportRules.CommitSummary(1, 2, 0, 3, fill: false));
        Assert.Equal(
            "2 customers added. 1 already in NeedleBase, with a missing email or notes filled in. 0 skipped (already complete). 1 not added (problems).",
            CustomerImportRules.CommitSummary(2, 0, 1, 1, fill: true));
    }

    [Fact]
    public void Template_bytes_are_utf8_with_bom_and_the_example_rows()
    {
        var bytes = CustomerImportRules.TemplateBytes;
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("Name,Phone,Email,Notes", text, StringComparison.Ordinal);
        Assert.Contains("Ama Mensah,024 555 0123,ama@example.com,Prefers Saturday", text, StringComparison.Ordinal);
        Assert.Contains("Kojo Boateng,020 111 2233,,", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Csv_reads_bom_quotes_and_commas_in_names()
    {
        var csv = "\uFEFFName,Phone\r\n\"Mensah, Ama\",024 555 0123\r\n";
        var bytes = Encoding.UTF8.GetBytes(csv);
        bytes[0] = 0xEF;
        bytes[1] = 0xBB;
        bytes[2] = 0xBF;
        var read = CustomerImportFile.Read(bytes, "customers.csv");
        Assert.Null(read.Code);
        Assert.Equal(["Name", "Phone"], read.Table!.Columns);
        Assert.Equal(2, read.Table.Rows[0].Number);
        Assert.Equal("Mensah, Ama", read.Table.Rows[0].Cells[0]);
    }

    [Fact]
    public void Csv_uses_semicolon_when_the_header_has_no_comma()
    {
        var bytes = Encoding.UTF8.GetBytes("Name;Phone\nAma;024 555 0123\n");
        var read = CustomerImportFile.Read(bytes, "customers.csv");
        Assert.Null(read.Code);
        Assert.Equal("Ama", read.Table!.Rows[0].Cells[0]);
        Assert.Equal("024 555 0123", read.Table.Rows[0].Cells[1]);
    }

    [Fact]
    public void Invalid_utf8_falls_back_to_windows_1252()
    {
        // 0xE9 is é in Windows-1252 and not a valid UTF-8 start alone.
        var bytes = "Name,Phone\nJos"u8.ToArray().Concat(new byte[] { 0xE9 }).Concat(" Mensah,024 555 0123\n"u8.ToArray()).ToArray();
        var read = CustomerImportFile.Read(bytes, "customers.csv");
        Assert.Null(read.Code);
        Assert.Equal("José Mensah", read.Table!.Rows[0].Cells[0]);
    }

    [Fact]
    public void Utf8_keeps_open_e_and_open_o()
    {
        var text = "Name,Phone\nKwame Bɛɛma,024 555 0123\nƆkyeame,020 111 2233\n";
        var read = CustomerImportFile.Read(Encoding.UTF8.GetBytes(text), "customers.csv");
        Assert.Null(read.Code);
        Assert.Equal("Kwame Bɛɛma", read.Table!.Rows[0].Cells[0]);
        Assert.Equal("Ɔkyeame", read.Table.Rows[1].Cells[0]);
    }

    [Fact]
    public void Xlsx_first_sheet_is_read()
    {
        var bytes = BuildXlsx(
            ["Name", "Phone"],
            ["Ama Mensah", "024 555 0123"],
            ["Kojo Boateng", "020 111 2233"]);
        var read = CustomerImportFile.Read(bytes, "customers.xlsx");
        Assert.Null(read.Code);
        Assert.Equal(2, read.Table!.Rows.Count);
        Assert.Equal("Ama Mensah", read.Table.Rows[0].Cells[0]);
        Assert.Equal("020 111 2233", read.Table.Rows[1].Cells[1]);
    }

    [Fact]
    public void Empty_file_and_too_many_rows_have_stable_codes()
    {
        Assert.Equal(CustomerImportRules.EmptyCode, CustomerImportFile.Read("Name,Phone\n"u8.ToArray(), "customers.csv").Code);
        var sb = new StringBuilder("Name,Phone\n");
        for (var i = 0; i < CustomerImportRules.MaxRows + 1; i++)
        {
            sb.Append("Ama ").Append(i).Append(",024 555 ").Append(i.ToString("0000")).Append('\n');
        }

        Assert.Equal(CustomerImportRules.TooBigCode, CustomerImportFile.Read(Encoding.UTF8.GetBytes(sb.ToString()), "customers.csv").Code);
    }

    [Fact]
    public void Old_xls_extension_is_refused()
    {
        Assert.Equal(CustomerImportRules.FileTypeCode, CustomerImportFile.Read("Name,Phone\nAma,024\n"u8.ToArray(), "customers.xls").Code);
    }

    private static byte[] BuildXlsx(params string[][] rows)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                  <Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>
                </Types>
                """);
            Write(zip, "_rels/.rels",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            Write(zip, "xl/workbook.xml",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                          xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);
            Write(zip, "xl/_rels/workbook.xml.rels",
                """
                <?xml version="1.0" encoding="UTF-8"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                  <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings" Target="sharedStrings.xml"/>
                </Relationships>
                """);

            var shared = new List<string>();
            var sheet = new StringBuilder("""<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
            for (var r = 0; r < rows.Length; r++)
            {
                sheet.Append("<row r=\"").Append(r + 1).Append("\">");
                for (var c = 0; c < rows[r].Length; c++)
                {
                    var index = shared.Count;
                    shared.Add(rows[r][c]);
                    var col = (char)('A' + c);
                    sheet.Append("<c r=\"").Append(col).Append(r + 1).Append("\" t=\"s\"><v>")
                        .Append(index).Append("</v></c>");
                }

                sheet.Append("</row>");
            }

            sheet.Append("</sheetData></worksheet>");
            Write(zip, "xl/worksheets/sheet1.xml", sheet.ToString());

            var sharedXml = new StringBuilder();
            sharedXml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" count=\"")
                .Append(shared.Count).Append("\" uniqueCount=\"").Append(shared.Count).Append("\">");
            foreach (var value in shared)
            {
                sharedXml.Append("<si><t>").Append(System.Security.SecurityElement.Escape(value)).Append("</t></si>");
            }

            sharedXml.Append("</sst>");
            Write(zip, "xl/sharedStrings.xml", sharedXml.ToString());
        }

        return stream.ToArray();
    }

    private static void Write(ZipArchive zip, string path, string text)
    {
        var entry = zip.CreateEntry(path);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(text.Trim());
    }
}
