#nullable enable

using System.Reflection;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class MemberPropertyPersistenceTests
{
    [Fact]
    public async Task EveryMemberFieldExceptComputedSurvivesParquetRoundTrip()
    {
        var source = new MemberRow();
        var fields = typeof(MemberRow).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.CanRead && property.SetMethod?.IsPublic == true
                && property.Name != nameof(MemberRow.Computed)).ToArray();
        foreach (var field in fields)
            field.SetValue(source, ValueFor(field));

        var store = new MemberStore();
        var restored = Assert.Single(await store.ReadAsync(await store.WriteAsync([source])));

        foreach (var field in fields)
            Assert.True(Equals(field.GetValue(source), field.GetValue(restored)),
                $"MemberRow.{field.Name} was not preserved.");
        Assert.Empty(restored.Computed);

        var state = new AppState();
        state.ActiveQuote.Members.SetSheetRows("Member Data", [source]);
        var copy = state.DuplicateActiveQuote();
        state.SetActive(0);
        var port = state.AddQuotePorted(null, state.ActiveQuote);
        var copied = Assert.Single(copy.Members.GetSheetRows("Member Data"));
        var ported = Assert.Single(port.Members.GetSheetRows("Member Data"));
        foreach (var field in fields)
        {
            Assert.True(Equals(field.GetValue(source), field.GetValue(copied)),
                $"Copy omitted MemberRow.{field.Name}.");
            Assert.True(Equals(field.GetValue(source), field.GetValue(ported)),
                $"Port omitted MemberRow.{field.Name}.");
        }
    }

    private static object ValueFor(PropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type == typeof(string)) return $"Synthetic-{property.Name}";
        if (type == typeof(int)) return 61;
        if (type == typeof(double)) return 12345.625;
        if (type == typeof(decimal)) return 62.5m;
        throw new InvalidOperationException(
            $"Decide how to test persistence of MemberRow.{property.Name} ({type.Name}).");
    }
}
