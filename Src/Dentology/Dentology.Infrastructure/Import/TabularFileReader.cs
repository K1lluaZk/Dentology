using System.Globalization;
using System.Text;
using ExcelDataReader;

namespace Dentology.Infrastructure.Import;

/// <summary>One data row of a spreadsheet: its line number in the file (1 = header) and its cells as text.</summary>
public sealed record TabularRow(int Line, IReadOnlyList<string?> Cells);

/// <summary>A spreadsheet read as text: the header row and the data rows, blank rows left out.</summary>
public sealed record TabularFile(IReadOnlyList<string> Headers, IReadOnlyList<TabularRow> Rows);

/// <summary>Reads the first sheet of a CSV or Excel file (patient import).</summary>
public interface ITabularFileReader
{
    /// <summary>Throws <see cref="TabularFileException"/> when the file cannot be read.</summary>
    TabularFile Read(Stream content, string fileName, int maxRows);
}

/// <summary>Why a file could not be read.</summary>
public enum TabularFileProblem
{
    UnsupportedType,
    Unreadable,
    Empty,
    TooManyRows,
}

/// <summary>The file is not a spreadsheet this reader can use; the caller turns it into an API error.</summary>
public sealed class TabularFileException(TabularFileProblem problem, string message) : Exception(message)
{
    public TabularFileProblem Problem { get; } = problem;
}

/// <summary>
/// CSV (comma, semicolon or tab; UTF-8, or Windows-1252 as Excel saves it in Spanish) and Excel (.xlsx, .xls)
/// through ExcelDataReader. Excel dates become "yyyy-MM-dd" and numbers are written without exponent.
/// </summary>
public sealed class TabularFileReader : ITabularFileReader
{
    private static readonly char[] Separators = [';', ',', '\t'];

    static TabularFileReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public TabularFile Read(Stream content, string fileName, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(fileName);
        var lines = Path.GetExtension(fileName).ToUpperInvariant() switch
        {
            ".CSV" or ".TXT" => ReadCsv(content),
            ".XLSX" or ".XLS" => ReadExcel(content),
            _ => throw new TabularFileException(TabularFileProblem.UnsupportedType, "Only .csv, .xlsx and .xls files can be imported."),
        };

        var nonBlank = lines
            .Select((cells, index) => new TabularRow(index + 1, cells))
            .Where(row => row.Cells.Any(c => !string.IsNullOrWhiteSpace(c)))
            .ToList();
        if (nonBlank.Count < 2)
        {
            throw new TabularFileException(TabularFileProblem.Empty, "The file needs a header row and at least one patient.");
        }

        if (nonBlank.Count - 1 > maxRows)
        {
            throw new TabularFileException(TabularFileProblem.TooManyRows, $"At most {maxRows} patients per file.");
        }

        var headers = nonBlank[0].Cells.Select(c => c?.Trim() ?? string.Empty).ToList();
        return new TabularFile(headers, nonBlank.Skip(1).ToList());
    }

    private static List<IReadOnlyList<string?>> ReadExcel(Stream content)
    {
        try
        {
            using var reader = ExcelReaderFactory.CreateReader(content);
            var lines = new List<IReadOnlyList<string?>>();
            while (reader.Read())
            {
                var cells = new string?[reader.FieldCount];
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    cells[i] = Text(reader.GetValue(i));
                }

                lines.Add(cells);
            }

            return lines;
        }
        catch (Exception e) when (e is ExcelDataReader.Exceptions.ExcelReaderException or InvalidDataException or NotSupportedException)
        {
            throw new TabularFileException(TabularFileProblem.Unreadable, "The Excel file could not be read.");
        }
    }

    private static string? Text(object? value) => value switch
    {
        null => null,
        DateTime date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        double number => number.ToString("0.##########", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    private static List<IReadOnlyList<string?>> ReadCsv(Stream content)
    {
        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        var text = Decode(buffer.ToArray());
        var firstLine = text.Split('\n', 2)[0];
        var separator = Separators.MaxBy(c => firstLine.Count(x => x == c));
        return Parse(text, separator);
    }

    /// <summary>UTF-8 (with or without BOM) when the bytes are valid UTF-8, otherwise Windows-1252.</summary>
    private static string Decode(byte[] bytes)
    {
        try
        {
            var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            return text.TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1252).GetString(bytes);
        }
    }

    /// <summary>RFC 4180: quoted cells may hold separators, line breaks and doubled quotes.</summary>
    private static List<IReadOnlyList<string?>> Parse(string text, char separator)
    {
        var lines = new List<IReadOnlyList<string?>>();
        var cells = new List<string?>();
        var cell = new StringBuilder();
        var quoted = false;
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
                    cell.Append(c);
                }
            }
            else if (c == '"' && cell.Length == 0)
            {
                quoted = true;
            }
            else if (c == separator)
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else if (c == '\n')
            {
                cells.Add(cell.ToString().TrimEnd('\r'));
                cell.Clear();
                lines.Add(cells);
                cells = [];
            }
            else
            {
                cell.Append(c);
            }
        }

        if (cell.Length > 0 || cells.Count > 0)
        {
            cells.Add(cell.ToString().TrimEnd('\r'));
            lines.Add(cells);
        }

        return lines;
    }
}
