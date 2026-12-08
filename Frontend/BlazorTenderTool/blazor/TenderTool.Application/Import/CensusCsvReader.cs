#nullable enable

using System.Globalization;
using System.Text;

namespace TenderTool.Application.Import;

public static class CensusCsvReader
{
    private const int BytesPerMegabyte = 1024 * 1024;
    private const int FieldSizeLimit = 131072;
    private static readonly string[] HeaderTokens = // standards-allow: HARDCODED_LIST -- header-detection tokens used to locate the census header row
    [
        "gender",
        "dob",
        "date of birth",
        "salary",
        "member name",
        "annual salary"
    ];

    public const long MaxFileBytes = 250L * BytesPerMegabyte;

    public static bool IsHeaderRow(IReadOnlyList<string> cells) =>
        cells.Any(cell =>
            HeaderTokens.Contains(cell.Trim().ToLowerInvariant(), StringComparer.Ordinal));

    public static (string Text, string Encoding) DecodeCsvBytes(byte[] raw)
    {
        ArgumentNullException.ThrowIfNull(raw);

        try
        {
            var text = new UTF8Encoding(false, true).GetString(raw);
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text[1..];
            }

            return (text, "utf-8-sig");
        }
        catch (DecoderFallbackException)
        {
        }

        try
        {
            if (raw.Any(value => value is 0x81 or 0x8d or 0x8f or 0x90 or 0x9d))
            {
                throw new DecoderFallbackException(
                    "The byte sequence is not valid Windows-1252 text.");
            }

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var encoding = Encoding.GetEncoding(
                1252,
                EncoderFallback.ExceptionFallback,
                DecoderFallback.ExceptionFallback);
            return (encoding.GetString(raw), "cp1252");
        }
        catch (DecoderFallbackException)
        {
        }

        return (Encoding.Latin1.GetString(raw), "latin-1");
    }

    public static CensusCsv ParseCensusText(string text, string encoding = "utf-8")
    {
        ArgumentNullException.ThrowIfNull(text);

        var rows = new List<CensusCsvRow>();
        var recordNumber = 0;
        var headerSkipped = false;
        var blankRowsSkipped = 0;
        try
        {
            foreach (var record in ReadRecords(text))
            {
                recordNumber++;
                if (recordNumber == 1 && IsHeaderRow(record.Cells))
                {
                    headerSkipped = true;
                    continue;
                }

                if (record.Cells.All(string.IsNullOrWhiteSpace))
                {
                    blankRowsSkipped++;
                    continue;
                }

                rows.Add(
                    new CensusCsvRow(
                        recordNumber,
                        Array.AsReadOnly(record.Cells)));
            }
        }
        catch (CsvParseException exception)
        {
            throw new CensusCsvError(
                $"Malformed CSV near line {exception.LineNumber}: {exception.Message}",
                exception);
        }

        return new CensusCsv(
            Array.AsReadOnly(rows.ToArray()),
            encoding,
            headerSkipped,
            blankRowsSkipped);
    }

    public static CensusCsv ReadCensusCsv(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var fileName = Path.GetFileName(path);
        byte[] raw;
        try
        {
            var size = new FileInfo(path).Length;
            if (size > MaxFileBytes)
            {
                var sizeInMegabytes = Math.Round(
                    size / (double)BytesPerMegabyte,
                    0,
                    MidpointRounding.ToEven);
                throw new CensusCsvError(
                    $"{fileName} is {sizeInMegabytes.ToString("N0", CultureInfo.InvariantCulture)} MB; "
                    + $"the limit is {MaxFileBytes / BytesPerMegabyte} MB.");
            }

            raw = File.ReadAllBytes(path);
        }
        catch (CensusCsvError)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            throw new CensusCsvError(
                $"Could not read {fileName}: {exception.Message}",
                exception);
        }

        var (text, encoding) = DecodeCsvBytes(raw);
        try
        {
            return ParseCensusText(text, encoding);
        }
        catch (CensusCsvError exception)
        {
            throw new CensusCsvError($"{fileName}: {exception.Message}", exception);
        }
    }

    private static IEnumerable<CsvRecord> ReadRecords(string text)
    {
        var cells = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var fieldTouched = false;
        var fieldSize = 0;
        var recordTouched = false;
        var physicalLine = 1;

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\0')
            {
                throw new CsvParseException(physicalLine, "line contains NUL");
            }

            if (inQuotes)
            {
                if (character == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"')
                    {
                        AppendFieldCharacter(field, '"', ref fieldSize, physicalLine);
                        index++;
                    }
                    else
                    {
                        inQuotes = false;
                    }

                    continue;
                }

                AppendFieldCharacter(field, character, ref fieldSize, physicalLine);
                fieldTouched = true;
                recordTouched = true;
                if (character == '\r')
                {
                    if (index + 1 < text.Length && text[index + 1] == '\n')
                    {
                        AppendFieldCharacter(field, '\n', ref fieldSize, physicalLine);
                        index++;
                    }

                    physicalLine++;
                }
                else if (character == '\n')
                {
                    physicalLine++;
                }

                continue;
            }

            if (character == ',')
            {
                cells.Add(field.ToString());
                field.Clear();
                fieldSize = 0;
                fieldTouched = false;
                recordTouched = true;
                continue;
            }

            if (character is '\r' or '\n')
            {
                cells.Add(field.ToString());
                yield return new CsvRecord(physicalLine, cells.ToArray());
                cells.Clear();
                field.Clear();
                fieldSize = 0;
                fieldTouched = false;
                recordTouched = false;
                if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                {
                    index++;
                }

                physicalLine++;
                continue;
            }

            if (character == '"' && !fieldTouched)
            {
                inQuotes = true;
                fieldTouched = true;
                recordTouched = true;
                continue;
            }

            AppendFieldCharacter(field, character, ref fieldSize, physicalLine);
            fieldTouched = true;
            recordTouched = true;
        }

        if (recordTouched || fieldTouched || cells.Count > 0)
        {
            cells.Add(field.ToString());
            yield return new CsvRecord(physicalLine, cells.ToArray());
        }
    }

    private static void AppendFieldCharacter(
        StringBuilder field,
        char character,
        ref int fieldSize,
        int physicalLine)
    {
        field.Append(character);
        var isLowSurrogateOfPair =
            char.IsLowSurrogate(character)
            && field.Length > 1
            && char.IsHighSurrogate(field[field.Length - 2]);
        if (isLowSurrogateOfPair)
        {
            return;
        }

        fieldSize++;
        if (fieldSize > FieldSizeLimit)
        {
            throw new CsvParseException(
                physicalLine,
                $"field larger than field limit ({FieldSizeLimit})");
        }
    }

    private sealed record CsvRecord(int LineNumber, string[] Cells);

    private sealed class CsvParseException(int lineNumber, string message)
        : Exception(message)
    {
        public int LineNumber { get; } = lineNumber;
    }
}
