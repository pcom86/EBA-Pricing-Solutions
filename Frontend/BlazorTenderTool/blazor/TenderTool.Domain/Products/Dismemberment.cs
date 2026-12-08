#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class Dismemberment : Product
{
    private readonly CategoryMasterData _masterData;
    private readonly FieldDefaults _fieldDefaults;
    private readonly IReadOnlyList<FieldSpec> _fields;

    public Dismemberment(
        CategoryMasterData masterData,
        FieldDefaults fieldDefaults)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        ArgumentNullException.ThrowIfNull(fieldDefaults);

        _masterData = masterData;
        _fieldDefaults = fieldDefaults;
        var benefitMultipleDefault = ToProductFieldValue(
            _fieldDefaults.Default(Code, "benefit_multiple"));
        _fields =
        [
            new(
                "cover_type",
                "Cover type",
                "Benefit structure",
                "text",
                choices: _masterData.Options("COVER_TYPES_STD")),
            new(
                "benefit_multiple",
                "Benefit multiple",
                "Benefit structure",
                "num",
                numType: "float",
                enabledWhen: category =>
                    category is IProductRuleCategory ruleCategory
                    && ProductRules.CoverTypeUsesMultiple(
                        ruleCategory,
                        "cover_type"),
                hasDefault: benefitMultipleDefault is not null,
                defaultValue: benefitMultipleDefault),
            new(
                "maximum_cover",
                "Maximum cover",
                "Cover amounts",
                "num",
                numType: "float",
                hasDefault: true,
                defaultValue: ProductFieldValue.FromNumber(5000000m))
        ];
    }

    public override string Code => "Dismemberment";

    public override string Name => "Dismemberment";

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() => new DismembermentCategory();

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        return FromTile(new DismembermentTile
        {
            HasCategoryName = tile.TryGetValue("category_name", out var name),
            CategoryName = name,
            Fields = tile
        });
    }

    public DismembermentCategory FromTile(DismembermentTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var fields = tile.Fields;
        var categoryName = tile.HasCategoryName
            ? AccidentalDeathCategory.PythonString(tile.CategoryName)
            : "";
        var coverType = fields is not null
            && fields.TryGetValue("cover_type", out var cover)
            && AccidentalDeathCategory.IsTruthy(cover)
                ? AccidentalDeathCategory.PythonString(cover)
                : "Multiple";

        return new DismembermentCategory
        {
            CategoryName = categoryName,
            CoverType = coverType,
            BenefitMultiple = fields is not null
                && fields.TryGetValue("benefit_multiple", out var multiple)
                ? AccidentalDeathCategory.ToDecimal(multiple)
                : null,
            MaximumCover = fields is not null
                && fields.TryGetValue("maximum_cover", out var maximum)
                ? AccidentalDeathCategory.ToDecimal(maximum)
                : null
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
        var multipleMaximum = ToDecimal(
            _masterData.BenefitMultipleMax(Code));
        issues.AddRange(ProductRules.CheckBenefitMultiple(
            Code,
            ruleCategory,
            index,
            coverTypeAttribute: "cover_type",
            maximum: multipleMaximum));

        var coverCap = _masterData.MaxCoverCap(Code);
        issues.AddRange(ProductRules.CheckAmount(
            Code,
            ruleCategory,
            index,
            "maximum_cover",
            "Maximum cover",
            maximum: coverCap is null ? null : ToDecimal(coverCap.Cap),
            soft: coverCap?.Soft ?? false));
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

    private static decimal? ToDecimal(double? value) =>
        value is null ? null : checked((decimal)value.Value);

    private static ProductFieldValue? ToProductFieldValue(
        FieldDefaultValue? value)
    {
        if (value is null)
        {
            return null;
        }

        return value.Value.Kind switch
        {
            FieldDefaultValueKind.Integer =>
                ProductFieldValue.FromInteger(
                    checked((long)value.Value.IntegerValue!.Value)),
            FieldDefaultValueKind.Number =>
                ProductFieldValue.FromNumber(
                    checked((decimal)value.Value.NumberValue!.Value)),
            FieldDefaultValueKind.Boolean =>
                ProductFieldValue.FromBoolean(value.Value.BooleanValue!.Value),
            FieldDefaultValueKind.Text =>
                ProductFieldValue.FromText(value.Value.TextValue),
            _ => throw new InvalidOperationException(
                "Unknown field-default value kind.")
        };
    }
}
