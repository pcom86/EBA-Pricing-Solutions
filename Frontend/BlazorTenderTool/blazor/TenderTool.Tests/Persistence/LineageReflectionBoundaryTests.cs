#nullable enable

using System.Text.RegularExpressions;
using System.Reflection;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Web.Navigation;

namespace TenderTool.Tests.Persistence;

public sealed class LineageReflectionBoundaryTests
{
    private static readonly Regex ReflectionOrDynamic = new(
        @"\b(?:Activator|ConstructorInfo|MethodInfo|PropertyInfo|FieldInfo|BindingFlags|dynamic)\b" +
        @"|\bSystem\s*\.\s*Reflection\b|\bType\s*\.\s*GetType\s*\(" +
        @"|\b(?:GetMethod|GetMethods|GetConstructor|GetConstructors|CreateInstance|MakeGenericType)\s*\(",
        RegexOptions.CultureInvariant);

    private static readonly Regex DirectLineageDeserialization = new(
        @"\bDeserialize\s*(?:<\s*(?:[\w.]+\.)?(?:QuoteLineage|MemberLineage|JsonObject)\s*>" +
        @"|\([^;]*\btypeof\s*\(\s*(?:[\w.]+\.)?(?:QuoteLineage|MemberLineage|JsonObject)\s*\))",
        RegexOptions.CultureInvariant);

    [Fact]
    public void ProductionContainsNoUnreviewedReflectionOrDynamicLineageCreators()
    {
        var matches = LineageProducerGuardTests.ProductionFiles()
            .SelectMany(file => Findings(file.RelativePath, File.ReadAllText(file.Path)))
            .ToArray();
        Assert.True(matches.Length == 0,
            "File | Type | Method | Creation mechanism:\n" + string.Join("\n", matches));
    }

    [Fact]
    public void CompiledProductionHasNoUnreviewedReflectionOrDynamicCalls()
    {
        var assemblies = new[] { typeof(MemberLineage).Assembly, typeof(QuoteService).Assembly,
            typeof(StatePersistence).Assembly, typeof(EditorNavigationGuard).Assembly };
        var calls = assemblies.SelectMany(LineageIlReader.Calls).Where(item => IsReflection(item.Callee))
            .Select(item => $"{item.Caller.DeclaringType?.FullName} | {item.Caller.Name} | {item.Callee}")
            .ToArray();
        Assert.True(calls.Length == 0, "Unreviewed reflection/dynamic calls:\n" + string.Join("\n", calls));
    }

    [Fact]
    public void DetectsReflectionDynamicAndDirectEventDeserialization()
    {
        string[] samples = [
            "Activator.CreateInstance(type)", "dynamic eventValue", "type.GetMethod(name)",
            "JsonSerializer.Deserialize<JsonObject>(json)",
            "JsonSerializer.Deserialize(json, typeof(JsonObject))"
        ];
        Assert.All(samples, sample => Assert.NotEmpty(Findings("synthetic.cs", sample)));
    }

    private static bool IsReflection(MethodBase method)
    {
        var type = method.DeclaringType;
        if (type?.Namespace?.StartsWith("Microsoft.CSharp.RuntimeBinder", StringComparison.Ordinal) == true) return true;
        if (type == typeof(Activator) && method.Name == "CreateInstance") return true;
        if (type == typeof(Type) && method.Name is "GetType" or "GetMethod" or "GetMethods" or "GetProperty"
            or "GetProperties" or "GetField" or "GetFields" or "GetConstructor" or "GetConstructors") return true;
        if (type == typeof(Assembly) && method.Name is "CreateInstance" or "GetType") return true;
        return type is not null && (typeof(MethodBase).IsAssignableFrom(type) && method.Name == "Invoke"
            || typeof(PropertyInfo).IsAssignableFrom(type) && method.Name == "SetValue"
            || typeof(FieldInfo).IsAssignableFrom(type) && method.Name == "SetValue");
    }

    private static IEnumerable<string> Findings(string file, string source) =>
        ReflectionOrDynamic.Matches(source).Concat(DirectLineageDeserialization.Matches(source))
            .Select(match => $"{file} | source review | line {source.AsSpan(0, match.Index).Count('\n') + 1} | {match.Value}");
}
