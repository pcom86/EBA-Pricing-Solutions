#nullable enable

using System.Reflection;
using System.Text.Json;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Persistence;

internal static class MemberStateProjection
{
    public static IReadOnlyDictionary<string, string> Project(MemberCensus census)
    {
        var writer = new SemanticProjectionWriter();
        writer.Add("Quote.Members.SheetNames", census.MemberSheetNames, census.MemberSheetNames.GetType());
        foreach (var name in census.MemberSheetNames)
        {
            var rows = census.GetSheetRows(name);
            var path = $"Quote.Members.Sheets[{JsonSerializer.Serialize(name)}]";
            writer.AddLiteral(path, $"array:{rows.Count}");
            for (var index = 0; index < rows.Count; index++)
                foreach (var property in MemberProperties())
                    writer.Add($"{path}[{index}].{property.Name}", property.GetValue(rows[index]), property.PropertyType);
        }
        return writer.Values;
    }

    internal static IReadOnlyList<PropertyInfo> MemberProperties() =>
        typeof(MemberRow).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.GetIndexParameters().Length == 0
                && property.Name != nameof(MemberRow.Computed))
            .OrderBy(property => property.Name, StringComparer.Ordinal).ToArray();
}
