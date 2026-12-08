#nullable enable

using TenderTool.Application.Schemes.Editing;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Schemes;
using TenderTool.Tests.Persistence;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeEditorTests
{
    [Fact]
    public async Task LoadPreservesSavedFieldsAndFreeTextWithoutMutatingQuote()
    {
        var state = new AppState { Scheme = SavedScheme() };
        var original = state.Scheme;
        var reference = new SchemeEditorReferenceData();
        var editor = new SchemeEditor(state, reference);
        using var cancellation = new CancellationTokenSource();

        var draft = await editor.LoadAsync(cancellation.Token);

        Assert.Equal(original, draft.Value);
        Assert.NotSame(original, draft.Value);
        Assert.Same(original, state.Scheme);
        var options = Assert.IsType<SchemeEditorOptions>(editor.Options);
        Assert.Same(reference.Reference, options.Reference);
        Assert.Equal(7, options.Reference.Version.Version);
        Assert.Equal(new[] { "Shared", "Initial doer" }, options.Doers);
        Assert.Equal(new[] { "Shared checker", "Initial checker" }, options.Checkers);
        Assert.Equal(new[] { "Shared secondary", "Initial secondary" }, options.SecondaryIndustries);
        Assert.Equal(reference.Bands, options.CommissionBands);
        Assert.Equal(new[] { "options", "doers:Initial", "checkers:Initial",
            "secondary:Initial industry", "bands:Test scale:Test intermediary" }, reference.Calls);
        Assert.All(reference.Tokens, token => Assert.Equal(cancellation.Token, token));
    }

    [Theory]
    [InlineData("Shared", "Shared checker", "Shared", "Shared checker")]
    [InlineData("Initial doer", "Initial checker", "", "")]
    [InlineData("Other checker", "Other doer", "", "")]
    [InlineData("shared", "shared checker", "", "")]
    public async Task QuoteTypeChangeUsesExactSeparateMembership(
        string doer, string checker, string expectedDoer, string expectedChecker)
    {
        var state = new AppState();
        var editor = new SchemeEditor(state, new SchemeEditorReferenceData());
        var loaded = await editor.LoadAsync();
        var value = loaded.Value with
        {
            Details = loaded.Value.Details with { QuoteType = "Other", Doer = doer, Checker = checker }
        };

        var updated = await editor.UpdateAsync(loaded with { Value = value });

        Assert.Equal(expectedDoer, updated.Value.Details.Doer);
        Assert.Equal(expectedChecker, updated.Value.Details.Checker);
        Assert.Same(loaded.Value.Fees, updated.Value.Fees);
        Assert.NotEqual("Other", state.Scheme.Details.QuoteType);
    }

    [Theory]
    [InlineData("Shared secondary", "Shared secondary")]
    [InlineData("Initial secondary", "")]
    [InlineData("shared secondary", "")]
    public async Task PrimaryIndustryChangeRetainsOnlyExactNewMembership(string secondary, string expected)
    {
        var state = new AppState { Scheme = SavedScheme() };
        var editor = new SchemeEditor(state, new SchemeEditorReferenceData());
        var loaded = await editor.LoadAsync();
        var value = loaded.Value with
        {
            Rating = loaded.Value.Rating with
            {
                PrimaryIndustry = "Other industry", SecondaryIndustry = secondary
            }
        };
        var updated = await editor.UpdateAsync(loaded with { Value = value });
        Assert.Equal(expected, updated.Value.Rating.SecondaryIndustry);
        Assert.Equal(loaded.Value.Details, updated.Value.Details);
    }

    [Fact]
    public async Task UnrelatedEditAndCommitPreserveAllSavedFieldsIncludingUnlistedText()
    {
        var state = new AppState { Scheme = SavedScheme() };
        var editor = new SchemeEditor(state, new SchemeEditorReferenceData());
        var loaded = await editor.LoadAsync();
        var expected = loaded.Value with { Fees = loaded.Value.Fees with { GlaAnnualRandFee = 987.65m } };
        var updated = await editor.UpdateAsync(loaded with { Value = expected });
        Assert.Equal(loaded.Value, state.Scheme);
        var result = editor.Commit(updated);
        Assert.Equal(expected, state.Scheme);
        Assert.Equal(expected, result.Value);
        Assert.Equal(SchemeValidator.Validate(expected), result.Issues);
    }

    [Fact]
    public async Task CommitAllowsIncompleteProgressAndReturnsExistingValidationMessages()
    {
        var state = new AppState();
        var editor = new SchemeEditor(state, new SchemeEditorReferenceData());
        var loaded = await editor.LoadAsync();
        var value = loaded.Value with { Details = loaded.Value.Details with { SchemeName = "Work in progress" } };
        var draft = await editor.UpdateAsync(loaded with { Value = value });
        var result = editor.Commit(draft);
        Assert.Equal("Work in progress", state.Scheme.Details.SchemeName);
        Assert.Equal(SchemeValidator.Validate(value), result.Issues);
        Assert.Contains(result.Issues, issue => issue.Message == "Commencement date is required.");
        Assert.Contains(result.Issues, issue => issue.Message == "Broker name is required.");
    }

    [Theory]
    [InlineData("switch")]
    [InlineData("recover")]
    [InlineData("replace-scheme")]
    public async Task ChangedStateRejectsCommitAndUpdate(string change)
    {
        var state = new AppState();
        var editor = new SchemeEditor(state, new SchemeEditorReferenceData());
        var draft = await editor.LoadAsync();
        ChangeState(state, change);
        var current = state.Scheme;
        Assert.Throws<InvalidOperationException>(() => editor.Commit(draft));
        await Assert.ThrowsAsync<InvalidOperationException>(() => editor.UpdateAsync(draft));
        Assert.Same(current, state.Scheme);
    }

    [Theory]
    [InlineData("switch")]
    [InlineData("recover")]
    [InlineData("replace-scheme")]
    public async Task LateLookupCannotPublishAfterStateChanges(string change)
    {
        var state = new AppState();
        var pending = new TaskCompletionSource<IReadOnlyList<string>>();
        var reference = new SchemeEditorReferenceData { ReadDoers = (_, _) => pending.Task };
        var editor = new SchemeEditor(state, reference);
        var loading = editor.LoadAsync();
        ChangeState(state, change);
        var current = state.Scheme;
        pending.SetResult(["Late doer"]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loading);
        Assert.Null(editor.Draft);
        Assert.Null(editor.Options);
        Assert.Same(current, state.Scheme);
    }

    [Fact]
    public async Task NewerLoadSupersedesAnOlderLookupAndOldDraftCannotBeCommitted()
    {
        var state = new AppState();
        var reference = new SchemeEditorReferenceData();
        var editor = new SchemeEditor(state, reference);
        var old = await editor.LoadAsync();
        var pending = new TaskCompletionSource<IReadOnlyList<string>>();
        reference.ReadDoers = (_, _) => pending.Task;
        var loading = editor.UpdateAsync(old);
        reference.ReadDoers = null;
        var current = await editor.LoadAsync();
        pending.SetResult(["Obsolete"]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loading);
        Assert.Same(current, editor.Draft);
        Assert.Throws<InvalidOperationException>(() => editor.Commit(old));
        Assert.Throws<InvalidOperationException>(() => editor.Commit(current with { Value = SavedScheme() }));
    }

    [Fact]
    public async Task FailedAndCancelledRefreshLeavePreviousDraftOptionsAndStateUntouched()
    {
        var state = new AppState();
        var reference = new SchemeEditorReferenceData();
        var editor = new SchemeEditor(state, reference);
        var draft = await editor.LoadAsync();
        var options = editor.Options;
        var original = state.Scheme;
        reference.ReadDoers = (_, _) => throw new InvalidOperationException("Provider unavailable");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => editor.UpdateAsync(draft));
        Assert.Equal("Provider unavailable", error.Message);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => editor.UpdateAsync(draft, cancellation.Token));
        Assert.Same(draft, editor.Draft);
        Assert.Same(options, editor.Options);
        Assert.Same(original, state.Scheme);
    }

    [Fact]
    public async Task CancellationWhileWaitingPreventsPublicationEvenIfProviderIgnoresIt()
    {
        var state = new AppState();
        var pending = new TaskCompletionSource<IReadOnlyList<string>>();
        var reference = new SchemeEditorReferenceData { ReadDoers = (_, _) => pending.Task };
        var editor = new SchemeEditor(state, reference);
        using var cancellation = new CancellationTokenSource();
        var loading = editor.LoadAsync(cancellation.Token);
        cancellation.Cancel();
        pending.SetResult([]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loading);
        Assert.Null(editor.Draft);
        Assert.Null(editor.Options);
    }

    [Fact]
    public async Task CommittedChangesBelongOnlyToTheBoundQuote()
    {
        var state = new AppState { Scheme = SavedScheme() };
        var first = state.ActiveQuote;
        state.AddQuote();
        var editor = new SchemeEditor(state, new SchemeEditorReferenceData());
        var draft = await editor.LoadAsync();
        var value = draft.Value with { Details = draft.Value.Details with { SchemeName = "Second quote" } };
        editor.Commit(await editor.UpdateAsync(draft with { Value = value }));
        Assert.Equal("Second quote", state.Scheme.Details.SchemeName);
        Assert.Equal("Saved scheme", first.Scheme.Details.SchemeName);
    }

    [Fact]
    public async Task IncompleteSchemeEditsAutosaveAndRecoverIntoTheSharedState()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var state = new AppState();
        var editor = new SchemeEditor(state, new SchemeEditorReferenceData());
        var session = new LocalAutosaveSession(state, repository);
        var draft = await editor.LoadAsync();
        var value = draft.Value with { Details = draft.Value.Details with { SchemeName = "Saved incomplete" } };
        var result = editor.Commit(await editor.UpdateAsync(draft with { Value = value }));
        Assert.NotEmpty(result.Issues);
        await session.SaveAsync();
        await session.ReleaseAsync();
        var snapshot = Assert.Single(await repository.ListRecoverableAsync());
        var recovered = new LocalAutosaveSession(state, repository);
        state.Scheme = state.Scheme with { Details = state.Scheme.Details with { SchemeName = "Replaced" } };

        await recovered.RecoverAsync(snapshot);

        var loaded = await editor.LoadAsync();
        Assert.Equal("Saved incomplete", loaded.Value.Details.SchemeName);
        Assert.Equal(value, state.Scheme);
        Assert.Equal(snapshot, Assert.Single(await repository.ListRecoverableAsync()));
    }

    private static void ChangeState(AppState state, string change)
    {
        switch (change)
        {
            case "switch": state.AddQuote(); break;
            case "recover": state.RestoreFrom(new AppState()); break;
            case "replace-scheme": state.Scheme = state.Scheme.Copy(); break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }
    }

    private static Scheme SavedScheme() => new()
    {
        Details = new SchemeDetails
        {
            QuoteType = "Initial", QuoteGroup = "Unlisted group", QuoteNumber = 3,
            Doer = "Saved free text", Checker = "Another saved value", SchemeName = "Saved scheme",
            EffectiveDateOfData = null, CalculationDate = new DateOnly(2025, 6, 7),
            CommencementDate = new DateOnly(2026, 1, 2), Intermediary = "Test intermediary",
            Broker = "Test broker", ClientManager = "Test manager", Branch = "Unlisted branch",
            IsAlexanderForbesScheme = true
        },
        Commission = new CommissionSettings
        {
            ScaleCountry = "Test scale", PercentageApplied = 0.9876m, InitialCommission = true,
            CollectionCommission = true, CollectionFeePercentageOfApi = 0.0123m,
            IncludeVat = true, NamibianStampDuty = true
        },
        Fees = new FeeSettings
        {
            PremiumFrequency = "Test frequency", Structure = "Test structure",
            GlaAnnualRandFee = 123.45m, GlaAdminFeePercentageOfApi = null
        },
        Rating = new RatingSelections
        {
            PrimaryIndustry = "Initial industry", SecondaryIndustry = "Unlisted secondary",
            RatingRegion = "Unlisted region", SalaryDefinition = "Test salary", PearTgpPercentage = 0.4567m
        }
    };
}
