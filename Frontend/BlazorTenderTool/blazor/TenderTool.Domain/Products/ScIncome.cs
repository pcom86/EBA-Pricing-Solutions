#nullable enable

using System.Numerics;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class ScIncome : Product
{
    private static readonly string[] FieldKeys =
    [
        "cover_type",
        "include_conversion_option",
        "nra",
        "deferred_retirals",
        "deferred_retirement_age",
        "include_cover_to_continue"
    ];

    private readonly CategoryMasterData _masterData;
    private readonly IReadOnlyDictionary<string, CategoryFieldReference> _fieldReferences;
    private readonly IReadOnlyList<string> _coverTypeChoices;
    private readonly IReadOnlyList<string> _nraChoices;
    private readonly IReadOnlyList<string> _deferredNraChoices;
    private readonly IReadOnlyList<FieldSpec> _fields;
    private readonly string _coverTypeDefault;
    private readonly ProductFieldValue _nraDefault;
    private readonly ProductFieldValue _deferredAgeDefault;

    public ScIncome(CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        _masterData = masterData;
        _fieldReferences = _masterData.FieldsFor(Code)
            .ToDictionary(field => field.FieldKey, StringComparer.Ordinal);
        _coverTypeChoices = _masterData.Options("COVER_TYPES_SC");
        _nraChoices = _masterData.NraChoices();
        _deferredNraChoices = _masterData.Options("DEFERRED_NRA_CHOICES");

        if (_coverTypeChoices.Count == 0)
        {
            throw new InvalidOperationException(
                "Category master data must provide a COVER_TYPES_SC option.");
        }

        _coverTypeDefault = _coverTypeChoices[0];
        _nraDefault = GetNumberDefault("nra");
        _deferredAgeDefault = GetIntegerDefault("deferred_retirement_age");
        _fields = BuildFields();
    }

    public override string Code => "Spouses & Children's Income Cover";

    public override string Name => "Spouses & Children's Income Cover";

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() =>
        new ScIncomeCategory(_coverTypeDefault);

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var hasCategoryName = tile.TryGetValue("category_name", out var categoryName);
        return FromTile(new ScIncomeTile
        {
            HasCategoryName = hasCategoryName,
            CategoryName = categoryName,
            Fields = tile
        });
    }

    public ScIncomeCategory FromTile(ScIncomeTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var fields = tile.Fields;
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        var coverType = Get("cover_type");
        return new ScIncomeCategory(_coverTypeDefault)
        {
            CategoryName = tile.HasCategoryName
                ? AccidentalDeathCategory.PythonString(tile.CategoryName)
                : "",
            CoverType = AccidentalDeathCategory.IsTruthy(coverType)
                ? AccidentalDeathCategory.PythonString(coverType)
                : _coverTypeDefault,
            IncludeConversionOption = EducationCategory.ToBoolean(
                Get("include_conversion_option")),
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
                    fields.Add(new FieldSpec(
                        field.FieldKey,
                        field.Label,
                        field.Section,
                        field.Kind,
                        _coverTypeChoices,
                        field.NumType,
                        hasDefault: true,
                        defaultValue: ProductFieldValue.FromText(_coverTypeDefault)));
                    break;
                case "nra":
                    fields.Add(new FieldSpec(
                        field.FieldKey,
                        field.Label,
                        field.Section,
                        field.Kind,
                        _nraChoices,
                        field.NumType,
                        editable: true,
                        hasDefault: true,
                        defaultValue: _nraDefault));
                    break;
                case "deferred_retirement_age":
                    fields.Add(new FieldSpec(
                        field.FieldKey,
                        field.Label,
                        field.Section,
                        field.Kind,
                        _deferredNraChoices,
                        field.NumType,
                        enabledWhen: category =>
                            category is ScIncomeCategory sc && sc.DeferredRetirals,
                        hasDefault: true,
                        defaultValue: _deferredAgeDefault));
                    break;
                default:
                    fields.Add(new FieldSpec(
                        field.FieldKey,
                        field.Label,
                        field.Section,
                        field.Kind,
                        numType: field.NumType));
                    break;
            }
        }

        return fields;
    }

    private ProductFieldValue GetNumberDefault(string key)
    {
        var rawValue = GetFieldReference(key).Default;
        if (rawValue is null)
        {
            throw new InvalidOperationException(
                $"Category master data is missing SC Income default for field '{key}'.");
        }

        var parsed = Coerce.AsNum(rawValue, asInt: false);
        return parsed is double number
            ? ProductFieldValue.FromNumber(checked((decimal)number))
            : throw new InvalidOperationException(
                $"Category master data has an invalid SC Income default for field '{key}'.");
    }

    private ProductFieldValue GetIntegerDefault(string key)
    {
        var rawValue = GetFieldReference(key).Default;
        if (rawValue is null)
        {
            throw new InvalidOperationException(
                $"Category master data is missing SC Income default for field '{key}'.");
        }

        var parsed = Coerce.AsNum(rawValue, asInt: true);
        return parsed is BigInteger integer
            ? ProductFieldValue.FromInteger(checked((long)integer))
            : throw new InvalidOperationException(
                $"Category master data has an invalid SC Income default for field '{key}'.");
    }

    private CategoryFieldReference GetFieldReference(string key) =>
        _fieldReferences.TryGetValue(key, out var field)
            ? field
            : throw new InvalidOperationException(
                $"Category master data is missing SC Income field '{key}'.");
}
