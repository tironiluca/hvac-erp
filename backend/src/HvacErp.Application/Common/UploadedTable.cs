using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace HvacErp.Application.Common;

/// <summary>
/// Reads a table someone uploads: the first sheet of an Excel workbook (<c>.xlsx</c>) or a CSV file, told apart by their
/// bytes. A workbook is a ZIP of XML from outside: it is read a row at a time, up to a limit, and document types are refused.
/// </summary>
public static class UploadedTable
{
    /// <summary>The most characters read from one part of a workbook, unpacked.</summary>
    private const int MaxCharacters = 20_000_000;

    /// <summary>The most rows a table may have.</summary>
    public const int MaxRows = 50_000;

    /// <summary>The most columns read; what is further right is left out.</summary>
    private const int MaxColumns = 100;

    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Relation = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Reads <paramref name="file"/> whole.</summary>
    /// <exception cref="BusinessRuleException">It is not a table this can read.</exception>
    public static async Task<CsvTable> ReadAsync(Stream file, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
        try
        {
            buffer.Position = 0;
            if (bytes.Span.StartsWith("PK"u8))
            {
                return Limited(ReadWorkbook(buffer));
            }
            // An older workbook (.xls) or anything else that is not text.
            if (bytes.Span.Contains((byte)0))
            {
                throw new BusinessRuleException("This is neither an Excel workbook (.xlsx) nor a CSV file.");
            }
            return Limited(CsvTable.Parse(Text(bytes.Span)));
        }
        catch (FormatException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            throw new BusinessRuleException("The workbook cannot be read. Save it again as .xlsx, or as CSV.");
        }
    }

    private static CsvTable Limited(CsvTable table) => table.Rows.Count <= MaxRows
        ? table
        : throw new BusinessRuleException($"A file has at most {MaxRows} rows.");

    /// <summary>UTF-8, or else the Western encoding older versions of Excel save CSV in.</summary>
    private static string Text(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private static CsvTable ReadWorkbook(Stream file)
    {
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        var first = Each(zip, "xl/workbook.xml", "sheet").FirstOrDefault()?.Attribute(Relation + "id")?.Value;
        var target = Each(zip, "xl/_rels/workbook.xml.rels", "Relationship")
            .FirstOrDefault(r => r.Attribute("Id")?.Value == first)?.Attribute("Target")?.Value;
        var sheet = target is null ? string.Empty : target.StartsWith('/') ? target[1..] : $"xl/{target}";
        if (zip.GetEntry(sheet) is null)
        {
            throw new InvalidDataException("No sheet.");
        }

        var shared = Each(zip, "xl/sharedStrings.xml", "si").Select(Written).ToList();
        var rows = new List<CsvRow>();
        var line = 0;
        foreach (var row in Each(zip, sheet, "row").Take(MaxRows + 2))
        {
            line = int.TryParse(row.Attribute("r")?.Value, CultureInfo.InvariantCulture, out var given) ? given : line + 1;
            var cells = new List<string>();
            foreach (var cell in row.Elements(Sheet + "c"))
            {
                var column = Column(cell.Attribute("r")?.Value) ?? cells.Count;
                if (column >= MaxColumns)
                {
                    break;
                }
                while (cells.Count <= column)
                {
                    cells.Add(string.Empty);
                }
                cells[column] = Value(cell, shared).Trim();
            }
            if (cells.Any(c => c.Length > 0))
            {
                rows.Add(new CsvRow(line, cells));
            }
        }
        return CsvTable.Of(rows, '\t');
    }

    /// <summary>The elements of that name in a part of the workbook, one at a time; none when it has no such part.</summary>
    private static IEnumerable<XElement> Each(ZipArchive zip, string part, string name)
    {
        if (zip.GetEntry(part) is not { } entry)
        {
            yield break;
        }
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxCharacters,
        });
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == name)
            {
                yield return (XElement)XNode.ReadFrom(reader); // and stands on what follows it
            }
            else
            {
                reader.Read();
            }
        }
    }

    /// <summary>The column of a cell's reference: <c>C7</c> is 2.</summary>
    private static int? Column(string? reference)
    {
        var column = 0;
        foreach (var letter in (reference ?? string.Empty).TakeWhile(char.IsAsciiLetterUpper).Take(3))
        {
            column = column * 26 + (letter - 'A' + 1);
        }
        return column == 0 ? null : column - 1;
    }

    private static string Value(XElement cell, List<string> shared)
    {
        var value = cell.Element(Sheet + "v")?.Value ?? string.Empty;
        return cell.Attribute("t")?.Value switch
        {
            "s" => int.TryParse(value, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < shared.Count ? shared[index] : string.Empty,
            "inlineStr" => cell.Element(Sheet + "is") is { } text ? Written(text) : string.Empty,
            "str" or "b" or "e" => value,
            // Excel keeps 6.8 as 6.7999999999999998: written the short way, it is 6.8 again.
            _ => double.TryParse(value, CultureInfo.InvariantCulture, out var number) ? number.ToString(CultureInfo.InvariantCulture) : value,
        };
    }

    /// <summary>A string's text, its differently formatted parts together, without the reading aids some languages add.</summary>
    private static string Written(XElement text) =>
        string.Concat(text.Descendants(Sheet + "t").Where(t => t.Parent?.Name != Sheet + "rPh").Select(t => t.Value));
}
