#nullable enable

using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class MemberReferencesDispositionTests
{
    [Fact]
    public async Task ConstructorPlaceholderCopiesInMemoryButIsNotSavedOrReconstructed()
    {
        var state = new AppState();
        var source = state.ActiveQuote;
        var census = new MemberCensus(["synthetic-A", "synthetic-B"]);
        census.SetSheetRows("Member Data", [new MemberRow { Name = "Synthetic", MemberId = "row-1" }]);
        source.SetMembers(census);
        var members = MemberStateProjection.Project(census);

        var copy = state.DuplicateActiveQuote();
        Assert.Equal(census.MemberReferences, copy.Members.MemberReferences);
        state.SetActive(0);
        var benefitOnly = state.AddQuotePorted(source, null);
        Assert.Empty(benefitOnly.Members.MemberReferences);
        state.SetActive(0);
        var memberPort = state.AddQuotePorted(null, source);
        Assert.Equal(census.MemberReferences, memberPort.Members.MemberReferences);

        var persistence = new StatePersistence();
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        Assert.Empty(restored.Quotes[0].Members.MemberReferences);
        SemanticProjectionWriter.AssertEqual(members, MemberStateProjection.Project(restored.Quotes[0].Members), "member save");
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var session = new LocalAutosaveSession(state, database.CreateRepository());
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState();
        var recovery = new LocalAutosaveSession(recovered, database.CreateRepository());
        await recovery.RecoverAsync(saved);
        Assert.Empty(recovered.Quotes[0].Members.MemberReferences);
        SemanticProjectionWriter.AssertEqual(members, MemberStateProjection.Project(recovered.Quotes[0].Members), "member recovery");
        await recovery.ReleaseAsync();
    }
}
