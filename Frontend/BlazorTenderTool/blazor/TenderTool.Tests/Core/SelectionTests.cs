#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Tests.Core;

public sealed class SelectionTests
{
    private static readonly string[] ProductCodes =
    [
        "GLA",
        "LSDB",
        "CI",
        "Spouse - GLA",
        "Spouse - LSDB",
        "FC",
        "GIP",
        "TIP",
        "Terminal Illness Cover",
        "Accidental Death",
        "Accidental Disability",
        "Dismemberment",
        "Spouses & Children's Income Cover",
        "Education",
        "Extended Family Cover"
    ];

    [Fact]
    public void AllOffInitializesEachRegisteredProductAndSelectsNothing()
    {
        var selection = Selection.AllOff(CreateRegistry());

        Assert.Equal(ProductCodes, selection.State.Keys);
        Assert.All(selection.State.Values, Assert.Null);
        Assert.Empty(selection.Selected());
        Assert.Empty(selection.SelectedCodes());
    }

    [Fact]
    public void SelectionQueriesAndMutationsPreservePythonBehavior()
    {
        var selection = Selection.AllOff(CreateRegistry());
        selection.TurnOn("GLA");
        selection.TurnOn("LSDB", "accelerator");
        selection.TurnOn("Education", "guardian");

        Assert.Equal(Selection.ON, selection.Variant("GLA"));
        Assert.Equal("accelerator", selection.Variant("LSDB"));
        Assert.Equal("guardian", selection.Variant("Education"));
        Assert.Equal(
            ["GLA", "LSDB", "Education"],
            selection.SelectedCodes());

        selection.TurnOff("LSDB");

        Assert.False(selection.IsOn("LSDB"));
        Assert.Null(selection.Variant("LSDB"));
        Assert.Equal(["GLA", "Education"], selection.SelectedCodes());
    }

    [Fact]
    public void TurnOnUsesDefaultForNullOrEmptyVariantAndIgnoresVariantForPlainProduct()
    {
        var selection = Selection.AllOff(CreateRegistry());

        selection.TurnOn("LSDB");
        Assert.Equal("standalone", selection.Variant("LSDB"));

        selection.TurnOn("LSDB", "");
        Assert.Equal("standalone", selection.Variant("LSDB"));

        selection.TurnOn("LSDB", "accelerator");
        Assert.Equal("accelerator", selection.Variant("LSDB"));

        selection.TurnOn("GLA", "ignored");
        Assert.Equal(Selection.ON, selection.Variant("GLA"));
    }

    [Fact]
    public void SetAndTurnOffAcceptUnknownCodesAndTurnOnLeavesUnknownStateAlone()
    {
        var selection = Selection.AllOff(CreateRegistry());
        selection.Set("unknown", "existing");

        selection.TurnOn("unknown", "replacement");

        Assert.Equal("existing", selection.Variant("unknown"));
        Assert.True(selection.IsOn("unknown"));

        selection.TurnOff("unknown");

        Assert.False(selection.IsOn("unknown"));
        Assert.Null(selection.Variant("unknown"));
        Assert.Contains("unknown", selection.State.Keys);
    }

    [Fact]
    public void ConstructorRetainsProvidedStateDictionary()
    {
        var registry = CreateRegistry();
        var state = new Dictionary<string, string?> { ["GLA"] = "" };
        var selection = new Selection(registry, state);

        Assert.Same(state, selection.State);
        Assert.True(selection.IsOn("GLA"));
    }

    private static ProductRegistry CreateRegistry() =>
        new(ProductCodes.Select(code => new TestProduct(
            code,
            code switch
            {
                "LSDB" => [new("standalone", "Standalone"), new("accelerator", "Accelerator")],
                "CI" => [new(CiVariants.Standalone, "Standalone")],
                "Education" =>
                [
                    new(EducationVariants.Eac, "Educate a Child"),
                    new(EducationVariants.Guardian, "Education Guardian")
                ],
                _ => []
            })));

    private sealed class TestProduct(
        string code,
        IReadOnlyList<Variant> variants) : Product
    {
        public override string Code => code;

        public override IReadOnlyList<Variant> Variants => variants;
    }
}
