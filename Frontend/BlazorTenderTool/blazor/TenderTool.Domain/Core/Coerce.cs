#nullable enable

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace TenderTool.Domain.Core;

public static class Coerce
{
    private static readonly string[] CurrencyWords = ["ZAR", "USD", "GBP", "EUR", "RANDS", "RAND"]; // standards-allow: HARDCODED_LIST -- currency tokens stripped when parsing numeric input (Python coerce parity)
    private static readonly DateOnly ExcelEpoch = new(1899, 12, 30);
    private static readonly Regex IsoDateTimePattern = new(
        @"^\d{4}-\d{2}-\d{2}[Tt ]\d{2}:\d{2}(?::\d{2}(?:[.,]\d{1,7})?)?(?:[+-]\d{2}:?\d{2}(?::?\d{2}(?:[.,]\d{1,7})?)?)?$",
        RegexOptions.CultureInvariant);
    private static readonly string[] IsoHourPrecisionFormats =
        ["yyyy-MM-dd'T'HH", "yyyy-MM-dd't'HH", "yyyy-MM-dd HH"]; // standards-allow: HARDCODED_LIST -- date-format patterns for parsing input (Python coerce parity)
    private static readonly (string Format, bool TwoDigitYear)[] DateFormats =
    [
        ("yyyy-M-d", false), ("yyyy/M/d", false),
        ("d/M/yyyy", false), ("d-M-yyyy", false), ("d.M.yyyy", false),
        ("d/M/yy", true), ("d-M-yy", true),
        ("d MMM yyyy", false), ("d MMMM yyyy", false), ("d-MMM-yyyy", false), ("d-MMM-yy", true),
        ("MMM d yyyy", false), ("MMMM d yyyy", false), ("MMM d, yyyy", false), ("MMMM d, yyyy", false),
    ];

    public static bool AsBool(object? value)
    {
        if (value is bool boolean)
        {
            return boolean;
        }

        if (TryGetNumericValue(value, out var number))
        {
            return number != 0;
        }

        return ToPythonString(value).Trim().ToLowerInvariant() is "yes" or "true" or "y" or "1";
    }

    public static object? AsNum(object? value, bool asInt)
    {
        if (value is bool boolean)
        {
            return asInt ? (object)(boolean ? 1 : 0) : (boolean ? 1.0 : 0.0);
        }

        if (value is null)
        {
            return null;
        }

        double number;
        if (TryGetNumericValue(value, out number))
        {
            return asInt ? ToPythonInteger(number) : number;
        }

        var text = ToPythonString(value).Trim();
        if (text.Length == 0)
        {
            return null;
        }

        var normalized = text.ToUpperInvariant();
        foreach (var currencyWord in CurrencyWords)
        {
            normalized = normalized.Replace(currencyWord, string.Empty, StringComparison.Ordinal);
        }

        var accountingNegative = normalized.StartsWith('(') && normalized.EndsWith(')');
        if (accountingNegative)
        {
            normalized = normalized[1..^1];
        }

        normalized = StripNumberCharacters(normalized);
        if (normalized.EndsWith('-'))
        {
            normalized = "-" + normalized[..^1];
        }

        if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
        {
            return null;
        }

        if (accountingNegative)
        {
            number = -number;
        }

        return asInt ? ToPythonInteger(number) : number;
    }

    public static DateOnly? ParseDate(object? value)
    {
        if (value is null || value is string { Length: 0 })
        {
            return null;
        }

        if (value is DateTime dateTime)
        {
            return DateOnly.FromDateTime(dateTime);
        }

        if (value is DateTimeOffset dateTimeOffset)
        {
            return DateOnly.FromDateTime(dateTimeOffset.Date);
        }

        if (value is DateOnly date)
        {
            return date;
        }

        if (value is bool)
        {
            return null;
        }

        if (TryGetNumericValue(value, out var serial))
        {
            return FromExcelSerial(serial);
        }

        var text = ToPythonString(value).Trim();
        if (text.Length == 0)
        {
            return null;
        }

        foreach (var (format, twoDigitYear) in DateFormats)
        {
            if (!DateTime.TryParseExact(
                    text,
                    format,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var parsed))
            {
                continue;
            }

            if (!twoDigitYear)
            {
                return DateOnly.FromDateTime(parsed);
            }

            var yearDigits = int.Parse(text.AsSpan(text.Length - 2), CultureInfo.InvariantCulture);
            var year = yearDigits <= 68 ? 2000 + yearDigits : 1900 + yearDigits;
            return new DateOnly(year, parsed.Month, parsed.Day);
        }

        var isoText = text.Replace("Z", string.Empty, StringComparison.Ordinal);
        isoText = Regex.Replace(isoText, @"(?<=:\d{2}),(?=\d)", ".");
        if (DateTime.TryParseExact(
                isoText,
                IsoHourPrecisionFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var hourPrecisionDateTime))
        {
            return DateOnly.FromDateTime(hourPrecisionDateTime);
        }

        if (IsoDateTimePattern.IsMatch(isoText) &&
            DateTimeOffset.TryParse(
                isoText,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var isoDateTime))
        {
            return DateOnly.FromDateTime(isoDateTime.Date);
        }

        return FromExcelSerial(StripNumberCharacters(text));
    }

    private static bool TryGetNumericValue(object? value, out double number)
    {
        switch (value)
        {
            case sbyte numeric: number = numeric; return true;
            case byte numeric: number = numeric; return true;
            case short numeric: number = numeric; return true;
            case ushort numeric: number = numeric; return true;
            case int numeric: number = numeric; return true;
            case uint numeric: number = numeric; return true;
            case long numeric: number = numeric; return true;
            case ulong numeric: number = numeric; return true;
            case float numeric: number = numeric; return true;
            case double numeric: number = numeric; return true;
            case BigInteger numeric: number = (double)numeric; return true;
            default: number = 0; return false;
        }
    }

    private static object ToPythonInteger(double number)
    {
        return new BigInteger(Math.Round(number, MidpointRounding.ToEven));
    }

    private static DateOnly? FromExcelSerial(object? value)
    {
        if (!TryConvertToDouble(value, out var serial) || serial < 10000 || serial > 60000)
        {
            return null;
        }

        return ExcelEpoch.AddDays(checked((int)Math.Round(serial, MidpointRounding.ToEven)));
    }

    private static bool TryConvertToDouble(object? value, out double number)
    {
        if (TryGetNumericValue(value, out number))
        {
            return true;
        }

        return double.TryParse(
            ToPythonString(value),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out number);
    }

    private static string StripNumberCharacters(string value)
    {
        return value
            .Replace("R", string.Empty, StringComparison.Ordinal)
            .Replace("$", string.Empty, StringComparison.Ordinal)
            .Replace("£", string.Empty, StringComparison.Ordinal)
            .Replace("€", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("\u00a0", string.Empty, StringComparison.Ordinal)
            .Replace("\u202f", string.Empty, StringComparison.Ordinal)
            .Replace(",", string.Empty, StringComparison.Ordinal);
    }

    private static string ToPythonString(object? value)
    {
        return value switch
        {
            null => "None",
            string text => text,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
            _ => value.ToString() ?? string.Empty,
        };
    }
}
