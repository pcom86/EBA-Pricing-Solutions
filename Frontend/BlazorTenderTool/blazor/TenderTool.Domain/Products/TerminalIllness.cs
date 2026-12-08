#nullable enable

using System.Numerics;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class TerminalIllness : Product
{
    private const string DefaultCoverType = "Set equal to GLA Cover";
    private static readonly string[] FieldKeys =
    [
        "cover_type",
        "benefit_multiple",
        "maximum_cover",
        "first_year_of_cover",
        "spread_initial_year_cost",
        "initial_year_cost_spread_already"
    ];

    private readonly CategoryMasterData _masterData;
    private readonly IReadOnlyDictionary<string, CategoryFieldReference> _fieldReferences;
    private readonly IReadOnlyList<string> _coverTypeChoices;
    private readonly IReadOnlyList<FieldSpec> _fields;
    private readonly ProductFieldValue _benefitMultipleDefault;
    private readonly ProductFieldValue _maximumCoverDefault;
    private readonly decimal? _benefitMultipleMaximum;
    private readonly MaxCoverCap? _maximumCoverCap;

    public TerminalIllness(CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        _masterData = masterData;
        _fieldReferences = _masterData.FieldsFor(Code)
            .ToDictionary(field => field.FieldKey, StringComparer.Ordinal);
        _coverTypeChoices = _masterData.Options("COVER_TYPES_TIC");
        _benefitMultipleDefault = GetDefault(
            "benefit_multiple");
        _maximumCoverDefault = GetDefault(
            "maximum_cover");
        _benefitMultipleMaximum = ToDecimal(
            _masterData.BenefitMultipleMax(Code));
        _maximumCoverCap = _masterData.MaxCoverCap(Code);
        _fields = BuildFields();
    }

    public override string Code => "Terminal Illness Cover";

    public override string Name => "Terminal Illness Cover";

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() => new TerminalIllnessCategory();

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var hasCategoryName = tile.TryGetValue("category_name", out var categoryName);
        return FromTile(new TerminalIllnessTile
        {
            HasCategoryName = hasCategoryName,
            CategoryName = categoryName,
            Fields = tile
        });
    }

    public TerminalIllnessCategory FromTile(TerminalIllnessTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var fields = tile.Fields;
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        var coverType = Get("cover_type");
        return new TerminalIllnessCategory
        {
            CategoryName = tile.HasCategoryName
                ? AccidentalDeathCategory.PythonString(tile.CategoryName)
                : "",
            CoverType = AccidentalDeathCategory.IsTruthy(coverType)
                ? AccidentalDeathCategory.PythonString(coverType)
                : DefaultCoverType,
            BenefitMultiple = ToDecimal(Get("benefit_multiple")),
            MaximumCover = ToDecimal(Get("maximum_cover")),
            FirstYearOfCover = EducationCategory.ToBoolean(
                Get("first_year_of_cover")),
            SpreadInitialYearCost = EducationCategory.ToBoolean(
                Get("spread_initial_year_cost")),
            InitialYearCostSpreadAlready = EducationCategory.ToBoolean(
                Get("initial_year_cost_spread_already"))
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
                        defaultValue: _benefitMultipleDefault));
                    break;
                case "maximum_cover":
                    fields.Add(CreateField(
                        field,
                        defaultValue: _maximumCoverDefault));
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
        ProductFieldValue? defaultValue = null) =>
        new(
            field.FieldKey,
            field.Label,
            field.Section,
            field.Kind,
            choices,
            field.NumType,
            enabledWhen: enabledWhen,
            hasDefault: defaultValue is not null,
            defaultValue: defaultValue);

    private ProductFieldValue GetDefault(string key)
    {
        var value = GetFieldReference(key).Default;
        if (value is null)
        {
            throw new InvalidOperationException(
                $"Category master data is missing Terminal Illness Cover default for field '{key}'.");
        }

        var parsed = Coerce.AsNum(value, asInt: false);
        return parsed is double number
            ? ProductFieldValue.FromNumber(checked((decimal)number))
            : throw new InvalidOperationException(
                $"Category master data has an invalid Terminal Illness Cover default for field '{key}'.");
    }

    private CategoryFieldReference GetFieldReference(string key) =>
        _fieldReferences.TryGetValue(key, out var field)
            ? field
            : throw new InvalidOperationException(
                $"Category master data is missing Terminal Illness Cover field '{key}'.");

    private static decimal? ToDecimal(ProductFieldValue? value) =>
        AccidentalDeathCategory.ToDecimal(value);

    private static decimal? ToDecimal(double? value) =>
        value is null ? null : checked((decimal)value.Value);
}
