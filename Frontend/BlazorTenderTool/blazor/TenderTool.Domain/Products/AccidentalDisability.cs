#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class AccidentalDisability : Product
{
    private readonly CategoryMasterData _masterData;
    private readonly IReadOnlyList<FieldSpec> _fields;

    public AccidentalDisability(CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        _masterData = masterData;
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
                hasDefault: true,
                defaultValue: ProductFieldValue.FromNumber(2m)),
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

    public override string Code => "Accidental Disability";

    public override string Name => "Accidental Disability";

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() => new AccidentalDisabilityCategory();

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        return FromTile(new AccidentalDisabilityTile
        {
            CategoryName = tile.TryGetValue("category_name", out var name)
                ? name
                : null,
            Fields = tile
        });
    }

    public AccidentalDisabilityCategory FromTile(AccidentalDisabilityTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var fields = tile.Fields;
        var categoryName = tile.CategoryName is { } name
            ? AccidentalDeathCategory.PythonString(name)
            : "";
        var coverType = fields is not null
            && fields.TryGetValue("cover_type", out var cover)
            && AccidentalDeathCategory.IsTruthy(cover)
                ? AccidentalDeathCategory.PythonString(cover)
                : "Multiple";

        return new AccidentalDisabilityCategory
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
}
