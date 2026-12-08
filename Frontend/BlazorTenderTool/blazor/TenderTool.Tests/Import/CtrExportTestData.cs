#nullable enable

using System.Collections.Generic;
using System.Linq;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Import;

internal static class CtrExportTestData
{
    public static ProductRegistry CreateProducts() =>
        new(CtrProductMaps.PresenceToCode.Values
            .OfType<string>()
            .Distinct(System.StringComparer.Ordinal)
            .Select(code => new TestProduct(code)));

    public static AppState CreateState(params string[] categoryNames)
    {
        var state = new AppState(CreateProducts());
        foreach (var name in categoryNames)
        {
            state.AddCategory(name);
        }

        return state;
    }

    public static CtrCellValue? Cell(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        int row,
        int column) =>
            cells.TryGetValue((row, column), out var value) ? value : null;

    public static (Product Product, IProductRuleCategory Benefit) CreateFieldValueCase() =>
        (new FieldValueProduct(), new FieldValueCategory());

    public static void SetField(
        IProductRuleCategory benefit,
        string key,
        ProductFieldValue? value) =>
            ((FieldValueCategory)benefit).Set(key, value);

    public static void SetQuoteField(
        IProductCategoryData benefit,
        string key,
        ProductFieldValue? value) =>
            ((TestCategory)benefit).Set(key, value);

    private sealed class TestProduct : Product
    {
        private readonly IReadOnlyList<FieldSpec> _fields;

        public TestProduct(string code)
        {
            Code = code;
            _fields = code == "GLA"
                ?
                [
                    new FieldSpec(
                        "cover_type",
                        "Cover Type",
                        "Test",
                        "text",
                        ["Multiple", "Flat"],
                        hasDefault: true,
                        defaultValue: ProductFieldValue.FromText("Multiple")),
                    new FieldSpec(
                        "benefit_multiple",
                        "Benefit Multiple",
                        "Test",
                        "num",
                        enabledWhen: category =>
                            category is TestCategory test
                            && test.Text("cover_type") == "Multiple",
                        hasDefault: true,
                        defaultValue: ProductFieldValue.FromNumber(2m))
                ]
                : [];
        }

        public override string Code { get; }
        public override string Name => Code;
        public override IReadOnlyList<FieldSpec> Fields => _fields;
        public override IReadOnlyList<Variant> Variants =>
            Code is "LSDB" or "CI"
                ?
                [
                    new Variant("accelerator", "Accelerator"),
                    new Variant("standalone", "Standalone")
                ]
                : [];
        public override IProductCategoryData New() => new TestCategory(_fields);
    }

    private sealed class TestCategory : IProductRuleCategory
    {
        private readonly Dictionary<string, ProductFieldValue?> _values;

        public TestCategory(IEnumerable<FieldSpec>? fields = null)
        {
            _values = fields?.Where(field => field.HasDefault)
                .ToDictionary(field => field.Key, field => field.DefaultValue)
                ?? [];
        }

        public bool HasVariantField => false;
        public string? Variant { get; set; }
        public bool HasField(string key) => _values.ContainsKey(key);

        public void SetFieldValue(string key, ProductFieldValue? value) =>
            Set(key, value);

        public bool TryGetFieldValue(string key, out ProductFieldValue? value) =>
            _values.TryGetValue(key, out value);

        public string? Text(string key) =>
            _values.TryGetValue(key, out var value) ? value?.TextValue : null;

        public void Set(string key, ProductFieldValue? value) =>
            _values[key] = value;
    }

    private sealed class FieldValueProduct : Product
    {
        private readonly IReadOnlyList<FieldSpec> _fields =
        [
            new("amount", "Amount", "Test", "num"),
            new("enabled", "Enabled", "Test", "bool"),
            new("choice", "Choice", "Test", "text", ["First", "Second"]),
            new("note", "Note", "Test", "text")
        ];

        public override string Code => "Field test";
        public override string Name => "Field test";
        public override IReadOnlyList<FieldSpec> Fields => _fields;
        public override IProductCategoryData New() => new FieldValueCategory();
    }

    private sealed class FieldValueCategory : IProductRuleCategory
    {
        private readonly Dictionary<string, ProductFieldValue?> _values = new()
        {
            ["amount"] = ProductFieldValue.FromNumber(5.5m),
            ["enabled"] = ProductFieldValue.FromBoolean(true),
            ["choice"] = ProductFieldValue.FromText(string.Empty),
            ["note"] = ProductFieldValue.FromText(string.Empty)
        };

        public bool HasVariantField => false;
        public string? Variant { get; set; }
        public bool HasField(string key) => _values.ContainsKey(key);

        public void SetFieldValue(string key, ProductFieldValue? value) =>
            Set(key, value);

        public bool TryGetFieldValue(string key, out ProductFieldValue? value) =>
            _values.TryGetValue(key, out value);

        public void Set(string key, ProductFieldValue? value) =>
            _values[key] = value;
    }
}
