#nullable enable

using System.Numerics;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class SpouseLsdb : Product
{
    private const string DefaultCoverType = "Multiple";

    private readonly CategoryMasterData _masterData;
    private readonly IReadOnlyDictionary<string, CategoryFieldReference> _fieldReferences;
    private readonly IReadOnlyList<string> _fieldKeys;
    private readonly IReadOnlyList<string> _coverTypeChoices;
    private readonly IReadOnlyList<string> _nraChoices;
    private readonly IReadOnlyList<string> _deferredNraChoices;
    private readonly IReadOnlyList<FieldSpec> _fields;
    private readonly string _coverTypeDefault;
    private readonly ProductFieldValue _benefitMultipleDefault;
    private readonly ProductFieldValue _maximumCoverDefault;
    private readonly ProductFieldValue _nraDefault;
    private readonly ProductFieldValue _deferredAgeDefault;
    private readonly decimal? _benefitMultipleMaximum;
    private readonly MaxCoverCap? _maximumCoverCap;

    public SpouseLsdb(CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        _masterData = masterData;
        var fields = _masterData.FieldsFor(Code)
            .Where(field =>
                field.FieldKey is not "include_conversion_option" and not "ctc_definition")
            .ToArray();
        _fieldReferences = fields
            .ToDictionary(field => field.FieldKey, StringComparer.Ordinal);
        _fieldKeys = fields.Select(field => field.FieldKey).ToArray();
        _coverTypeChoices = _masterData.Options("COVER_TYPES_STD");
        _nraChoices = _masterData.NraChoices();
        _deferredNraChoices = _masterData.Options("DEFERRED_NRA_CHOICES");
        _coverTypeDefault = GetTextDefault("cover_type", _coverTypeChoices);
        _benefitMultipleDefault = GetDefault(
            "benefit_multiple",
            ProductFieldValueKind.Number);
        _maximumCoverDefault = GetDefault(
            "maximum_cover",
            ProductFieldValueKind.Number);
        _nraDefault = GetDefault("nra", ProductFieldValueKind.Number);
        _deferredAgeDefault = GetDefault(
            "deferred_retirement_age",
            ProductFieldValueKind.Integer);
        _benefitMultipleMaximum = ToDecimal(
            _masterData.BenefitMultipleMax(Code));
        _maximumCoverCap = _masterData.MaxCoverCap(Code);
        _fields = BuildFields();
    }

    public override string Code => "Spouse - LSDB";

    public override string Name => "Spouse — LSDB";

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() =>
        new SpouseLsdbCategory(DefaultCoverType);

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var hasCategoryName = tile.TryGetValue("category_name", out var categoryName);
        return FromTile(new SpouseLsdbTile
        {
            HasCategoryName = hasCategoryName,
            CategoryName = categoryName,
            Fields = tile
        });
    }

    public SpouseLsdbCategory FromTile(SpouseLsdbTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var fields = tile.Fields;
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        var coverType = Get("cover_type");
        return new SpouseLsdbCategory(_coverTypeDefault)
        {
            CategoryName = tile.HasCategoryName
                ? AccidentalDeathCategory.PythonString(tile.CategoryName)
                : "",
            CoverType = AccidentalDeathCategory.IsTruthy(coverType)
                ? AccidentalDeathCategory.PythonString(coverType)
                : DefaultCoverType,
            BenefitMultiple = ToDecimal(Get("benefit_multiple")),
            MaximumCover = ToDecimal(Get("maximum_cover")),
            Nra = EducationCategory.ToDecimal(Get("nra")),
            DeferredRetirals = EducationCategory.ToBoolean(
                Get("deferred_retirals")),
            DeferredRetirementAge = EducationCategory.ToInteger(
                Get("deferred_retirement_age")),
            IncludeCoverToContinue = EducationCategory.ToBoolean(
                Get("include_cover_to_continue"))
        };
    }

    public override List<ValidationIssue> ValidateFields(
        IProductCategoryData? category,
        int index)
    {
        if (category is not IProductRuleCategory ruleCategory)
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
        issues.AddRange(ProductRules.CheckAmount(
            Code,
            ruleCategory,
            index,
            "maximum_cover",
            GetFieldReference("maximum_cover").Label,
            maximum: _maximumCoverCap is null
                ? null
                : ToDecimal(_maximumCoverCap.Cap),
            soft: _maximumCoverCap?.Soft ?? false));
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
        var fields = new List<FieldSpec>(_fieldKeys.Count);
        foreach (var key in _fieldKeys)
        {
            var field = GetFieldReference(key);
            switch (key)
            {
                case "cover_type":
                    fields.Add(CreateField(
                        field,
                        _coverTypeChoices,
                        defaultValue: ProductFieldValue.FromText(_coverTypeDefault)));
                    break;
                case "benefit_multiple":
                    fields.Add(CreateField(
                        field,
                        enabledWhen: category =>
                            category is IProductRuleCategory ruleCategory
                            && ProductRules.CoverTypeUsesMultiple(
                                ruleCategory,
                                "cover_type"),
                        defaultValue: _benefitMultipleDefault));
                    break;
                case "maximum_cover":
                    fields.Add(CreateField(
                        field,
                        defaultValue: _maximumCoverDefault));
                    break;
                case "nra":
                    fields.Add(CreateField(
                        field,
                        _nraChoices,
                        editable: true,
                        defaultValue: _nraDefault));
                    break;
                case "deferred_retirement_age":
                    fields.Add(CreateField(
                        field,
                        _deferredNraChoices,
                        enabledWhen: category =>
                            category is SpouseLsdbCategory spouse
                            && spouse.DeferredRetirals,
                        defaultValue: _deferredAgeDefault));
                    break;
                default:
                    fields.Add(CreateField(field));
                    break;
            }
        }

        return fields;
    }

    private static FieldSpec CreateField(
        CategoryFieldReference field,
        IReadOnlyList<string>? choices = null,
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
            enabledWhen: enabledWhen,
            editable: editable,
            hasDefault: defaultValue is not null,
            defaultValue: defaultValue);

    private ProductFieldValue GetDefault(
        string key,
        ProductFieldValueKind expectedKind)
    {
        var value = GetFieldReference(key).Default;
        if (value is null)
        {
            throw new InvalidOperationException(
                $"Category master data is missing Spouse - LSDB default for field '{key}'.");
        }

        if (expectedKind == ProductFieldValueKind.Text)
        {
            return ProductFieldValue.FromText(value);
        }

        var parsed = Coerce.AsNum(
            value,
            asInt: expectedKind == ProductFieldValueKind.Integer);
        return parsed switch
        {
            BigInteger integer when expectedKind == ProductFieldValueKind.Integer =>
                ProductFieldValue.FromInteger(checked((long)integer)),
            double number when expectedKind == ProductFieldValueKind.Number =>
                ProductFieldValue.FromNumber(checked((decimal)number)),
            _ => throw new InvalidOperationException(
                $"Category master data has an invalid Spouse - LSDB default for field '{key}'.")
        };
    }

    private string GetTextDefault(
        string key,
        IReadOnlyList<string> choices)
    {
        var value = GetFieldReference(key).Default;
        if (value is null || !choices.Contains(value, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Category master data must provide a valid Spouse - LSDB default for field '{key}'.");
        }

        return value;
    }

    private CategoryFieldReference GetFieldReference(string key) =>
        _fieldReferences.TryGetValue(key, out var field)
            ? field
            : throw new InvalidOperationException(
                $"Category master data is missing Spouse - LSDB field '{key}'.");

    private static decimal? ToDecimal(ProductFieldValue? value) =>
        AccidentalDeathCategory.ToDecimal(value);

    private static decimal? ToDecimal(double? value) =>
        value is null ? null : checked((decimal)value.Value);
}
