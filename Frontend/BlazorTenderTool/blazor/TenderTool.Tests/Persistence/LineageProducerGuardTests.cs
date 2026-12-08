#nullable enable

using System.Text.RegularExpressions;

namespace TenderTool.Tests.Persistence;

public sealed class LineageProducerGuardTests
{
    [Fact]
    public void EventFactoryCallSitesRequireAnOperationDisposition()
    {
        var expected = new[]
        {
            @"TenderTool.Application\Members\MasterCensusImporter.cs | AppendStructuralEvent | OperationSheetImported",
            @"TenderTool.Application\Members\MemberBookCopy.cs | AppendStructuralEvent | OperationMemberBookCopied",
            @"TenderTool.Application\Members\MemberCleanup.cs | AppendStructuralEvent | OperationDuplicateRowRemoved",
            @"TenderTool.Application\Members\MemberCleanup.cs | AppendStructuralEvent | OperationSheetCleared",
            @"TenderTool.Application\Members\MemberCleanup.cs | AppendSuggestionDecisionEvent | suggestion_decision",
            @"TenderTool.Application\Members\MemberSheetCopy.cs | AppendStructuralEvent | OperationSheetDerived",
            @"TenderTool.Application\Members\MemberSheetEditor.cs | AppendChangeEvent | cell_change",
            @"TenderTool.Application\Members\MemberSheetEditor.cs | AppendStructuralEvent | OperationRowAdded",
            @"TenderTool.Application\Members\MemberSheetEditor.cs | AppendStructuralEvent | OperationRowRemoved"
        };
        var pattern = new Regex(
            @"\bMemberLineage\.(AppendStructuralEvent|AppendChangeEvent|AppendSuggestionDecisionEvent)\s*\(\s*[^,]*,\s*([^,\r\n)]+)",
            RegexOptions.CultureInvariant);
        var actual = ProductionFiles().SelectMany(file =>
            pattern.Matches(File.ReadAllText(file.Path)).Select(match =>
            {
                var factory = match.Groups[1].Value;
                var operation = factory switch
                {
                    "AppendChangeEvent" => "cell_change",
                    "AppendSuggestionDecisionEvent" => "suggestion_decision",
                    _ => match.Groups[2].Value.Trim().Replace("MemberLineage.", "", StringComparison.Ordinal)
                };
                return $"{file.RelativePath} | {factory} | {operation}";
            }));
        AssertInventory(expected, actual, "operation | factory | creation site");
        var overrides = new Regex(@"new\s+MemberChangeEventOptions\s*\{[^}]*\bOperation\s*=",
            RegexOptions.CultureInvariant | RegexOptions.Singleline);
        var unclassified = ProductionFiles()
            .Where(file => overrides.IsMatch(File.ReadAllText(file.Path)))
            .Select(file => file.RelativePath).ToArray();
        Assert.True(unclassified.Length == 0,
            $"cell_change | Operation override | creation site:\n{string.Join("\n", unclassified)}");
    }

    [Fact]
    public void DirectEventWritesRequireAReviewedCreationOrPersistenceDisposition()
    {
        var expected = new[]
        {
            @"TenderTool.Domain\Core\MemberLineage.cs | Changes.Add | 2",
            @"TenderTool.Domain\Core\MemberLineage.cs | operation assignment | 3",
            @"TenderTool.Domain\Quotes\MemberCensus.cs | Changes.Add | 1",
            @"TenderTool.Infrastructure\Persistence\LegacyPythonStateAdapter.cs | Changes.AddRange | 1",
            @"TenderTool.Infrastructure\Persistence\LineageStore.cs | operation assignment | 2",
            @"TenderTool.Infrastructure\Persistence\StateContainerDocument.cs | Changes.Add | 1",
            @"TenderTool.Infrastructure\Persistence\StateMemberMapper.cs | Changes.Add | 1"
        };
        var changes = new Regex(@"\.Changes\s*\.\s*(AddRange|Add|Insert)\s*\(", RegexOptions.CultureInvariant);
        var assignments = new Regex("\\[\"operation\"\\]\\s*=", RegexOptions.CultureInvariant);
        var actual = ProductionFiles().SelectMany(file =>
        {
            var source = File.ReadAllText(file.Path);
            var found = changes.Matches(source).Select(match => "Changes." + match.Groups[1].Value).ToList();
            found.AddRange(Enumerable.Repeat("operation assignment", assignments.Matches(source).Count));
            return found.GroupBy(kind => kind, StringComparer.Ordinal)
                .Select(group => $"{file.RelativePath} | {group.Key} | {group.Count()}");
        });
        AssertInventory(expected, actual, "field | creation site");
    }

    [Fact]
    public void EventCollectionAccessRequiresReviewEvenWhenPassedThroughAHelper()
    {
        var expected = new[]
        {
            @"TenderTool.Domain\Core\MemberLineage.cs | 6",
            @"TenderTool.Domain\Core\MemberLineageReplay.cs | 1",
            @"TenderTool.Domain\Quotes\MemberCensus.cs | 2",
            @"TenderTool.Infrastructure\Persistence\LegacyPythonStateAdapter.cs | 2",
            @"TenderTool.Infrastructure\Persistence\StateContainerDocument.cs | 2",
            @"TenderTool.Infrastructure\Persistence\StateLineagePersistence.cs | 1",
            @"TenderTool.Infrastructure\Persistence\StateMemberMapper.cs | 3"
        };
        var access = new Regex(@"\.Changes\b", RegexOptions.CultureInvariant);
        var actual = ProductionFiles().Select(file =>
        {
            var count = access.Matches(File.ReadAllText(file.Path)).Count;
            return (file.RelativePath, Count: count);
        }).Where(item => item.Count > 0).Select(item => $"{item.RelativePath} | {item.Count}");
        AssertInventory(expected, actual, "file | method unclassified | operation unclassified | Changes");
    }

    private static void AssertInventory(IEnumerable<string> expected, IEnumerable<string> actual, string label)
    {
        var required = expected.Order(StringComparer.Ordinal).ToArray();
        var found = actual.Order(StringComparer.Ordinal).ToArray();
        var missing = required.Except(found, StringComparer.Ordinal);
        var added = found.Except(required, StringComparer.Ordinal);
        Assert.True(required.SequenceEqual(found),
            $"{label}: unclassified or changed sites:\n{string.Join("\n", added)}\nMissing:\n{string.Join("\n", missing)}");
    }

    internal static IEnumerable<(string Path, string RelativePath)> ProductionFiles()
    {
        var root = TestRepositoryRoot.FindSolutionRoot();
        string[] projects = ["TenderTool.Domain", "TenderTool.Application", "TenderTool.Infrastructure", "TenderTool.Web"];
        return projects.SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, project), "*", SearchOption.AllDirectories))
            .Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(path => !path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
                && !path.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase))
            .Select(path => (path, Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '\\')));
    }

}
