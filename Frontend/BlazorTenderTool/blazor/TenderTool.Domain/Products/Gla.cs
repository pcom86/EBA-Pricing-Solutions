#nullable enable

using System.Numerics;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class Gla : Product
{
    private static readonly string[] FieldKeys =
    [ // standards-allow: HARDCODED_LIST -- supported category schema keys, not business choices or reference values
        "pensioner_category",
        "cover_type",
        "benefit_multiple",
        "cover_net_of_tax",
        "include_orb",
        "nra",
        "deferred_retirals",
        "deferred_retirement_age",
        "include_conversion_option",
        "conversion_option_structure",
        "include_cover_to_continue",
        "ctc_definition"
    ];

    private readonly CategoryMasterData _masterData;
    private readonly IReadOnlyDictionary<string, CategoryFieldReference> _fieldReferences;
    private readonly IReadOnlyList<string> _coverTypeChoices;
    private readonly IReadOnlyList<string> _orbChoices;
    private readonly IReadOnlyList<string> _deferredNraChoices;
    private readonly IReadOnlyList<string> _conversionChoices;
    private readonly IReadOnlyList<string> _ctcChoices;
    private readonly IReadOnlyList<FieldSpec> _fields;
    private readonly string _coverTypeDefault;
    private readonly string _orbDefault;
    private readonly decimal? _benefitMultipleMaximum;

    public Gla(CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        _masterData = masterData;
        _fieldReferences = _masterData.FieldsFor(Code)
            .ToDictionary(field => field.FieldKey, StringComparer.Ordinal);
        _coverTypeChoices = _masterData.Options("COVER_TYPES_STD");
        _orbChoices = _masterData.Options("INCLUDE_ORB");
        _deferredNraChoices = _masterData.Options("DEFERRED_NRA_CHOICES");
        _conversionChoices = _masterData.Options("CONVERSION_STRUCTURES");
        _ctcChoices = _masterData.Options("CTC_DEFS");
        _coverTypeDefault = GetTextDefault("cover_type", _coverTypeChoices);
        _orbDefault = GetTextDefault("include_orb", _orbChoices);
        _benefitMultipleMaximum = ToDecimal(_masterData.BenefitMultipleMax(Code));
        _fields = BuildFields();
    }

    public override string Code => "GLA";

    public override string Name => "Group Life Assurance";

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() =>
        new GlaCategory(_coverTypeDefault, _orbDefault);

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var hasCategoryName = tile.TryGetValue("category_name", out var categoryName);
        return FromTile(new GlaTile
        {
            HasCategoryName = hasCategoryName,
            CategoryName = categoryName,
            Fields = tile
        });
    }

    public GlaCategory FromTile(GlaTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var fields = tile.Fields;
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        var coverType = Get("cover_type");
        var includeOrb = Get("include_orb");
        return new GlaCategory(_coverTypeDefault, _orbDefault)
        {
            CategoryName = tile.HasCategoryName
                ? AccidentalDeathCategory.PythonString(tile.CategoryName)
                : "",
            PensionerCategory = EducationCategory.ToBoolean(
                Get("pensioner_category")),
            CoverType = AccidentalDeathCategory.IsTruthy(coverType)
                ? AccidentalDeathCategory.PythonString(coverType)
                : _coverTypeDefault,
            BenefitMultiple = ToDecimal(Get("benefit_multiple")),
            CoverNetOfTax = EducationCategory.ToBoolean(Get("cover_net_of_tax")),
            IncludeOrb = AccidentalDeathCategory.IsTruthy(includeOrb)
                ? AccidentalDeathCategory.PythonString(includeOrb)
                : _orbDefault,
            Nra = EducationCategory.ToDecimal(Get("nra")),
            DeferredRetirals = EducationCategory.ToBoolean(
                Get("deferred_retirals")),
            DeferredRetirementAge = EducationCategory.ToInteger(
                Get("deferred_retirement_age")),
            IncludeConversionOption = EducationCategory.ToBoolean(
                Get("include_conversion_option")),
            ConversionOptionStructure = ToText(Get("conversion_option_structure")),
            IncludeCoverToContinue = EducationCategory.ToBoolean(
                Get("include_cover_to_continue")),
            CtcDefinition = ToText(Get("ctc_definition"))
        };
    }

    public override List<ValidationIssue> ValidateFields(
        IProductCategoryData? category,
        int index)
    {
        if (category is not GlaCategory
            || category is not IProductRuleCategory ruleCategory)
        {
            return [];
        }

        var issues = ProductRules.CheckChoiceFields(
            Code,
            Fields,
            ruleCategory,
            index);
        issues.AddRange(ProductRules.CheckBenefitMultiple(
            Code,
            ruleCategory,
            index,
            coverTypeAttribute: "cover_type",
            maximum: _benefitMultipleMaximum));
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
        var fields = new List<FieldSpec>(FieldKeys.Length);
        foreach (var key in FieldKeys)
        {
            var field = GetFieldReference(key);
            switch (key)
            {
                case "cover_type":
                    fields.Add(CreateField(field, _coverTypeChoices));
                    break;
                case "benefit_multiple":
                    fields.Add(CreateField(
                        field,
                        enabledWhen: category =>
                            category is IProductRuleCategory ruleCategory
                            && ProductRules.CoverTypeUsesMultiple(
                                ruleCategory,
                                "cover_type"),
                        hasDefault: true));
                    break;
                case "include_orb":
                    fields.Add(CreateField(field, _orbChoices));
                    break;
                case "nra":
                    fields.Add(CreateField(
                        field,
                        _masterData.NraChoices(),
                        editable: true,
                        hasDefault: true));
                    break;
                case "deferred_retirement_age":
                    fields.Add(CreateField(
                        field,
                        _deferredNraChoices,
                        enabledWhen: category =>
                            category is GlaCategory gla && gla.DeferredRetirals,
                        hasDefault: true));
                    break;
                case "conversion_option_structure":
                    fields.Add(CreateField(
                        field,
                        _conversionChoices,
                        enabledWhen: category =>
                            category is GlaCategory gla && gla.IncludeConversionOption,
                        hasDefault: true));
                    break;
                case "ctc_definition":
                    fields.Add(CreateField(
                        field,
                        _ctcChoices,
                        enabledWhen: category =>
                            category is GlaCategory gla && gla.IncludeConversionOption,
                        hasDefault: true));
                    break;
                default:
                    fields.Add(CreateField(field));
                    break;
            }
        }

        return fields;
    }

    private FieldSpec CreateField(
        CategoryFieldReference field,
        IReadOnlyList<string>? choices = null,
        Func<IProductCategoryData?, bool>? enabledWhen = null,
        bool editable = false,
        bool hasDefault = false)
    {
        ProductFieldValue? defaultValue = hasDefault
            ? GetFieldDefault(field)
            : null;
        return new FieldSpec(
            field.FieldKey,
            field.Label,
            field.Section,
            field.Kind,
            choices,
            field.NumType,
            enabledWhen: enabledWhen,
            editable: editable,
            hasDefault: defaultValue is not null,
            defaultValue: defaultValue);
    }

    private ProductFieldValue GetFieldDefault(CategoryFieldReference field)
    {
        var rawValue = field.Default;
        if (rawValue is null)
        {
            throw new InvalidOperationException(
                $"Category master data is missing GLA default for field '{field.FieldKey}'.");
        }

        if (field.Kind == "text")
        {
            return ProductFieldValue.FromText(rawValue);
        }

        if (field.Kind != "num")
        {
            throw new InvalidOperationException(
                $"Category master data has an unsupported GLA default type for field '{field.FieldKey}'.");
        }

        var parsed = Coerce.AsNum(rawValue, asInt: field.NumType == "int");
        return parsed switch
        {
            BigInteger integer =>
                ProductFieldValue.FromInteger(checked((long)integer)),
            double number =>
                ProductFieldValue.FromNumber(checked((decimal)number)),
            _ => throw new InvalidOperationException(
                $"Category master data has an invalid GLA numeric default for field '{field.FieldKey}'.")
        };
    }

    private string GetTextDefault(string key, IReadOnlyList<string> choices)
    {
        var value = GetFieldReference(key).Default;
        if (value is null || !choices.Contains(value, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Category master data must provide a valid GLA default for field '{key}'.");
        }

        return value;
    }

    private CategoryFieldReference GetFieldReference(string key) =>
        _fieldReferences.TryGetValue(key, out var field)
            ? field
            : throw new InvalidOperationException(
                $"Category master data is missing GLA field '{key}'.");

    private static string ToText(ProductFieldValue? value) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : "";

    private static decimal? ToDecimal(double? value) =>
        value is null ? null : checked((decimal)value.Value);

    private static decimal? ToDecimal(ProductFieldValue? value) =>
        AccidentalDeathCategory.ToDecimal(value);
}
