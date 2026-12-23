using System.IO.Compression;
using System.Text;
using HvacErp.Application.Common;

namespace HvacErp.Application.Tests.Import;

/// <summary>Tables people upload: a CSV file or the first sheet of a workbook, and nothing else.</summary>
public class UploadedTableTests
{
    private const string Ns = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

    /// <summary>A workbook as Excel writes it, with <paramref name="rows"/> on its first sheet (which is not <c>sheet1.xml</c>).</summary>
    internal static byte[] Workbook(string rows, string shared = "", string prolog = "")
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(xml);
            }
            Part("xl/workbook.xml", $"<workbook {Ns}><sheets><sheet name=\"A\" sheetId=\"1\" r:id=\"rId2\"/><sheet name=\"B\" sheetId=\"2\" r:id=\"rId1\"/></sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Target="worksheets/sheet2.xml"/></Relationships>
                """);
            Part("xl/worksheets/sheet1.xml", $"<worksheet {Ns}><sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>wrong sheet</v></c></row></sheetData></worksheet>");
            Part("xl/worksheets/sheet2.xml", $"{prolog}<worksheet {Ns}><sheetData>{rows}</sheetData></worksheet>");
            if (shared.Length > 0)
            {
                Part("xl/sharedStrings.xml", $"<sst {Ns}>{shared}</sst>");
            }
        }
        return file.ToArray();
    }

    private static Task<CsvTable> Read(byte[] bytes) => UploadedTable.ReadAsync(new MemoryStream(bytes));

    [Fact]
    public async Task A_workbook_is_read_from_its_first_sheet_with_gaps_formats_and_exact_numbers()
    {
        var table = await Read(Workbook(
            """
            <row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="s"><v>1</v></c><c r="D1" t="inlineStr"><is><t>kw</t></is></c></row>
            <row r="4"><c r="B4"><v>25</v></c><c r="D4"><v>6.7999999999999998</v></c></row>
            <row r="5"><c r="A5"/></row>
            <row r="6"><c r="A6" t="str"><f>A1</f><v> x </v></c><c r="D6" t="s"><v>99</v></c></row>
            """,
            "<si><r><t>out</t></r><r><t>door</t></r></si><si><t>size</t><rPh sb=\"0\" eb=\"1\"><t>aid</t></rPh></si>"));

        Assert.Equal(["outdoor", "size", "", "kw"], table.Header);
        Assert.Equal([4, 6], table.Rows.Select(r => r.Line));
        Assert.Equal(["", "25", "", "6.8"], table.Rows[0].Cells);
        Assert.Equal(["x", "", "", ""], table.Rows[1].Cells);
    }

    [Fact]
    public async Task A_csv_file_is_read_in_the_encodings_spreadsheets_write()
    {
        Assert.Equal("Unità", (await Read(Encoding.UTF8.GetBytes("\uFEFFa;b\n1;Unità"))).Rows[0][1]);
        Assert.Equal("Unità", (await Read(Encoding.Latin1.GetBytes("a;b\n1;Unità"))).Rows[0][1]);
        Assert.Empty((await Read([])).Header);
    }

    [Fact]
    public async Task What_is_not_a_table_or_is_out_of_measure_is_refused()
    {
        async Task Refused(byte[] file, string why) =>
            Assert.Contains(why, (await Assert.ThrowsAsync<BusinessRuleException>(() => Read(file))).Message);

        await Refused([0xD0, 0xCF, 0x11, 0xE0, 0, 0, 0], "neither");
        await Refused(Encoding.UTF8.GetBytes("a\n\"open"), "not closed");
        await Refused([.. "PK"u8, 3, 4, 9, 9], "cannot be read");
        await Refused(Workbook("<row>"), "cannot be read");
        await Refused(Workbook("<row r=\"1\"><c t=\"str\"><v>&x;</v></c></row>", prolog: "<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>"), "cannot be read");
        await Refused(Workbook($"<row r=\"1\"><c t=\"str\"><v>{new string('9', 20_000_000)}</v></c></row>"), "cannot be read"); // small once zipped
        await Refused(Encoding.UTF8.GetBytes("a\n" + string.Concat(Enumerable.Repeat("1\n", UploadedTable.MaxRows + 1))), "at most");
        await Refused(Workbook(string.Concat(Enumerable.Repeat("<row><c><v>1</v></c></row>", UploadedTable.MaxRows + 5))), "at most");

        using var other = new MemoryStream();
        using (var zip = new ZipArchive(other, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("word/document.xml");
        }
        await Refused(other.ToArray(), "cannot be read");
    }
}
