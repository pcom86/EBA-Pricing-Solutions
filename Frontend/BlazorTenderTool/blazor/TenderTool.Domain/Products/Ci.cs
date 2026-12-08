#nullable enable

using System.Globalization;
using System.Numerics;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class Ci : Product
{
    private const string ProductOptionDefault = "Core";
    private static readonly IReadOnlySet<string> AcceleratorField =
        new HashSet<string>([CiVariants.Accelerator], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> StandaloneField =
        new HashSet<string>([CiVariants.Standalone], StringComparer.Ordinal);

    private readonly CategoryMasterData _masterData;
    private readonly FieldDefaults _fieldDefaults;
    private readonly IReadOnlyList<CategoryFieldReference> _fieldReferences;
    private readonly IReadOnlyList<string> _productOptionChoices;
    private readonly IReadOnlyList<string> _coverTypeChoices;
    private readonly IReadOnlyList<string> _orbChoices;
    private readonly IReadOnlyList<string> _deferredNraChoices;
    private readonly IReadOnlyList<string> _standaloneReinstatementChoices;
    private readonly IReadOnlyList<string> _acceleratorReinstatementChoices;
    private readonly IReadOnlyList<FieldSpec> _fields;
    private readonly string _coverTypeDefault;
    private readonly string _includeOrbDefault;
    private readonly decimal? _benefitMultipleMaximum;

    public Ci(CategoryMasterData masterData, FieldDefaults fieldDefaults)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        ArgumentNullException.ThrowIfNull(fieldDefaults);

        _masterData = masterData;
        _fieldDefaults = fieldDefaults;
        _fieldReferences = _masterData.FieldsFor(Code);
        _productOptionChoices = _masterData.Options("CI_PRODUCT_OPTIONS");
        _coverTypeChoices = _masterData.Options("COVER_TYPES_STD");
        _orbChoices = _masterData.Options("INCLUDE_ORB");
        _deferredNraChoices = _masterData.Options("DEFERRED_NRA_CHOICES");
        _standaloneReinstatementChoices =
            _masterData.Options("CI_REINSTATEMENT_SA");
        _acceleratorReinstatementChoices =
            _masterData.Options("CI_REINSTATEMENT_ACC");
        _coverTypeDefault = GetTextDefault("cover_type", _coverTypeChoices);
        _includeOrbDefault = GetTextDefault("include_orb", _orbChoices);
        _benefitMultipleMaximum = ToDecimal(
            _masterData.BenefitMultipleMax(Code));
        _fields = BuildFields();
    }

    public override string Code => "CI";

    public override string Name => "Critical Illness";

    public override IReadOnlyList<Variant> Variants { get; } =
    [
        new(CiVariants.Standalone, "Standalone"),
        new(CiVariants.Accelerator, "Accelerator")
    ];

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() =>
        new CiCategory(
            ProductOptionDefault,
            _coverTypeDefault,
            _includeOrbDefault);

    public new IProductCategoryData NewFor(string? variantKey = null)
    {
        var selectedVariant = variantKey ?? DefaultVariant();
        var category = (CiCategory)New();
        category.Variant = selectedVariant ?? CiVariants.Standalone;

        foreach (var field in FieldsFor(selectedVariant))
        {
            if (field.HasDefault && category.HasField(field.Key))
            {
                category.SetFieldValue(field.Key, field.DefaultValue);
            }
        }

        return category;
    }

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var hasCategoryName = tile.TryGetValue("category_name", out var categoryName);
        ProductFieldValue? Get(string key) =>
            tile.TryGetValue(key, out var value) ? value : null;

        return FromTile(new CiTile
        {
            HasCategoryName = hasCategoryName,
            CategoryName = categoryName,
            Selection = new ProductVariantTile
            {
                LsdbType = Get("lsdb_type"),
                CiType = Get("ci_type"),
                Variant = Get("variant"),
                Product = Get("product"),
                Fields = tile
            }
        });
    }

    public CiCategory FromTile(CiTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var selection = tile.Selection;
        var fields = selection.Fields;
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        var productOption = Get("product_option");
        var coverType = Get("cover_type");
        var includeOrb = Get("include_orb");
        return new CiCategory(
            ProductOptionDefault,
            _coverTypeDefault,
            _includeOrbDefault,
            ProductRules.VariantFrom(selection, CiVariants.Standalone))
        {
            CategoryName = tile.HasCategoryName
                ? AccidentalDeathCategory.PythonString(tile.CategoryName)
                : "",
            ProductOption = AccidentalDeathCategory.IsTruthy(productOption)
                ? AccidentalDeathCategory.PythonString(productOption)
                : ProductOptionDefault,
            CoverType = AccidentalDeathCategory.IsTruthy(coverType)
                ? AccidentalDeathCategory.PythonString(coverType)
                : _coverTypeDefault,
            BenefitMultiple = ToDecimal(Get("benefit_multiple")),
            MaximumCoverAmount = ToDecimal(Get("maximum_cover_amount")),
            IncludeOrb = AccidentalDeathCategory.IsTruthy(includeOrb)
                ? AccidentalDeathCategory.PythonString(includeOrb)
                : _includeOrbDefault,
            Nra = EducationCategory.ToDecimal(Get("nra")),
            DeferredRetirals = EducationCategory.ToBoolean(
                Get("deferred_retirals")),
            DeferredRetirementAge = EducationCategory.ToInteger(
                Get("deferred_retirement_age")),
            IncludeConversionOption = EducationCategory.ToBoolean(
                Get("include_conversion_option")),
            ReinstatementOfGlaCover = EducationCategory.ToBoolean(
                Get("reinstatement_of_gla_cover")),
            ReinstatementPeriod = ToText(Get("reinstatement_period")),
            CoverToContinue = EducationCategory.ToBoolean(
                Get("cover_to_continue"))
        };
    }

    public override List<ValidationIssue> ValidateFields(
        IProductCategoryData? category,
        int index)
    {
        if (category is not CiCategory ci
            || category is not IProductRuleCategory ruleCategory)
        {
            return [];
        }

        var issues = ProductRules.CheckChoiceFields(
            Code,
            FieldsFor(ci.Variant),
            ruleCategory,
            index);
        issues.AddRange(ProductRules.CheckBenefitMultiple(
            Code,
            ruleCategory,
            index,
            coverTypeAttribute: "cover_type",
            maximum: _benefitMultipleMaximum));

        var cap = _masterData.CiMaxCover(ci.ProductOption);
        if (cap is null)
        {
            issues.Add(new Issue(
                Code,
                "product_option",
                index,
                $"Unrecognised product option ({PythonRepr(ci.ProductOption)}) — cannot "
                + "determine the maximum cover cap. Must be one of: "
                + $"{string.Join(", ", _productOptionChoices)}."));
        }
        else
        {
            issues.AddRange(ProductRules.CheckAmount(
                Code,
                ruleCategory,
                index,
                "maximum_cover_amount",
                GetFieldReference(
                    "maximum_cover_amount",
                    CiVariants.Standalone).Label,
                maximum: ToDecimal(cap)));
        }

        issues.AddRange(ProductRules.CheckNra(
            Code,
            ruleCategory,
            index,
            _masterData));
        issues.AddRange(ProductRules.CheckDeferred(Code, ruleCategory, index));

        return issues
            .Select(issue => new ValidationIssue(
                issue.Area,
                issue.Field,
                issue.Index,
                issue.Message,
                issue.Severity == "warn"
                    ? ValidationSeverity.Warning
                    : ValidationSeverity.Error))
            .ToList();
    }

    private IReadOnlyList<FieldSpec> BuildFields()
    {
        var fields = new List<FieldSpec>
        {
            CreateField(
                GetFieldReference("product_option"),
                choices: _productOptionChoices),
            CreateField(
                GetFieldReference("cover_type"),
                choices: _coverTypeChoices),
            CreateField(
                GetFieldReference("benefit_multiple"),
                enabledWhen: category =>
                    category is IProductRuleCategory ruleCategory
                    && ProductRules.CoverTypeUsesMultiple(
                        ruleCategory,
                        "cover_type"),
                defaultValue: ProductFieldValue.FromNumber(2m)),
            CreateField(
                GetFieldReference(
                    "maximum_cover_amount",
                    CiVariants.Accelerator),
                variants: AcceleratorField,
                defaultValue: GetFieldDefault(
                    "maximum_cover_amount",
                    CiVariants.Accelerator)),
            CreateField(
                GetFieldReference(
                    "maximum_cover_amount",
                    CiVariants.Standalone),
                variants: StandaloneField,
                defaultValue: GetFieldDefault(
                    "maximum_cover_amount",
                    CiVariants.Standalone)),
            CreateField(
                GetFieldReference("include_orb"),
                choices: _orbChoices),
            CreateField(
                GetFieldReference("nra"),
                choices: _masterData.NraChoices(),
                editable: true,
                defaultValue: ProductFieldValue.FromNumber(65m)),
            CreateField(GetFieldReference("deferred_retirals")),
            CreateField(
                GetFieldReference("deferred_retirement_age"),
                choices: _deferredNraChoices,
                enabledWhen: category =>
                    category is CiCategory ci && ci.DeferredRetirals,
                defaultValue: ProductFieldValue.FromInteger(70)),
            CreateField(
                GetFieldReference("include_conversion_option"),
                enabledWhen: category =>
                    category is CiCategory ci
                    && _masterData.AllowsConversion(ci.ProductOption)),
            CreateField(
                GetFieldReference("reinstatement_of_gla_cover")),
            CreateField(
                GetFieldReference(
                    "reinstatement_period",
                    CiVariants.Standalone),
                choices: _standaloneReinstatementChoices,
                variants: StandaloneField,
                enabledWhen: category =>
                    category is CiCategory ci && ci.ReinstatementOfGlaCover,
                defaultValue: GetFieldDefault(
                    "reinstatement_period",
                    CiVariants.Standalone)),
            CreateField(
                GetFieldReference(
                    "reinstatement_period",
                    CiVariants.Accelerator),
                choices: _acceleratorReinstatementChoices,
                variants: AcceleratorField,
                enabledWhen: category =>
                    category is CiCategory ci && ci.ReinstatementOfGlaCover,
                defaultValue: GetFieldDefault(
                    "reinstatement_period",
                    CiVariants.Accelerator)),
            CreateField(
                GetFieldReference(
                    "cover_to_continue",
                    CiVariants.Accelerator),
                variants: AcceleratorField)
        };

        return fields;
    }

    private static FieldSpec CreateField(
        CategoryFieldReference field,
        IReadOnlyList<string>? choices = null,
        IReadOnlySet<string>? variants = null,
        Func<IProductCategoryData?, bool>? enabledWhen = null,
        bool editable = false,
        ProductFieldValue? defaultValue = null) =>
        new(
            field.FieldKey,
            field.Label,
            field.Section,
            field.Kind,
            choices,
            field.NumType,
            variants,
            enabledWhen: enabledWhen,
            editable: editable,
            hasDefault: defaultValue is not null,
            defaultValue: defaultValue);

    private ProductFieldValue? GetFieldDefault(
        string key,
        string variant)
    {
        var field = GetFieldReference(key, variant);
        var value = _fieldDefaults.Default(Code, key, variant);
        if (value is null)
        {
            return null;
        }

        if (field.Kind == "text"
            && value.Value.Kind == FieldDefaultValueKind.Text)
        {
            return ProductFieldValue.FromText(value.Value.TextValue);
        }

        if (field.Kind == "num" && field.NumType == "float")
        {
            return value.Value.Kind switch
            {
                FieldDefaultValueKind.Integer =>
                    ProductFieldValue.FromNumber(
                        checked((decimal)value.Value.IntegerValue!.Value)),
                FieldDefaultValueKind.Number =>
                    ProductFieldValue.FromNumber(
                        checked((decimal)value.Value.NumberValue!.Value)),
                _ => throw InvalidFieldDefault(key)
            };
        }

        throw InvalidFieldDefault(key);
    }

    private string GetTextDefault(
        string key,
        IReadOnlyList<string> choices)
    {
        var value = GetFieldReference(key).Default;
        if (value is null || !choices.Contains(value, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Category master data must provide a valid CI default for field '{key}'.");
        }

        return value;
    }

    private CategoryFieldReference GetFieldReference(
        string key,
        string? variant = null) =>
        _fieldReferences.FirstOrDefault(field =>
            field.FieldKey == key && field.Variant == variant)
        ?? _fieldReferences.FirstOrDefault(field =>
            field.FieldKey == key && string.IsNullOrEmpty(field.Variant))
        ?? throw new InvalidOperationException(
            $"Category master data is missing CI field '{key}'.");

    private static InvalidOperationException InvalidFieldDefault(string key) =>
        new($"Category master data has an invalid CI default for field '{key}'.");

    private static decimal? ToDecimal(double? value) =>
        value is null ? null : checked((decimal)value.Value);

    private static decimal? ToDecimal(ProductFieldValue? value) =>
        AccidentalDeathCategory.ToDecimal(value);

    private static string ToText(ProductFieldValue? value) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : "";

    private static string PythonRepr(string? value) =>
        value is null
            ? "None"
            : $"'{value.Replace("\\", "\\\\").Replace("'", "\\'", StringComparison.Ordinal)}'";
}
