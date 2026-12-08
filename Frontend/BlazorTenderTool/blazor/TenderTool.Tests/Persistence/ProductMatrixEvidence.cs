#nullable enable

using System.Text.Json;
using Xunit.Abstractions;

namespace TenderTool.Tests.Persistence;

internal sealed class ProductMatrixEvidence : ITestOutputHelper
{
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    public ProductMatrixResult? Result { get; private set; }

    public void WriteLine(string message)
    {
        const string prefix = "PRODUCT_MATRIX ";
        if (!message.StartsWith(prefix, StringComparison.Ordinal)) return;
        using var entry = JsonDocument.Parse(message[prefix.Length..]);
        var root = entry.RootElement;
        Assert.True(_keys.Add(Key(root)), $"Duplicate generated product matrix key: {Key(root)}");
    }

    public void WriteLine(string format, params object?[] args) => WriteLine(string.Format(format, args));

    public void Verify(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var matrix = document.RootElement;
        Assert.Equal(516, matrix.GetProperty("ExpectedKeys").GetInt32());
        Assert.Equal(516, matrix.GetProperty("CoveredKeys").GetInt32());
        foreach (var name in new[] { "MissingKeys", "DuplicateKeys", "InvalidOrUnconstructableKeys",
                     "SaveLoadDifferences", "AutosaveDifferences", "CopyDifferences", "PortDifferences" })
            Assert.Equal(0, matrix.GetProperty(name).GetInt32());
        var entries = matrix.GetProperty("Results").EnumerateArray().ToArray();
        foreach (var item in entries)
        foreach (var operation in new[] { "SaveLoad", "Autosave", "Copy", "Port" })
            Assert.Equal("PASS", item.GetProperty(operation).GetString());
        Assert.Equal(15, entries.Select(item => item.GetProperty("Product").GetString()).Distinct().Count());
        Assert.Equal(6, entries.Where(item => item.GetProperty("Variant").GetString() != "(plain)")
            .Select(item => (item.GetProperty("Product").GetString(), item.GetProperty("Variant").GetString())).Distinct().Count());
        var expected = entries.Select(Key).ToArray();
        Assert.Equal(516, expected.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(expected.Order(StringComparer.Ordinal), _keys.Order(StringComparer.Ordinal));
        Result = new ProductMatrixResult(
            entries.Select(item => item.GetProperty("Product").GetString()).Distinct().Count(),
            entries.Where(item => item.GetProperty("Variant").GetString() != "(plain)")
                .Select(item => (item.GetProperty("Product").GetString(), item.GetProperty("Variant").GetString())).Distinct().Count(),
            matrix.GetProperty("ExpectedKeys").GetInt32(), _keys.Count,
            matrix.GetProperty("MissingKeys").GetInt32(), matrix.GetProperty("DuplicateKeys").GetInt32(),
            matrix.GetProperty("InvalidOrUnconstructableKeys").GetInt32(), matrix.GetProperty("SaveLoadDifferences").GetInt32(),
            matrix.GetProperty("AutosaveDifferences").GetInt32(), matrix.GetProperty("CopyDifferences").GetInt32(),
            matrix.GetProperty("PortDifferences").GetInt32());
    }

    private static string Key(JsonElement item) => string.Join(" | ",
        new[] { "Product", "Variant", "Field", "AllocationShape" }.Select(name => item.GetProperty(name).GetString()));
}
