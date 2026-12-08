#nullable enable

using System.Text.Json;
using System.Text.Json.Nodes;

namespace TenderTool.Tests.Persistence;

internal sealed class SemanticProjectionWriter
{
    private readonly SortedDictionary<string, string> _values = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> Values => _values;

    public void Add(string path, object? value, Type type) =>
        AddNode(path, JsonSerializer.SerializeToNode(value, type));

    public void AddNode(string path, JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                _values.Add(path, "object");
                foreach (var (key, value) in obj.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    AddNode($"{path}[{JsonSerializer.Serialize(key)}]", value);
                break;
            case JsonArray array:
                _values.Add(path, $"array:{array.Count}");
                for (var index = 0; index < array.Count; index++)
                    AddNode($"{path}[{index}]", array[index]);
                break;
            default:
                _values.Add(path, node?.ToJsonString() ?? "null");
                break;
        }
    }

    public void AddLiteral(string path, string value) => _values.Add(path, value);

    public void AddBranch(string prefix, IReadOnlyDictionary<string, string> values)
    {
        foreach (var (path, value) in values)
            _values.Add(prefix + path, value);
    }

    public static void AssertEqual(
        IReadOnlyDictionary<string, string> expected, IReadOnlyDictionary<string, string> actual, string operation)
    {
        var differences = expected.Keys.Union(actual.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Where(path => !expected.TryGetValue(path, out var before)
                || !actual.TryGetValue(path, out var after) || before != after).ToArray();
        Assert.True(differences.Length == 0, $"{operation} differs:\n{string.Join("\n", differences)}");
    }
}
