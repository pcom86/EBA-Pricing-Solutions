#nullable enable

using System.Globalization;

namespace TenderTool.Domain.Rules;

public static class AgeBandValidation
{
    public static IReadOnlyList<BandIssue> ValidateInclusiveRanges(
        IEnumerable<AgeBandRange?>? bands,
        string startAttr = "start_age",
        string endAttr = "end_age",
        IEnumerable<string>? valueAttrs = null,
        bool requireAtLeastOne = false,
        bool requireWholeAges = true,
        bool allowGaps = true)
    {
        var rows = bands?.ToList() ?? [];
        var valueAttributes = valueAttrs?.ToArray() ?? [];
        var rawRows = rows
            .Select(band =>
                new[]
                {
                    band?.GetValue(startAttr),
                    band?.GetValue(endAttr)
                }.Concat(valueAttributes.Select(attribute =>
                    band?.GetValue(attribute))).ToArray())
            .ToArray();
        var populated = Enumerable.Range(0, rawRows.Length)
            .Where(index => rawRows[index].Any(value => !IsBlank(value)))
            .ToArray();

        if (populated.Length == 0)
        {
            return requireAtLeastOne
                ? [new BandIssue(-1, Array.Empty<string>(), "Add at least one age band.")]
                : [];
        }

        var issues = InterruptedRows(
            populated,
            populated[^1],
            [startAttr, endAttr],
            "bands");
        var validRanges = new List<(int Row, double Start, double End)>();

        for (var row = 0; row < rows.Count; row++)
        {
            if (!populated.Contains(row))
            {
                continue;
            }

            var clean = CheckRangeRow(
                row,
                rows[row],
                startAttr,
                endAttr,
                valueAttributes,
                requireWholeAges,
                issues);
            if (clean is not null)
            {
                validRanges.Add(clean.Value);
            }
        }

        issues.AddRange(FindOverlaps(validRanges, startAttr, endAttr));
        AddSequenceIssues(validRanges, startAttr, allowGaps, issues);
        return issues;
    }

    public static IReadOnlyList<BandIssue> ValidateIncreasingThresholds(
        IEnumerable<object?>? thresholds,
        string valueAttr = "start_age",
        bool requireAtLeastOne = false,
        bool requireWholeAges = false)
    {
        var rows = thresholds?.ToList() ?? [];
        var rawValues = rows.Select(row =>
            row is AgeBandThreshold
                or AgeBandRange
                or IReadOnlyDictionary<string, AgeBandInputValue>
                ? GetRowValue(row, valueAttr)
                : row).ToArray();
        var populated = Enumerable.Range(0, rawValues.Length)
            .Where(index => !IsBlank(rawValues[index]))
            .ToArray();

        if (populated.Length == 0)
        {
            return requireAtLeastOne
                ? [new BandIssue(
                    -1,
                    Array.Empty<string>(),
                    "Add at least one age-band threshold.")]
                : [];
        }

        var issues = InterruptedRows(
            populated,
            populated[^1],
            [valueAttr],
            "thresholds");
        var validValues = new List<(int Row, double Value)>();

        for (var row = 0; row < rawValues.Length; row++)
        {
            var raw = rawValues[row];
            if (IsBlank(raw))
            {
                continue;
            }

            var value = ParseNumber(raw);
            var problem = ThresholdProblem(row, value, requireWholeAges);
            if (problem is not null)
            {
                issues.Add(new BandIssue(row, [valueAttr], problem));
            }
            else
            {
                validValues.Add((row, value!.Value));
            }
        }

        for (var index = 1; index < validValues.Count; index++)
        {
            var previous = validValues[index - 1];
            var current = validValues[index];
            if (current.Value <= previous.Value)
            {
                issues.Add(new BandIssue(
                    current.Row,
                    [valueAttr],
                    $"Band {current.Row + 1} threshold must be greater than "
                    + $"Band {previous.Row + 1} threshold ({FormatGeneral(previous.Value)}).",
                    previous.Row));
            }
        }

        return issues;
    }

    private static object? GetRowValue(object? row, string attribute) =>
        row switch
        {
            AgeBandThreshold threshold when attribute == "start_age" =>
                threshold.StartAge,
            AgeBandRange range => range.GetValue(attribute),
            IReadOnlyDictionary<string, AgeBandInputValue> fields
                when fields.TryGetValue(attribute, out var value) => value,
            _ => null
        };

    private static bool IsBlank(object? value) =>
        value is null
        || value is string text && IsPythonBlankText(text)
        || value is AgeBandInputValue
        {
            Kind: AgeBandInputKind.Blank
        }
        || value is AgeBandInputValue
        {
            Kind: AgeBandInputKind.Text,
            Text: var inputText
        } && IsPythonBlankText(inputText);

    private static bool IsPythonBlankText(string? value) =>
        value is null
        || value.All(IsPythonWhitespace);

    private static bool IsPythonWhitespace(char value) =>
        char.IsWhiteSpace(value) || value is >= '\u001c' and <= '\u001f';

    private static string TrimPythonWhitespace(string value)
    {
        var start = 0;
        var end = value.Length;
        while (start < end && IsPythonWhitespace(value[start]))
        {
            start++;
        }

        while (end > start && IsPythonWhitespace(value[end - 1]))
        {
            end--;
        }

        return value[start..end];
    }

    private static double? ParseNumber(object? value)
    {
        if (value is AgeBandInputValue input)
        {
            return input.Kind switch
            {
                AgeBandInputKind.Number =>
                    double.IsFinite(input.Number) ? input.Number : null,
                AgeBandInputKind.Text => ParseNumber(input.Text),
                AgeBandInputKind.Blank or AgeBandInputKind.Boolean => null,
                _ => null
            };
        }

        if (IsBlank(value) || value is bool)
        {
            return null;
        }

        double result;
        switch (value)
        {
            case double number:
                result = number;
                break;
            case float number:
                result = number;
                break;
            case decimal number:
                result = (double)number;
                break;
            case byte or sbyte or short or ushort or int or uint
                or long or ulong:
                result = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                break;
            case string text:
                if (!double.TryParse(
                    NormalizeNumericUnderscores(TrimPythonWhitespace(text)),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out result))
                {
                    return null;
                }

                break;
            default:
                if (!double.TryParse(
                    Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out result))
                {
                    return null;
                }

                break;
        }

        return double.IsFinite(result) ? result : null;
    }

    private static string NormalizeNumericUnderscores(string value)
    {
        var normalized = new System.Text.StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '_'
                && index > 0
                && index + 1 < value.Length
                && char.IsAsciiDigit(value[index - 1])
                && char.IsAsciiDigit(value[index + 1]))
            {
                continue;
            }

            normalized.Append(value[index]);
        }

        return normalized.ToString();
    }

    private static bool IsWholeNumber(double value) =>
        Math.Truncate(value) == value;

    private static List<BandIssue> InterruptedRows(
        IReadOnlyCollection<int> populatedRows,
        int lastPopulated,
        IReadOnlyList<string> fields,
        string what)
    {
        var issues = new List<BandIssue>();
        for (var row = 0; row <= lastPopulated; row++)
        {
            if (!populatedRows.Contains(row))
            {
                issues.Add(new BandIssue(
                    row,
                    fields,
                    $"Band {row + 1} is blank between populated {what}. "
                    + "Remove it or complete it."));
            }
        }

        return issues;
    }

    private static bool AddRequiredNumberIssue(
        int row,
        string attribute,
        object? raw,
        double? number,
        string label,
        string article,
        ICollection<BandIssue> issues)
    {
        if (IsBlank(raw))
        {
            issues.Add(new BandIssue(
                row,
                [attribute],
                $"Band {row + 1} requires {article}{label}."));
            return true;
        }

        if (number is null)
        {
            issues.Add(new BandIssue(
                row,
                [attribute],
                $"Band {row + 1} {label} must be numeric."));
            return true;
        }

        return false;
    }

    private static bool AddAgeBoundsIssues(
        int row,
        string attribute,
        double? value,
        string label,
        bool requireWholeAges,
        ICollection<BandIssue> issues)
    {
        if (value is null)
        {
            return false;
        }

        var bad = false;
        if (value < 0)
        {
            issues.Add(new BandIssue(
                row,
                [attribute],
                $"Band {row + 1} {label} cannot be negative."));
            bad = true;
        }

        if (requireWholeAges && !IsWholeNumber(value.Value))
        {
            issues.Add(new BandIssue(
                row,
                [attribute],
                $"Band {row + 1} {label} must be a whole number."));
            bad = true;
        }

        return bad;
    }

    private static bool AddValueColumnIssues(
        int row,
        AgeBandRange? band,
        IEnumerable<string> valueAttributes,
        ICollection<BandIssue> issues)
    {
        var bad = false;
        foreach (var attribute in valueAttributes)
        {
            var raw = band?.GetValue(attribute);
            var number = ParseNumber(raw);
            var label = attribute.Replace('_', ' ');
            if (AddRequiredNumberIssue(
                row,
                attribute,
                raw,
                number,
                label,
                "",
                issues))
            {
                bad = true;
            }
            else if (number < 0)
            {
                issues.Add(new BandIssue(
                    row,
                    [attribute],
                    $"Band {row + 1} {label} cannot be negative."));
                bad = true;
            }
        }

        return bad;
    }

    private static (int Row, double Start, double End)? CheckRangeRow(
        int row,
        AgeBandRange? band,
        string startAttribute,
        string endAttribute,
        IReadOnlyList<string> valueAttributes,
        bool requireWholeAges,
        ICollection<BandIssue> issues)
    {
        var startRaw = band?.GetValue(startAttribute);
        var endRaw = band?.GetValue(endAttribute);
        var start = ParseNumber(startRaw);
        var end = ParseNumber(endRaw);

        var bad = AddRequiredNumberIssue(
            row,
            startAttribute,
            startRaw,
            start,
            "start age",
            "a ",
            issues);
        bad = AddRequiredNumberIssue(
            row,
            endAttribute,
            endRaw,
            end,
            "end age",
            "an ",
            issues) || bad;
        bad = AddValueColumnIssues(row, band, valueAttributes, issues) || bad;
        bad = AddAgeBoundsIssues(
            row,
            startAttribute,
            start,
            "start age",
            requireWholeAges,
            issues) || bad;
        bad = AddAgeBoundsIssues(
            row,
            endAttribute,
            end,
            "end age",
            requireWholeAges,
            issues) || bad;

        if (start is not null && end is not null && start > end)
        {
            issues.Add(new BandIssue(
                row,
                [startAttribute, endAttribute],
                $"Band {row + 1} start age must not exceed its end age."));
            bad = true;
        }

        return bad || start is null || end is null
            ? null
            : (row, start.Value, end.Value);
    }

    private static IEnumerable<BandIssue> FindOverlaps(
        IReadOnlyList<(int Row, double Start, double End)> ranges,
        string startAttribute,
        string endAttribute)
    {
        var issues = new List<BandIssue>();
        for (var first = 0; first < ranges.Count; first++)
        {
            for (var second = first + 1; second < ranges.Count; second++)
            {
                var (rowA, startA, endA) = ranges[first];
                var (rowB, startB, endB) = ranges[second];
                if (startA <= endB && startB <= endA)
                {
                    issues.Add(new BandIssue(
                        rowB,
                        [startAttribute, endAttribute],
                        $"Band {rowB + 1} overlaps Band {rowA + 1}. "
                        + "Age ranges are inclusive.",
                        rowA));
                }
            }
        }

        return issues;
    }

    private static void AddSequenceIssues(
        IReadOnlyList<(int Row, double Start, double End)> ranges,
        string startAttribute,
        bool allowGaps,
        ICollection<BandIssue> issues)
    {
        for (var index = 1; index < ranges.Count; index++)
        {
            var (rowA, startA, endA) = ranges[index - 1];
            var (rowB, startB, _) = ranges[index];
            if (startB <= startA)
            {
                if (!issues.Any(issue =>
                    issue.Row == rowB
                    && issue.Message.Contains(
                        "overlaps",
                        StringComparison.Ordinal)))
                {
                    issues.Add(new BandIssue(
                        rowB,
                        [startAttribute],
                        $"Band {rowB + 1} must start after Band {rowA + 1}.",
                        rowA));
                }
            }
            else if (!allowGaps && startB != endA + 1)
            {
                var next = endA + 1;
                issues.Add(new BandIssue(
                    rowB,
                    [startAttribute],
                    $"Band {rowB + 1} must start at age {FormatGapValue(next)} "
                    + $"to follow Band {rowA + 1} without a gap.",
                    rowA));
            }
        }
    }

    private static string? ThresholdProblem(
        int row,
        double? value,
        bool requireWholeAges)
    {
        if (value is null)
        {
            return $"Band {row + 1} threshold must be numeric.";
        }

        if (value < 0)
        {
            return $"Band {row + 1} threshold cannot be negative.";
        }

        if (requireWholeAges && !IsWholeNumber(value.Value))
        {
            return $"Band {row + 1} threshold must be a whole number.";
        }

        return null;
    }

    private static string FormatGeneral(double value) =>
        value.ToString("G6", CultureInfo.InvariantCulture)
            .Replace("E", "e", StringComparison.Ordinal);

    private static string FormatGapValue(double value)
    {
        if (IsWholeNumber(value))
        {
            return value.ToString("0", CultureInfo.InvariantCulture);
        }

        var formatted = value.ToString("R", CultureInfo.InvariantCulture);
        var exponentIndex = formatted.IndexOf('E');
        if (exponentIndex < 0)
        {
            return formatted;
        }

        var mantissa = formatted[..exponentIndex];
        var exponent = int.Parse(
            formatted[(exponentIndex + 1)..],
            CultureInfo.InvariantCulture);
        var sign = exponent >= 0 ? "+" : "-";
        return $"{mantissa}e{sign}{Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture)}";
    }
}
