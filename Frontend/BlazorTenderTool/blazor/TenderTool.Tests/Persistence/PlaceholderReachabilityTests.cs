#nullable enable

using System.Text.RegularExpressions;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Persistence;

public sealed class PlaceholderReachabilityTests
{
    [Theory]
    [InlineData("MemberDataBenefit", "MemberDataBenefit.cs", "")]
    [InlineData("MemberReferences", "MemberCensus.cs", "")]
    [InlineData("memberReferences", "MemberCensus.cs", "")]
    [InlineData("_memberReferences", "MemberCensus.cs", "")]
    public void ProductionReferencesToPlaceholderRequireReview(string symbol, string allowedFile, string secondAllowed)
    {
        var root = TestRepositoryRoot.FindSolutionRoot();
        var projects = new[] { "TenderTool.Domain", "TenderTool.Application", "TenderTool.Infrastructure", "TenderTool.Web" };
        var allowedDirectory = symbol.Contains("Reference", StringComparison.OrdinalIgnoreCase) ? "Quotes" : "Rules";
        var allowedPaths = new[] { allowedFile, secondAllowed }.Where(name => name.Length > 0)
            .Select(name => Path.Combine(root, "TenderTool.Domain", allowedDirectory, name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unexpected = projects.SelectMany(project => Directory.EnumerateFiles(
                Path.Combine(root, project), "*", SearchOption.AllDirectories))
            .Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(path => !allowedPaths.Contains(path))
            .Where(path => Regex.IsMatch(File.ReadAllText(path), $@"\b{Regex.Escape(symbol)}\b"))
            .Select(path => Path.GetRelativePath(root, path)).ToArray();
        Assert.True(unexpected.Length == 0,
            $"Quote {(symbol.Contains("Reference", StringComparison.OrdinalIgnoreCase) ? "Members.MemberReferences" : "Benefits.MemberDataBenefit")} has new production references: {string.Join(", ", unexpected)}");
    }

    [Fact]
    public void PlaceholderReferenceCollectionHasNoPublicMutationApi()
    {
        var type = typeof(MemberCensus);
        Assert.Null(type.GetProperty(nameof(MemberCensus.MemberReferences))!.SetMethod);
        Assert.Equal(new[] { "Copy", "GetSheetRows", "SetSheetRows" },
            type.GetMethods(System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public)
                .Where(method => !method.IsSpecialName && !method.Name.Contains('<')
                    && method.Name is not ("Equals" or "GetHashCode" or "ToString" or "PrintMembers"))
                .Select(method => method.Name).Order(StringComparer.Ordinal));
        Assert.True(typeof(IBenefitValue).IsAssignableFrom(typeof(MemberDataBenefit)));
        var root = TestRepositoryRoot.FindSolutionRoot();
        var censusSource = File.ReadAllText(Path.Combine(root, "TenderTool.Domain", "Quotes", "MemberCensus.cs"));
        Assert.Equal(4, Regex.Matches(censusSource, @"\b_memberReferences\b").Count);
    }

    [Fact]
    public void NonemptyReferenceConstructorCallsRequireReview()
    {
        var root = TestRepositoryRoot.FindSolutionRoot();
        var projects = new[] { "TenderTool.Domain", "TenderTool.Application", "TenderTool.Infrastructure", "TenderTool.Web" };
        var unexpected = projects.SelectMany(project => Directory.EnumerateFiles(
                Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(path => !string.Equals(path, Path.Combine(root, "TenderTool.Domain", "Quotes", "MemberCensus.cs"),
                StringComparison.OrdinalIgnoreCase))
            .Where(path => Regex.IsMatch(File.ReadAllText(path), @"\bnew\s+MemberCensus\s*\(\s*[^)\s]"))
            .Select(path => Path.GetRelativePath(root, path)).ToArray();
        Assert.True(unexpected.Length == 0,
            "Quote.Members.MemberReferences has new constructor callers: " + string.Join(", ", unexpected));
    }

}
