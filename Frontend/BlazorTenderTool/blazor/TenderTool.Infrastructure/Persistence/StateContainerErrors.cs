#nullable enable

using System.Text;
using System.Text.Json;

namespace TenderTool.Infrastructure.Persistence;

internal static class StateContainerErrors
{
    public static string PythonJsonErrorMessage(JsonException exception)
    {
        if (exception.LineNumber == 0
            && exception.BytePositionInLine == 0)
        {
            return "Expecting value: line 1 column 1 (char 0)";
        }

        if (exception.LineNumber == 0
            && exception.BytePositionInLine == 1)
        {
            return "Expecting property name enclosed in double quotes: "
                   + "line 1 column 2 (char 1)";
        }

        var line = exception.LineNumber.GetValueOrDefault() + 1;
        var position = exception.BytePositionInLine.GetValueOrDefault();
        var column = position + 1;
        if (exception.Message.StartsWith(
            "The JSON object contains a trailing comma", StringComparison.Ordinal))
        {
            return "Expecting property name enclosed in double quotes: "
                   + $"line {line} column {column} (char {position})";
        }

        return $"Expecting value: line {line} column {column} (char {position})";
    }

    public static string PythonUtf8ErrorMessage(DecoderFallbackException exception, int byteCount)
    {
        var bytes = exception.BytesUnknown
            ?? throw new InvalidOperationException("The UTF-8 decoder did not report invalid bytes.", exception);
        var start = exception.Index;
        var first = bytes[0];
        var validLead = first is >= 0xc2 and <= 0xf4;
        var reason = !validLead ? "invalid start byte"
            : start + bytes.Length == byteCount ? "unexpected end of data"
            : "invalid continuation byte";
        var location = bytes.Length == 1
            ? $"byte 0x{first:x2} in position {start}"
            : $"bytes in position {start}-{start + bytes.Length - 1}";
        return $"'utf-8' codec can't decode {location}: {reason}";
    }
}
