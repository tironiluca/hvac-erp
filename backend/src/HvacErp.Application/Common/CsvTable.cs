using System.Globalization;
using System.Text;

namespace HvacErp.Application.Common;

/// <summary>
/// A table read whole, from CSV or a workbook (<see cref="UploadedTable"/>): a header row and data rows, each with the line it
/// starts on. Of CSV it reads what spreadsheets and older systems export: comma, semicolon or tab separated (the most frequent of the
/// three in the header line wins), fields in double quotes with <c>""</c> for a quote and line breaks
/// inside quotes, a UTF-8 byte-order mark, CRLF or LF line ends. Blank lines are skipped.
/// </summary>
public sealed class CsvTable
{
    private CsvTable(IReadOnlyList<string> header, IReadOnlyList<CsvRow> rows, char delimiter)
    {
        Header = header;
        Rows = rows;
        Delimiter = delimiter;
    }

    /// <summary>The header row's cells, trimmed.</summary>
    public IReadOnlyList<string> Header { get; }

    /// <summary>The data rows, in file order.</summary>
    public IReadOnlyList<CsvRow> Rows { get; }

    /// <summary>The separator the file was read with.</summary>
    public char Delimiter { get; }

    /// <summary>Parses <paramref name="text"/>; an empty text has no header and no rows.</summary>
    /// <exception cref="FormatException">A quoted field is not closed.</exception>
    public static CsvTable Parse(string text)
    {
        text = text.TrimStart('\uFEFF');
        var firstLine = text.Split('\n', 2)[0];
        var delimiter = new[] { ';', ',', '\t' }.MaxBy(d => firstLine.Count(c => c == d));

        var records = new List<CsvRow>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var line = 1;
        var recordLine = 1;
        var quoted = false;
        var cellWasQuoted = false;

        void EndCell()
        {
            cells.Add(cellWasQuoted ? cell.ToString() : cell.ToString().Trim());
            cell.Clear();
            cellWasQuoted = false;
        }

        void EndRecord()
        {
            EndCell();
            if (cells.Any(c => c.Length > 0))
            {
                records.Add(new CsvRow(recordLine, [.. cells]));
            }
            cells.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    if (c == '\n') line++;
                    cell.Append(c);
                }
            }
            else if (c == '"' && cell.ToString().Trim().Length == 0)
            {
                quoted = true;
                cellWasQuoted = true;
                cell.Clear();
            }
            else if (c == delimiter)
            {
                EndCell();
            }
            else if (c == '\n')
            {
                EndRecord();
                line++;
                recordLine = line;
            }
            else if (c != '\r')
            {
                cell.Append(c);
            }
        }

        if (quoted)
        {
            throw new FormatException($"Line {recordLine}: a quoted field is not closed.");
        }
        EndRecord();

        return Of(records, delimiter);
    }

    /// <summary>The table whose first row is <paramref name="records"/>' first; no header and no rows when there are none.</summary>
    internal static CsvTable Of(List<CsvRow> records, char delimiter) => records.Count == 0
        ? new CsvTable([], [], delimiter)
        : new CsvTable([.. records[0].Cells.Select(h => h.Trim())], records[1..], delimiter);

    /// <summary>A header as columns are told apart: ignoring case, spaces, <c>_</c> and <c>-</c>.</summary>
    public static string Normalise(string header) =>
        new(header.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Either decimal separator; with both, the last one is the decimal point.</summary>
    public static bool TryDecimal(string raw, out decimal value)
    {
        var text = raw.Replace(" ", string.Empty).Replace("\u00a0", string.Empty).Replace("€", string.Empty);
        var dot = text.LastIndexOf('.');
        var comma = text.LastIndexOf(',');
        if (comma > dot)
        {
            text = text.Replace(".", string.Empty).Replace(',', '.');
        }
        else if (comma >= 0)
        {
            text = text.Replace(",", string.Empty);
        }
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }
}

/// <summary>One data row: the line it starts on (1-based, the header is line 1) and its cells.</summary>
public sealed record CsvRow(int Line, IReadOnlyList<string> Cells)
{
    /// <summary>The cell at <paramref name="index"/>, or empty when the row is shorter.</summary>
    public string this[int index] => index < Cells.Count ? Cells[index] : string.Empty;
}
