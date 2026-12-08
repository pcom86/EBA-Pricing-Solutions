#nullable enable

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TenderTool.Application.Import;

internal static class CheckerPrivacy
{
    private static readonly Regex IdentityNumber = new(
        @"(?<!\d)(?:\d[\s-]*){12}\d(?!\d)", RegexOptions.CultureInvariant);

    public static string Text(string? value) =>
        IdentityNumber.Replace(value ?? string.Empty, "[redacted ID]");

    public static string Value(JsonNode? value, string field)
    {
        if (value is null) return "Not recorded";
        if (field.Equals("member_id", StringComparison.OrdinalIgnoreCase)) return "[redacted ID]";
        return Text(value is JsonValue scalar && scalar.TryGetValue<string>(out var text)
            ? text : value.ToJsonString());
    }

    public static string Property(JsonNode? node, string key) =>
        node?[key] is JsonValue value && value.TryGetValue<string>(out var text)
            ? Text(text) : string.Empty;
}
