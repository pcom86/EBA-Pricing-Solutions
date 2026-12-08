#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace TenderTool.Domain.Orb;

public sealed class OrbMasterData
{
    private const string RandAmount = "Rand Amount";
    private const string Multiple = "Multiple";
    private const string RandAmountOptions = "RAND_AMOUNT_OPTIONS";
    private const string MultipleOptions = "MULTIPLE_OPTIONS";

    private readonly IOrbMasterReferenceData _referenceData;

    public OrbMasterData(IOrbMasterReferenceData referenceData)
    {
        _referenceData = referenceData ?? throw new ArgumentNullException(nameof(referenceData));
    }

    public IReadOnlyList<OrbFieldInfo> Fields => _referenceData.GetFields();

    public IReadOnlyList<string> Options(string? fieldKey)
    {
        var field = GetField(fieldKey);
        if (field.Kind != "dropdown")
        {
            throw new ArgumentException(
                $"Field {PythonRepr(fieldKey)} is kind={PythonRepr(field.Kind)}, not a plain " +
                "dropdown -- call conditional_options() for conditional_dropdown " +
                "fields, or treat as a free-numeric spin box for numeric_free.",
                paramName: null);
        }

        var optionGroup = FindOptionGroup(field.OptionGroup);
        if (optionGroup is null)
        {
            throw new KeyNotFoundException(
                $"Field {PythonRepr(fieldKey)} references undefined option group {PythonRepr(field.OptionGroup)}");
        }

        return optionGroup.Values;
    }

    public IReadOnlyList<string> ConditionalOptions(string? fieldKey, string? randOrMultipleValue)
    {
        var field = GetField(fieldKey);
        if (field.Kind != "conditional_dropdown")
        {
            throw new ArgumentException(
                $"Field {PythonRepr(fieldKey)} is kind={PythonRepr(field.Kind)}, not conditional_dropdown",
                paramName: null);
        }

        var group = randOrMultipleValue switch
        {
            RandAmount => RandAmountOptions,
            Multiple => MultipleOptions,
            _ => throw new ArgumentException(
                $"Unexpected rand_or_multiple value {PythonRepr(randOrMultipleValue)}; " +
                $"expected one of {PythonReprList(RandAmount, Multiple)}",
                paramName: null)
        };

        var optionGroup = FindOptionGroup(group);
        if (optionGroup is null || optionGroup.Values.Count == 0)
        {
            throw new InvalidOperationException(
                $"Option group {PythonRepr(group)} has zero entries populated -- this should " +
                "not happen (RAND_AMOUNT_OPTIONS/MULTIPLE_OPTIONS were populated " +
                "and verified as of 2026-10-02). Check orb_master.xlsx's " +
                $"DropdownOptions!{group} column and re-run pyside6/tools/orb_to_parquet.py.");
        }

        return optionGroup.Values;
    }

    public bool IsNumericFree(string? fieldKey)
    {
        return GetField(fieldKey).Kind == "numeric_free";
    }

    private OrbFieldInfo GetField(string? fieldKey)
    {
        var fieldInfo = fieldKey is null
            ? null
            : _referenceData.GetFields().FirstOrDefault(
                field => string.Equals(field.Key, fieldKey, StringComparison.Ordinal));
        if (fieldInfo is null)
        {
            throw new KeyNotFoundException($"Unknown ORB field: {PythonRepr(fieldKey)}");
        }

        return fieldInfo;
    }

    private OrbOptionGroup? FindOptionGroup(string? optionGroup)
    {
        if (optionGroup is null)
        {
            return null;
        }

        return _referenceData.GetOptionGroups().FirstOrDefault(
            group => string.Equals(group.Key, optionGroup, StringComparison.Ordinal));
    }

    private static string PythonRepr(string? value)
    {
        if (value is null)
        {
            return "None";
        }

        var quote = value.Contains('\'') && !value.Contains('"') ? '"' : '\'';
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(quote.ToString(), $"\\{quote}", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal);
        return $"{quote}{escaped}{quote}";
    }

    private static string PythonReprList(params string[] values)
    {
        return $"[{string.Join(", ", values.Select(PythonRepr))}]";
    }
}
