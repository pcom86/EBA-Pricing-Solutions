#nullable enable

using TenderTool.Application.Import;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Import;

public sealed class CtrFieldValuesTests
{
    [Fact]
    public void NormalizesCtrLabelsAndReturnsEmptyTextForNullMemberFields()
    {
        var member = new MemberRow();

        Assert.Equal("child_14_plus", CtrFieldValues.AttrFor("Child(Age 14+)"));
        Assert.Equal("benefit_multiple", CtrFieldValues.AttrFor("Benefit Multiple"));
        Assert.Equal(
            string.Empty,
            CtrFieldValues.Cell(member, "salary").TextValue);
        Assert.Equal(
            string.Empty,
            CtrFieldValues.Cell(member, "gla_cat").TextValue);
    }

    [Fact]
    public void WritesTypedProductValuesAndUsesChoiceAndNumericDefaults()
    {
        var (product, benefit) = CtrExportTestData.CreateFieldValueCase();

        var amount = CtrFieldValues.FieldValue(product, benefit, "amount");
        var enabled = CtrFieldValues.FieldValue(product, benefit, "enabled");
        var choice = CtrFieldValues.FieldValue(product, benefit, "choice");
        var note = CtrFieldValues.FieldValue(product, benefit, "note");

        Assert.Equal(CtrCellValueKind.Number, amount.Kind);
        Assert.Equal(5.5m, amount.NumberValue);
        Assert.Equal("Yes", enabled.TextValue);
        Assert.Equal("First", choice.TextValue);
        Assert.Equal(string.Empty, note.TextValue);

        CtrExportTestData.SetField(benefit, "amount", null);
        Assert.Equal(
            0L,
            CtrFieldValues.FieldValue(product, benefit, "amount").IntegerValue);
    }

    [Fact]
    public void SuppliesTextBooleanNumericAndBlankLabelDefaults()
    {
        Assert.Equal(
            "Own Occupation",
            CtrFieldValues.LabelDefault("Definition of Disability").TextValue);
        Assert.Equal("No", CtrFieldValues.LabelDefault("Waiver Included?").TextValue);
        Assert.Equal(
            0L,
            CtrFieldValues.LabelDefault("Benefit Perc 1:").IntegerValue);
        Assert.Equal(
            string.Empty,
            CtrFieldValues.LabelDefault("unclassified").TextValue);
    }

    [Fact]
    public void BuildsDetailBlockMapFromGroupHeaders()
    {
        var blocks = CtrFieldValues.BlockMap();

        Assert.Equal(("GLA", (string?)null), blocks[18]);
        Assert.Equal(("GLA", (string?)null), blocks[31]);
        Assert.Equal(("LSDB", "accelerator"), blocks[32]);
        Assert.Equal(("Extended Family Cover", (string?)null), blocks[252]);
        Assert.DoesNotContain(17, blocks.Keys);
    }
}
