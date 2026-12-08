#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Members;
using TenderTool.Application.Schemes.Editing;
using TenderTool.Domain.Products;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Web.Components.Members;
using TenderTool.Web.Components.Pages;
using MembersPage = TenderTool.Web.Components.Pages.Members;
using OrbComponent = TenderTool.Web.Components.Benefits.OrbDetailEditor;
using GipComponent = TenderTool.Web.Components.Benefits.GipTipDetailEditor;

namespace TenderTool.Tests.Navigation;

public sealed class AutosaveEditPayloadTests
{
    [Fact]
    public async Task SchemeCommitWritesItsValueIntoRecoverablePayload()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var persistence = Capture(fixture);
        await fixture.RenderAsync<Scheme>();
        var draft = await fixture.Services.GetRequiredService<SchemeEditor>().LoadAsync();
        var page = fixture.Component<Scheme>();
        EditorNavigationFixture.Set(page, "_draft", draft);
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "ChangeDetailsAsync",
            draft.Value.Details with { SchemeName = "Committed synthetic scheme" }));

        var restored = await ReadSnapshot(fixture, persistence);
        Assert.Equal("Committed synthetic scheme", restored.Scheme.Details.SchemeName);
        Assert.Equal(1, fixture.Repository.Writes);
    }

    [Fact]
    public async Task SetupCommitsEachChangeIntoTheNextRecoverablePayload()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var persistence = Capture(fixture);
        var category = fixture.State.AddCategory("Before")!;
        await fixture.RenderAsync<Setup>();
        var page = fixture.Component<Setup>();
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "RenameCategoryAsync",
            category.Id.Value, new ChangeEventArgs { Value = "Committed category" }));
        Assert.Equal("Committed category", (await ReadSnapshot(fixture, persistence)).Categories.Items[0].Name);

        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "SetAllocationAsync",
            "GLA", category.Id, new ChangeEventArgs { Value = true }));
        var allocated = await ReadSnapshot(fixture, persistence);
        Assert.True(allocated.ActiveQuote.IsAllocated("GLA", category.Id));
        Assert.True(allocated.ActiveQuote.Selection!.IsOn("GLA"));

        var product = fixture.Services.GetRequiredService<ProductRegistry>().Get("LSDB")!;
        var variant = product.Variants.Last().Key;
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "SetVariantAsync",
            product, new ChangeEventArgs { Value = variant }));
        Assert.Equal(variant, (await ReadSnapshot(fixture, persistence)).ActiveQuote.PreferredVariants["LSDB"]);
        Assert.Equal(3, fixture.Repository.Writes);
    }

    [Fact]
    public async Task MemberCellCommitWritesItsValueIntoRecoverablePayload()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var persistence = Capture(fixture);
        var editor = fixture.Services.GetRequiredService<MemberSheetEditor>();
        editor.AddRow(MemberData.MasterSheet);
        await fixture.RenderAsync<MembersPage>();
        var grid = fixture.Component<MemberSheetGrid>();
        var column = editor.Columns(MemberData.MasterSheet).ToList().FindIndex(item => item.Field == "name");
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(grid, "EditAsync",
            0, column, new ChangeEventArgs { Value = "Committed synthetic member" }));

        var restored = await ReadSnapshot(fixture, persistence);
        Assert.Equal("Committed synthetic member",
            Assert.Single(restored.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet)).Name);
        Assert.Equal(1, fixture.Repository.Writes);
    }

    [Fact]
    public async Task BenefitAndOrbCommitsIndependentlyScheduleRecoverableSnapshots()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync(withOrb: true);
        var persistence = Capture(fixture);
        var category = fixture.State.AddCategory("Synthetic")!;
        var quote = fixture.State.ActiveQuote;
        quote.SetAllocated("GLA", category.Id, true);
        var gla = Assert.IsAssignableFrom<IProductRuleCategory>(quote.Benefit("GLA", category.Id));
        gla.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        quote.Benefits.SetBenefitDetail("GLA", category.Id, new OrbProductDetail
        {
            BenefitStructure = "Optional Insurance with Flex Options"
        });
        await fixture.RenderAsync<GlaEditor>();
        var page = fixture.Component<GlaEditor>();
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "ChangeFieldAsync",
            "benefit_multiple", ProductFieldValue.FromNumber(4.625m)));
        var flat = await ReadSnapshot(fixture, persistence);
        var flatBenefit = Assert.IsAssignableFrom<IProductRuleCategory>(flat.ActiveQuote.Benefit("GLA", category.Id));
        Assert.True(flatBenefit.TryGetFieldValue("benefit_multiple", out var value));
        Assert.Equal(4.625m, value!.Value.NumberValue);
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "ChangeFieldAsync",
            "cover_type", ProductFieldValue.FromText("Cover in member data")));
        var choice = await ReadSnapshot(fixture, persistence);
        var choiceBenefit = Assert.IsAssignableFrom<IProductRuleCategory>(choice.ActiveQuote.Benefit("GLA", category.Id));
        Assert.True(choiceBenefit.TryGetFieldValue("cover_type", out var choiceValue));
        Assert.Equal("Cover in member data", choiceValue!.Value.TextValue);

        var detail = fixture.Component<OrbComponent>();
        var field = fixture.Services.GetRequiredService<OrbMasterData>().Fields.Single(x => x.Key == "max_level_change");
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(detail, "SetFieldAsync", field,
            new ChangeEventArgs { Value = "-6.125" }));
        await WaitForSnapshot(fixture, persistence, category.Id.Value, d => d.MaxLevelChange == -6.125m);
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(detail, "SetFlexMultipleAsync", 0,
            new ChangeEventArgs { Value = "3.125" }));
        await WaitForSnapshot(fixture, persistence, category.Id.Value, d => d.FlexCategories[0].Multiple == 3.125m);
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(detail, "SetAgeAsync", 0,
            new ChangeEventArgs { Value = "37" }));
        await WaitForSnapshot(fixture, persistence, category.Id.Value, d => d.AgeBands.FirstOrDefault()?.StartAge == 37m);
    }

    [Fact]
    public async Task RichIncomePercentageCommitIndependentlySchedulesRecoverableSnapshot()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var persistence = Capture(fixture);
        var category = fixture.State.AddCategory("Synthetic")!;
        fixture.State.ActiveQuote.SetAllocated("GIP", category.Id, true);
        await fixture.RenderAsync<GipEditor>();
        var detail = fixture.Component<GipComponent>();
        var draft = (GipTipBenefit)typeof(GipComponent)
            .GetField("_draft", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(detail)!;
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(detail, "SetPercentAsync", "employer",
            new ChangeEventArgs { Value = "12.5" }, (Action<decimal?>)(value => draft.EmployerWaiver = value)));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!timeout.IsCancellationRequested)
        {
            if (fixture.Repository.Snapshot is { } bytes)
            {
                var state = await persistence.LoadStateBytesAsync(bytes);
                if (state.ActiveQuote.Benefits.GetBenefitDetail("GIP", category.Id) is GipTipBenefit saved
                    && saved.EmployerWaiver == 0.125m) return;
            }
            await Task.Delay(50, timeout.Token);
        }
        throw new TimeoutException("The committed income detail did not reach the autosave payload.");
    }

    private static async Task WaitForSnapshot(EditorNavigationFixture fixture, StatePersistence persistence,
        int category, Func<OrbProductDetail, bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!timeout.IsCancellationRequested)
        {
            if (fixture.Repository.Snapshot is { } bytes)
            {
                var state = await persistence.LoadStateBytesAsync(bytes);
                if (state.ActiveQuote.Benefits.GetBenefitDetail("GLA",
                    new TenderTool.Domain.Categories.CategoryId(category)) is OrbProductDetail detail
                    && predicate(detail)) return;
            }
            await Task.Delay(50, timeout.Token);
        }
        throw new TimeoutException("The committed ORB edit did not reach the autosave payload.");
    }

    internal static StatePersistence Capture(EditorNavigationFixture fixture)
    {
        var persistence = new StatePersistence(fixture.Services.GetRequiredService<ProductRegistry>());
        fixture.Repository.SnapshotPersistence = persistence;
        return persistence;
    }

    internal static Task<TenderTool.Domain.Core.AppState> ReadSnapshot(
        EditorNavigationFixture fixture, StatePersistence persistence) =>
        persistence.LoadStateBytesAsync(Assert.IsType<byte[]>(fixture.Repository.Snapshot));
}
