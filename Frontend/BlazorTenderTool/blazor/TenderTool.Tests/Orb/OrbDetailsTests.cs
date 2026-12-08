#nullable enable

using System;
using System.Linq;
using TenderTool.Domain.Orb;
using Xunit;

namespace TenderTool.Tests.Orb;

public sealed class OrbDetailsTests
{
    [Fact]
    public void ProductColumnsAndMappingsMatchPythonOrder()
    {
        Assert.Equal(
            ["GLA", "LSDB_Standalone", "CI_Standalone", "LSDB_Accelerator", "CI_Accelerator"],
            OrbDetails.ProductColumns);
        Assert.Equal(20, OrbDetails.MaxAgeBands);
        Assert.Equal(new OrbColumnSourceProduct("GLA", null), OrbDetails.ColumnSourceProducts["GLA"]);
        Assert.Equal(
            new OrbColumnSourceProduct("LSDB", "standalone"),
            OrbDetails.ColumnSourceProducts["LSDB_Standalone"]);
        Assert.Equal(
            new OrbColumnSourceProduct("CI", "standalone"),
            OrbDetails.ColumnSourceProducts["CI_Standalone"]);
        Assert.Equal(
            new OrbColumnSourceProduct("LSDB", "accelerator"),
            OrbDetails.ColumnSourceProducts["LSDB_Accelerator"]);
        Assert.Equal(
            new OrbColumnSourceProduct("CI", "accelerator"),
            OrbDetails.ColumnSourceProducts["CI_Accelerator"]);
    }

    [Fact]
    public void DataModelsHavePythonDefaults()
    {
        var ageBand = new OrbAgeBand();
        var flexCategory = new OrbFlexCategory();
        var detail = new OrbProductDetail();
        var benefit = new OrbCategoryBenefit(12);
        var settings = new OrbSchemeSettings();

        Assert.Null(ageBand.StartAge);
        Assert.Equal(string.Empty, flexCategory.Label);
        Assert.Null(flexCategory.Multiple);
        Assert.Empty(detail.AgeBands);
        Assert.Equal(["A", "B", "C", "D"], detail.FlexCategories.Select(category => category.Label));
        Assert.All(detail.FlexCategories, category => Assert.Null(category.Multiple));
        Assert.Equal(12, benefit.CategoryCode);
        Assert.Empty(benefit.Products);
        Assert.False(settings.UseSingleTableOrb);
        Assert.False(settings.UseSingleTableSorb);
    }

    [Fact]
    public void DetailForKnownColumnCreatesAndRetainsDetail()
    {
        var benefit = new OrbCategoryBenefit(1);

        var first = benefit.DetailFor("GLA");
        var second = benefit.DetailFor("GLA");

        Assert.Same(first, second);
        Assert.Same(first, benefit.Products["GLA"]);
    }

    [Fact]
    public void DetailForUnknownColumnThrowsValueErrorEquivalent()
    {
        var benefit = new OrbCategoryBenefit(1);

        var exception = Assert.Throws<ArgumentException>(() => benefit.DetailFor("Other"));

        Assert.Equal("Unknown ORB product column: 'Other'", exception.Message);
    }

    [Fact]
    public void IsActiveRemainsUnimplementedWithPythonMessage()
    {
        var benefit = new OrbCategoryBenefit(1);

        var exception = Assert.Throws<NotImplementedException>(() => benefit.IsActive("GLA", null));

        Assert.Equal(
            "Wire this at the UI/page layer via enabled_when, same " +
            "pattern as _apply_giptip_gating / _apply_extfc_gating -- " +
            "do not implement scheme-state lookups inside this module.",
            exception.Message);
    }
}
