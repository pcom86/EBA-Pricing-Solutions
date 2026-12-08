#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Claims;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Claims;

public sealed class ClaimsPersistenceTests
{
    [Fact]
    public async Task HistoriesAndOptionalValuesSurviveSaveReloadAndQuoteCopies()
    {
        var state = new AppState();
        state.ActiveQuote.ClaimsHistories.Add(new ClaimsProductHistory
        {
            ProductCode = "GLA", CurrentInsurer = "B", PreviousInsurer = "A",
            InsurerChanged = true, ExperienceProducedOn = new(2026, 11, 1),
            Periods =
            [
                new() { Insurer = "A", Start = new(2024, 1, 1), End = new(2024, 12, 31), Paid = 0m },
                new() { Insurer = "B", Start = new(2025, 1, 1), End = new(2025, 12, 31), ClaimCount = 3, Source = "document-1" }
            ]
        });
        state.ActiveQuote.ClaimsHistories.Add(new ClaimsProductHistory { ProductCode = "GIP" });
        var duplicate = state.DuplicateActiveQuote();
        duplicate.ClaimsHistories[0].Periods[0].Paid = 12m;
        Assert.Equal(0m, state.Quotes[0].ClaimsHistories[0].Periods[0].Paid);

        var persistence = new StatePersistence();
        var loaded = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        Assert.Equal(2, loaded.Quotes[0].ClaimsHistories.Count);
        var first = loaded.Quotes[0].ClaimsHistories[0];
        Assert.Equal("A", first.PreviousInsurer);
        Assert.Equal(new DateOnly(2026, 11, 1), first.ExperienceProducedOn);
        Assert.Equal(0m, first.Periods[0].Paid);
        Assert.Null(first.Periods[0].Incurred);
        Assert.Equal("document-1", first.Periods[1].Source);
        Assert.Null(loaded.Quotes[0].ClaimsHistories[1].InsurerChanged);
        Assert.Equal(12m, loaded.Quotes[1].ClaimsHistories[0].Periods[0].Paid);

        var ported = loaded.AddQuotePorted(loaded.Quotes[0], null);
        Assert.Equal(2, ported.ClaimsHistories.Count);
        ported.ClaimsHistories[0].Periods[0].Paid = 9m;
        Assert.Equal(0m, loaded.Quotes[0].ClaimsHistories[0].Periods[0].Paid);
    }

    [Fact]
    public void LegacyStateWithoutClaimsLoadsWithEmptyHistory()
    {
        var persistence = new StatePersistence();
        var json = JsonNode.Parse(persistence.SaveStateJson(new AppState()))!.AsObject();
        foreach (var quote in json["payload"]!["quotes"]!.AsArray())
            quote!.AsObject().Remove("claims_histories");
        var restored = persistence.LoadStateJson(json.ToJsonString());
        Assert.Empty(restored.ActiveQuote.ClaimsHistories);
    }
}
