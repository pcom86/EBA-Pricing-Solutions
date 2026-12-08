#nullable enable

using System.Linq;
using TenderTool.Application.Import;

namespace TenderTool.Tests.Import;

public sealed class CtrCatinputLayoutTests
{
    [Fact]
    public void ExposesCatInputAndOrbLayoutConstantsAndHeaders()
    {
        Assert.Equal(252, CtrCatinputLayout.MainMaxCol);
        Assert.Equal(3, CtrCatinputLayout.CatRow0);
        Assert.Equal(40, CtrCatinputLayout.OrbMaxCol);
        Assert.Equal(26, CtrCatinputLayout.OrbRow0);

        Assert.Equal("General Category Details", CtrCatinputLayout.Row1[1]);
        Assert.Equal("='Quote 1'!$D$23", CtrCatinputLayout.Row1[8]);
        Assert.Equal(11, CtrCatinputLayout.Row1.Count);
        Assert.Equal("Group Life Assurance", CtrCatinputLayout.Row2[18]);
        Assert.Equal("TIP", CtrCatinputLayout.Row2[198]);
        Assert.Equal(59, CtrCatinputLayout.Row2.Count);
        Assert.Equal(252, CtrCatinputLayout.Row3.Count);
        Assert.Equal("Category", CtrCatinputLayout.Row3[1]);
        Assert.Equal("Table Detail Family", CtrCatinputLayout.Row3[252]);
        Assert.Equal(15, CtrCatinputLayout.OrbRow25.Count);
        Assert.Equal("GLA Pricing Outputs", CtrCatinputLayout.OrbRow25[36]);
        Assert.Equal(37, CtrCatinputLayout.OrbRow26.Count);
        Assert.Equal("Category Split Options", CtrCatinputLayout.OrbRow26[37]);
    }

    [Fact]
    public void ExposesSchemeDetailsHeadersAndDefaults()
    {
        Assert.Equal("Quote Type", CtrCatinputLayout.SchemeDetailsRow2[1]);
        Assert.Equal("PEAR/TGP %", CtrCatinputLayout.SchemeDetailsRow2[65]);
        Assert.Equal("eSwatini", CtrCatinputLayout.SchemeDetailsRow2[111]);
        Assert.False(CtrCatinputLayout.SchemeDetailsRow2.ContainsKey(64));
        Assert.Equal(110, CtrCatinputLayout.SchemeDetailsRow2.Count);

        var defaults = CtrCatinputLayout.SchemeDetailsDefaults;
        Assert.Equal(39, defaults.Count);
        Assert.Equal(CtrCellValueKind.Integer, defaults[22].Kind);
        Assert.Equal(0L, defaults[22].IntegerValue);
        Assert.Equal(1L, defaults[81].IntegerValue);
        Assert.Equal(0.06m, defaults[96].NumberValue);
        Assert.Equal(0.1m, defaults[110].NumberValue);
    }

    [Fact]
    public void CategoryInputDefaultsPreserveAllExplicitValuesAndKinds()
    {
        var defaults = CtrCatinputLayout.CategoryInputDefaults;
        Assert.Equal(235, defaults.Count);
        Assert.Equal(Enumerable.Range(18, 235), defaults.Keys.OrderBy(column => column));

        var catOneColumns = defaults
            .Where(item => item.Value.TextValue == "Cat 1")
            .Select(item => item.Key)
            .ToArray();
        Assert.Equal(
            new[] { 18, 32, 48, 61, 69, 76, 92, 104, 112, 117, 122, 127, 132, 136, 155, 198, 243 },
            catOneColumns);

        Assert.Equal(CtrCellValueKind.Integer, defaults[19].Kind);
        Assert.Equal(1000L, defaults[19].IntegerValue);
        Assert.Equal(CtrCellValueKind.Text, defaults[153].Kind);
        Assert.Equal(string.Empty, defaults[153].TextValue);
        Assert.Equal(CtrCellValueKind.Number, defaults[169].Kind);
        Assert.Equal(0.75m, defaults[169].NumberValue);
        Assert.Equal(266666.67m, defaults[184].NumberValue);
        Assert.All(defaults.Values, value => Assert.True(
            value.Kind switch
            {
                CtrCellValueKind.Text => value.TextValue is not null
                    && value.IntegerValue is null && value.NumberValue is null,
                CtrCellValueKind.Integer => value.TextValue is null
                    && value.IntegerValue.HasValue && value.NumberValue is null,
                CtrCellValueKind.Number => value.TextValue is null
                    && value.IntegerValue is null && value.NumberValue.HasValue,
                _ => false
            }));
    }

    [Fact]
    public void FacadeForwardsTheSplitLayoutAndDefaultMaps()
    {
        Assert.Same(CtrCatinputHeaders.Row1, CtrCatinputLayout.Row1);
        Assert.Same(CtrCatinputHeaders.Row2, CtrCatinputLayout.Row2);
        Assert.Same(CtrCatinputHeaders.Row3, CtrCatinputLayout.Row3);
        Assert.Same(CtrCatinputHeaders.OrbRow26, CtrCatinputLayout.OrbRow26);
        Assert.Same(CtrSchemeDetailsLayout.Row2, CtrCatinputLayout.SchemeDetailsRow2);
        Assert.Same(CtrSchemeDetailsLayout.Defaults, CtrCatinputLayout.SchemeDetailsDefaults);
        Assert.Same(CtrCategoryInputDefaults.Values, CtrCatinputLayout.CategoryInputDefaults);
    }
}
