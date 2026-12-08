#nullable enable

using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class SemanticBranchProjectionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task BenefitMembersAndSummarySurvivePersistenceAndTransfers(int count)
    {
        var state = SemanticBranchFixtures.Create(count);
        var source = state.ActiveQuote;
        var benefits = BenefitStateProjection.Project(source);
        var members = MemberStateProjection.Project(source.Members);
        var summary = SummaryStateProjection.Project(state);
        var persistence = new StatePersistence();
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        CheckBranches(benefits, members, summary, restored, "save");
        if (count > 0)
            Assert.Empty(restored.ActiveQuote.Members.GetSheetRows("Synthetic sheet 0")[0].Computed);

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState();
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        CheckBranches(benefits, members, summary, recovered, "autosave");
        await recovery.ReleaseAsync();

        var copy = state.DuplicateActiveQuote();
        SemanticProjectionWriter.AssertEqual(benefits, BenefitStateProjection.Project(copy), "copy benefits");
        SemanticProjectionWriter.AssertEqual(members, MemberStateProjection.Project(copy.Members), "copy members");
        SemanticProjectionWriter.AssertEqual(summary, SummaryStateProjection.Project(state), "copy summary");
        state.SetActive(0);
        var port = state.AddQuotePorted(source, source);
        SemanticProjectionWriter.AssertEqual(benefits, BenefitStateProjection.Project(port), "port benefits");
        SemanticProjectionWriter.AssertEqual(members, MemberStateProjection.Project(port.Members), "port members");
        SemanticProjectionWriter.AssertEqual(summary, SummaryStateProjection.Project(state), "port summary");
        if (count > 0)
        {
            var originalComputed = source.Members.GetSheetRows("Synthetic sheet 0")[0].Computed;
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(originalComputed,
                copy.Members.GetSheetRows("Synthetic sheet 0")[0].Computed));
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(originalComputed,
                port.Members.GetSheetRows("Synthetic sheet 0")[0].Computed));
        }
    }

    [Fact]
    public void SupportedMemberPropertySamplesAreNonDefault()
    {
        var state = SemanticBranchFixtures.Create(1);
        var row = state.ActiveQuote.Members.GetSheetRows("Synthetic sheet 0")[0];
        foreach (var property in MemberStateProjection.MemberProperties())
        {
            var value = property.GetValue(row);
            Assert.True(value is not null && value is not "" && !Equals(value, ActivatorDefault(property.PropertyType)),
                $"Quote.Members.Sheets[].{property.Name} needs a non-default fixture value.");
        }
        Assert.DoesNotContain(MemberStateProjection.MemberProperties(), property => property.Name == nameof(MemberRow.Computed));
    }

    private static object? ActivatorDefault(Type type) => type.IsValueType ? Activator.CreateInstance(type) : null;

    private static void CheckBranches(
        IReadOnlyDictionary<string, string> benefits, IReadOnlyDictionary<string, string> members,
        IReadOnlyDictionary<string, string> summary, AppState state, string operation)
    {
        SemanticProjectionWriter.AssertEqual(benefits, BenefitStateProjection.Project(state.ActiveQuote), operation + " benefits");
        SemanticProjectionWriter.AssertEqual(members, MemberStateProjection.Project(state.ActiveQuote.Members), operation + " members");
        SemanticProjectionWriter.AssertEqual(summary, SummaryStateProjection.Project(state), operation + " summary");
    }
}
