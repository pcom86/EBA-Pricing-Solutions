#nullable enable

using System;
using System.Collections.Generic;

namespace TenderTool.Domain.Rules;

public sealed record AgeBandRange(
    object? StartAge = null,
    object? EndAge = null,
    object? Cover = null,
    object? BenefitPct = null,
    object? MinAge = null,
    object? MaxAge = null)
{
    public IReadOnlyDictionary<string, AgeBandInputValue> AdditionalFields { get; init; } =
        new Dictionary<string, AgeBandInputValue>(StringComparer.Ordinal);

    public static AgeBandRange FromFields(
        IReadOnlyDictionary<string, AgeBandInputValue> fields) =>
        new(
            GetField(fields, "start_age"),
            GetField(fields, "end_age"),
            GetField(fields, "cover"),
            GetField(fields, "benefit_pct"),
            GetField(fields, "min_age"),
            GetField(fields, "max_age"))
        {
            AdditionalFields = fields
        };

    internal object? GetValue(string attribute) =>
        attribute switch
        {
            "start_age" => StartAge,
            "end_age" => EndAge,
            "cover" => Cover,
            "benefit_pct" => BenefitPct,
            "min_age" => MinAge,
            "max_age" => MaxAge,
            _ => AdditionalFields.TryGetValue(attribute, out var value) ? value : null
        };

    private static object? GetField(
        IReadOnlyDictionary<string, AgeBandInputValue> fields,
        string key) =>
        fields.TryGetValue(key, out var value) ? value : null;
}
