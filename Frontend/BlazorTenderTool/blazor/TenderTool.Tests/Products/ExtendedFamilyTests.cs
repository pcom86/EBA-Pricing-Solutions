#nullable enable

using TenderTool.Domain.Products;

namespace TenderTool.Tests.Products;

public sealed class ExtendedFamilyTests
{
    [Fact]
    public void ProductIdentityFieldsAndNewCategoryMatchSource()
    {
        var product = new ExtendedFamily();

        Assert.Equal("Extended Family Cover", product.Code);
        Assert.Equal("Extended Family Cover", product.Name);
        Assert.Empty(product.Fields);

        var category = Assert.IsType<ExtendedFamilyCategory>(product.New());
        Assert.Equal("", category.CategoryName);
        Assert.False(category.HasVariantField);
        Assert.False(category.HasField("parents"));
        Assert.True(category.HasField("category_name"));
    }

    [Fact]
    public void FromTileUsesOnlyCategoryNameAndMatchesPythonStringification()
    {
        var product = new ExtendedFamily();

        Assert.Equal(
            "",
            Assert.IsType<ExtendedFamilyCategory>(product.FromTile(
                new Dictionary<string, ProductFieldValue?>())).CategoryName);
        Assert.Equal(
            "",
            Assert.IsType<ExtendedFamilyCategory>(product.FromTile(
                new Dictionary<string, ProductFieldValue?>
                {
                    ["category_name"] = ProductFieldValue.FromText("")
                })).CategoryName);
        Assert.Equal(
            "Retail",
            Assert.IsType<ExtendedFamilyCategory>(product.FromTile(
                new Dictionary<string, ProductFieldValue?>
                {
                    ["category_name"] = ProductFieldValue.FromText("Retail"),
                    ["parents"] = ProductFieldValue.FromBoolean(true)
                })).CategoryName);
        Assert.Equal(
            "True",
            Assert.IsType<ExtendedFamilyCategory>(product.FromTile(
                new Dictionary<string, ProductFieldValue?>
                {
                    ["category_name"] = ProductFieldValue.FromBoolean(true)
                })).CategoryName);
        Assert.Equal(
            "1.0",
            Assert.IsType<ExtendedFamilyCategory>(product.FromTile(
                new Dictionary<string, ProductFieldValue?>
                {
                    ["category_name"] = ProductFieldValue.FromNumber(1m)
                })).CategoryName);
        Assert.Equal(
            "1e-07",
            Assert.IsType<ExtendedFamilyCategory>(product.FromTile(
                new Dictionary<string, ProductFieldValue?>
                {
                    ["category_name"] = ProductFieldValue.FromNumber(0.0000001m)
                })).CategoryName);
        Assert.Equal(
            "None",
            Assert.IsType<ExtendedFamilyCategory>(product.FromTile(
                new Dictionary<string, ProductFieldValue?>
                {
                    ["category_name"] = null
                })).CategoryName);
        Assert.Equal(
            "None",
            Assert.IsType<ExtendedFamilyCategory>(product.FromTile(
                new Dictionary<string, ProductFieldValue?>
                {
                    ["category_name"] = ProductFieldValue.FromText(null)
                })).CategoryName);
    }

    [Fact]
    public void ValidateFieldsAlwaysReturnsNoIssues()
    {
        var product = new ExtendedFamily();

        Assert.Empty(product.ValidateFields(null, 0));
        Assert.Empty(product.ValidateFields(new ExtendedFamilyCategory(), 42));
    }
}
