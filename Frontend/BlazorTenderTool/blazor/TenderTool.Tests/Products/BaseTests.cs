#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class BaseTests
{
    [Fact]
    public void VariantLookupAndProductDefaultsMatchSource()
    {
        var first = new Variant("first", "First", "Synthetic basis");
        var product = new TestProduct(
            name: "Synthetic product",
            variants: [first, new("second", "Second")]);

        Assert.True(product.HasVariants());
        Assert.Equal("first", product.DefaultVariant());
        Assert.Same(first, product.Variant("first"));
        Assert.Null(product.Variant("FIRST"));
        Assert.Equal("First", product.VariantLabel("first"));
        Assert.Equal("Synthetic basis", product.BasisFor("first"));
        Assert.Equal("Synthetic product", product.VariantLabel("missing"));
        Assert.Null(product.BasisFor("missing"));

        var noVariants = new TestProduct(name: "Plain");
        Assert.False(noVariants.HasVariants());
        Assert.Null(noVariants.DefaultVariant());
        Assert.Equal("Plain", noVariants.VariantLabel(null));
        Assert.Null(noVariants.BasisFor(null));
    }

    [Fact]
    public void FieldSpecPreservesVariantPredicateAndDefaultSemantics()
    {
        var category = new TestCategory();
        var anyVariant = new FieldSpec("base", "Base", "Section", "text");
        var noVariants = new FieldSpec(
            "none",
            "None",
            "Section",
            "text",
            variants: new HashSet<string>(StringComparer.Ordinal));
        var specific = new FieldSpec(
            "specific",
            "Specific",
            "Section",
            "num",
            variants: new HashSet<string>(["accelerator"], StringComparer.Ordinal),
            numType: "int",
            visibleWhen: _ => false,
            enabledWhen: _ => false,
            editable: true);
        var caseInsensitiveSet = new FieldSpec(
            "case-sensitive",
            "Case sensitive",
            "Section",
            "text",
            variants: new HashSet<string>(
                ["accelerator"],
                StringComparer.OrdinalIgnoreCase));
        var explicitNull = new FieldSpec(
            "null",
            "Null",
            "Section",
            "text",
            hasDefault: true);
        var zero = new FieldSpec(
            "zero",
            "Zero",
            "Section",
            "num",
            hasDefault: true,
            defaultValue: ProductFieldValue.FromInteger(0));
        var empty = new FieldSpec(
            "empty",
            "Empty",
            "Section",
            "text",
            hasDefault: true,
            defaultValue: ProductFieldValue.FromText(""));

        Assert.True(anyVariant.AppliesToVariant(null));
        Assert.True(anyVariant.AppliesToVariant("accelerator"));
        Assert.False(noVariants.AppliesToVariant(null));
        Assert.True(specific.AppliesToVariant("accelerator"));
        Assert.False(specific.AppliesToVariant("Accelerator"));
        Assert.False(caseInsensitiveSet.AppliesToVariant("Accelerator"));
        Assert.True(anyVariant.IsRevealed(category));
        Assert.True(anyVariant.IsEnabled(category));
        Assert.False(specific.IsRevealed(category));
        Assert.False(specific.IsEnabled(category));
        Assert.False(anyVariant.HasDefault);
        Assert.True(explicitNull.HasDefault);
        Assert.Null(explicitNull.DefaultValue);
        Assert.Equal(0, zero.DefaultValue?.IntegerValue);
        Assert.Equal("", empty.DefaultValue?.TextValue);
        Assert.Equal("int", specific.NumType);
        Assert.True(specific.Editable);
    }

    [Fact]
    public void ProductRowsPreserveOrderAndOnlyVisibleRowsApplyReveal()
    {
        var hidden = new FieldSpec(
            "hidden",
            "Hidden",
            "Synthetic",
            "bool",
            visibleWhen: _ => false);
        var visible = new FieldSpec(
            "visible",
            "Visible",
            "Synthetic",
            "text");
        var variantOnly = new FieldSpec(
            "variant",
            "Variant",
            "Synthetic",
            "text",
            variants: new HashSet<string>(["accelerator"]));
        var product = new TestProduct(
            fields: [hidden, visible, variantOnly]);

        Assert.Equal(
            ["hidden", "visible"],
            product.FieldsFor().Select(field => field.Key));
        Assert.Equal(
            ["category_name", "hidden", "visible"],
            product.GridRows().Select(field => field.Key));
        Assert.Equal(
            ["category_name", "visible"],
            product.VisibleRows(new TestCategory())
                .Select(field => field.Key));
        Assert.Equal(
            ["category_name", "hidden", "visible", "variant"],
            product.GridRows("accelerator").Select(field => field.Key));
        Assert.Equal(
            ["category_name", "hidden", "visible"],
            product.GridRows("standalone").Select(field => field.Key));
        Assert.Same(Product.NameSpec, product.GridRows()[0]);
        Assert.NotSame(product.GridRows(), product.GridRows());
    }

    [Fact]
    public void NewForStampsVariantAndAppliesPresentDefaultsInSourceOrder()
    {
        var product = new TestProduct(
            variants: [new("standalone", "Standalone"), new("accelerator", "Accelerator")],
            fields:
            [
                new(
                    "base",
                    "Base",
                    "Synthetic",
                    "text",
                    hasDefault: true,
                    defaultValue: ProductFieldValue.FromText("Synthetic default")),
                new(
                    "standalone",
                    "Standalone",
                    "Synthetic",
                    "num",
                    variants: new HashSet<string>(["standalone"]),
                    hasDefault: true,
                    defaultValue: ProductFieldValue.FromInteger(1)),
                new(
                    "accelerator",
                    "Accelerator",
                    "Synthetic",
                    "num",
                    variants: new HashSet<string>(["accelerator"]),
                    hasDefault: true,
                    defaultValue: ProductFieldValue.FromInteger(2)),
                new(
                    "explicit-null",
                    "Explicit null",
                    "Synthetic",
                    "text",
                    hasDefault: true),
                new(
                    "missing",
                    "Missing",
                    "Synthetic",
                    "text",
                    hasDefault: true,
                    defaultValue: ProductFieldValue.FromText("ignored"))
            ],
            categoryFields: new HashSet<string>(
                ["base", "standalone", "accelerator", "explicit-null"]));

        var accelerator = (TestCategory)product.NewFor("accelerator");
        Assert.Equal("accelerator", accelerator.Variant);
        Assert.Equal("Synthetic default", accelerator.Values["base"]?.TextValue);
        Assert.Equal(2, accelerator.Values["accelerator"]?.IntegerValue);
        Assert.Null(accelerator.Values["explicit-null"]);
        Assert.False(accelerator.Values.ContainsKey("missing"));
        Assert.False(accelerator.Values.ContainsKey("standalone"));

        var defaultVariant = (TestCategory)product.NewFor();
        Assert.Equal("standalone", defaultVariant.Variant);
        Assert.True(defaultVariant.Values.ContainsKey("base"));
        Assert.False(defaultVariant.Values.ContainsKey("standalone"));
        Assert.False(defaultVariant.Values.ContainsKey("accelerator"));
    }

    [Fact]
    public void NewForSkipsVariantStampWhenCategoryHasNoVariantField()
    {
        var category = new TestCategory(hasVariantField: false);
        var product = new TestProduct(
            variants: [new("one", "One")],
            category: category);

        var created = product.NewFor("one");

        Assert.Null(created.Variant);
        Assert.False(created.HasVariantField);
    }

    [Fact]
    public void BaseHooksThrowAndBaseValidationReturnsEmpty()
    {
        var product = new TestProduct();

        Assert.Throws<NotImplementedException>(() => product.FromTile(
            new Dictionary<string, ProductFieldValue?>()));
        Assert.Empty(product.ValidateFields(null, 0));
    }

    private sealed class TestProduct(
        string name = "",
        IReadOnlyList<Variant>? variants = null,
        IReadOnlyList<FieldSpec>? fields = null,
        IReadOnlySet<string>? categoryFields = null,
        TestCategory? category = null) : Product
    {
        public override string Name => name;
        public override IReadOnlyList<Variant> Variants =>
            variants ?? Array.Empty<Variant>();
        public override IReadOnlyList<FieldSpec> Fields =>
            fields ?? Array.Empty<FieldSpec>();

        public override IProductCategoryData New() =>
            category ?? new TestCategory(
                fields: categoryFields ?? fields?.Select(field => field.Key));
    }

    private sealed class TestCategory : IProductCategoryData
    {
        public TestCategory(
            bool hasVariantField = true,
            IEnumerable<string>? fields = null)
        {
            HasVariantField = hasVariantField;
            if (fields is not null)
            {
                foreach (var field in fields)
                {
                    AvailableFields.Add(field);
                }
            }
        }

        public bool HasVariantField { get; }
        public string? Variant { get; set; }
        private HashSet<string> AvailableFields { get; } =
            new(StringComparer.Ordinal);
        public Dictionary<string, ProductFieldValue?> Values { get; } =
            new(StringComparer.Ordinal);

        public bool HasField(string key) => AvailableFields.Contains(key);

        public void SetFieldValue(string key, ProductFieldValue? value) =>
            Values.Add(key, value);
    }
}
