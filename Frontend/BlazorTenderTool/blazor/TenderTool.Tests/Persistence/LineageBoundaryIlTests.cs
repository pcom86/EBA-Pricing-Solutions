#nullable enable

using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Web.Navigation;
using System.Text.Json.Nodes;
using System.Reflection;

namespace TenderTool.Tests.Persistence;

public sealed class LineageBoundaryIlTests
{
    [Fact]
    public void ScannerDetectsAnAliasedCollectionWrite()
    {
        var method = typeof(LineageBoundaryIlTests).GetMethod(nameof(AliasedWrite),
            BindingFlags.NonPublic | BindingFlags.Static)!;
        var calls = LineageIlReader.Targets(method).ToArray();
        Assert.Contains(calls, item => item.DeclaringType == typeof(QuoteLineage) && item.Name == "get_Changes");
        Assert.Contains(calls, item => item.DeclaringType == typeof(ICollection<JsonObject>) && item.Name == "Add");
    }

    [Fact]
    public void CompiledProductionEventAccessRequiresAnApprovedBoundary()
    {
        var assemblies = new[]
        {
            typeof(MemberLineage).Assembly, typeof(QuoteService).Assembly,
            typeof(StatePersistence).Assembly, typeof(EditorNavigationGuard).Assembly
        };
        var actual = assemblies.SelectMany(LineageIlReader.Calls)
            .Where(pair => pair.Callee.DeclaringType == typeof(QuoteLineage) && pair.Callee.Name == "get_Changes"
                || pair.Callee.DeclaringType == typeof(MemberLineage)
                && (LineageBoundaryContract.ApprovedAppendApis.Contains(pair.Callee.Name, StringComparer.Ordinal)
                    || pair.Callee.Name is "NewEvent" or "AppendEvent")
                || pair.Callee.DeclaringType == typeof(MemberChangeEventOptions) && pair.Callee.Name == "set_Operation"
                || pair.Callee.DeclaringType is { IsGenericType: true } target
                && target.GetGenericArguments().Contains(typeof(JsonObject))
                && pair.Callee.Name is "Add" or "AddRange" or "Insert" or "set_Item" or "Clear" or "Remove" or "RemoveAt")
            .Select(pair => Describe(pair.Caller, pair.Callee.Name))
            .GroupBy(item => item, StringComparer.Ordinal)
            .Select(group => $"{group.Key} | {group.Count()}")
            .Order(StringComparer.Ordinal).ToArray();
        var expected = LineageBoundaryContract.AccessSites.Order(StringComparer.Ordinal).ToArray();
        Assert.True(expected.SequenceEqual(actual),
            "File | Type | Method | Creation mechanism | count\nUnclassified:\n" +
            string.Join("\n", actual.Except(expected, StringComparer.Ordinal)) +
            "\nChanged or missing:\n" + string.Join("\n", expected.Except(actual, StringComparer.Ordinal)));
    }

    private static string Describe(MethodBase caller, string mechanism)
    {
        var type = caller.DeclaringType!;
        var method = caller.Name;
        if (type.DeclaringType is { } outer && type.Name.StartsWith('<'))
        {
            method = type.Name[1..type.Name.IndexOf('>')];
            type = outer;
        }
        var segments = type.Namespace!.Split('.');
        var root = segments[0] + "." + segments[1];
        var directory = string.Join('\\', segments.Skip(2));
        return $@"{root}\{directory}\{type.Name}.cs | {type.Name} | {method} | {mechanism}";
    }

    private static void AliasedWrite(QuoteLineage lineage, JsonObject item)
    {
        ICollection<JsonObject> alias = lineage.Changes;
        alias.Add(item);
    }
}
