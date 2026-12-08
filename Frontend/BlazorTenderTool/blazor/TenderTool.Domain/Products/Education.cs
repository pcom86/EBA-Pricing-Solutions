#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class Education : Product
{
    private static readonly IReadOnlySet<string> EacVariant =
        new HashSet<string>([EducationVariants.Eac], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> GuardianVariant =
        new HashSet<string>([EducationVariants.Guardian], StringComparer.Ordinal);
    private readonly CategoryMasterData _masterData;
    private readonly FieldDefaults _fieldDefaults;
    private readonly IReadOnlyList<FieldSpec> _fields;

    public Education(CategoryMasterData masterData, FieldDefaults fieldDefaults)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        ArgumentNullException.ThrowIfNull(fieldDefaults);
        _masterData = masterData;
        _fieldDefaults = fieldDefaults;
        _fields = BuildFields();
    }

    public override string Code => "Education";

    public override string Name => "Education";

    public override IReadOnlyList<Variant> Variants { get; } =
    [
        new(EducationVariants.Eac, "Educate a Child", "Multiple"),
        new(EducationVariants.Guardian, "Education Guardian", "Guardian")
    ];

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() => new EducationCategory();

    public new IProductCategoryData NewFor(string? variantKey = null)
    {
        var selectedVariant = variantKey ?? DefaultVariant();
        var category = (EducationCategory)New();
        category.Variant = selectedVariant ?? EducationVariants.Eac;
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
        IReadOnlyDictionary<string, ProductFieldValue?> tile) =>
        FromTile(new EducationTile
        {
            CategoryName = tile.TryGetValue("category_name", out var name) ? name : null,
            Selection = new ProductVariantTile { Fields = tile }
        });

    public EducationCategory FromTile(EducationTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var variantTile = tile.Selection;
        var variant = ProductRules.VariantFrom(
            variantTile,
            EducationVariants.Eac);
        var fields = variantTile.Fields;
        var coverType = fields.TryGetValue("cover_type", out var cover)
            && AccidentalDeathCategory.IsTruthy(cover)
                ? AccidentalDeathCategory.PythonString(cover)
                : variant == EducationVariants.Guardian ? "Guardian" : "Multiple";

        return new EducationCategory
        {
            CategoryName = tile.CategoryName is { } categoryName
                ? AccidentalDeathCategory.PythonString(categoryName)
                : "",
            Variant = variant,
            CoverType = coverType,
            BenefitMultiple = fields.TryGetValue("benefit_multiple", out var multiple)
                ? AccidentalDeathCategory.ToDecimal(multiple)
                : null,
            MaximumCover = fields.TryGetValue("maximum_cover", out var maximum)
                ? AccidentalDeathCategory.ToDecimal(maximum)
                : null,
            Nra = fields.TryGetValue("nra", out var nra)
                ? EducationCategory.ToDecimal(nra)
                : null,
            DeferredRetirals = fields.TryGetValue("deferred_retirals", out var deferred)
                && EducationCategory.ToBoolean(deferred),
            DeferredRetirementAge =
                fields.TryGetValue("deferred_retirement_age", out var deferredAge)
                    ? EducationCategory.ToInteger(deferredAge)
                    : null,
            IncludeCoverToContinue =
                fields.TryGetValue("include_cover_to_continue", out var coverToContinue)
                && EducationCategory.ToBoolean(coverToContinue)
        };
    }

    public override List<ValidationIssue> ValidateFields(
        IProductCategoryData? category,
        int index)
    {
        if (category is not EducationCategory education
            || category is not IProductRuleCategory ruleCategory)
        {
            return [];
        }

        var issues = new List<Issue>();
        if (education.Variant != EducationVariants.Guardian)
        {
            issues.AddRange(ProductRules.CheckNumChoice(
                Code,
                ruleCategory,
                index,
                "benefit_multiple",
                "Benefit multiple",
                _masterData.Options("EDU_BENEFIT_MULTIPLES"),
                coverTypeAttribute: "cover_type"));
            var coverCap = _masterData.MaxCoverCap(Code);
            issues.AddRange(ProductRules.CheckAmount(
                Code,
                ruleCategory,
                index,
                "maximum_cover",
                "Maximum cover",
                maximum: coverCap is null ? null : ToDecimal(coverCap.Cap),
                soft: coverCap?.Soft ?? false));
        }

        issues.AddRange(ProductRules.CheckNra(
            Code,
            ruleCategory,
            index,
            _masterData));
        issues.AddRange(ProductRules.CheckDeferred(
            Code,
            ruleCategory,
            index));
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
        var eacCoverDefault = ProductFieldValue.FromText("Multiple");
        var guardianCoverDefault = ProductFieldValue.FromText("Guardian");
        var benefitMultipleDefault = ToProductFieldValue(
            _fieldDefaults.Default(Code, "benefit_multiple", EducationVariants.Eac));
        var maximumCoverDefault = ToProductFieldValue(
            _fieldDefaults.Default(Code, "maximum_cover", EducationVariants.Eac));
        var nraDefault = ToProductFieldValue(
            _fieldDefaults.Default(Code, "nra", EducationVariants.Eac));
        var deferredAgeDefault = ToProductFieldValue(
            _fieldDefaults.Default(Code, "deferred_retirement_age", EducationVariants.Eac));

        return
        [
            new(
                "cover_type",
                "Cover type",
                "Benefit structure",
                "text",
                choices: _masterData.Options("COVER_TYPES_EAC"),
                variants: EacVariant,
                hasDefault: true,
                defaultValue: eacCoverDefault),
            new(
                "cover_type",
                "Cover type",
                "Benefit structure",
                "text",
                choices: _masterData.Options("COVER_TYPES_GUARDIAN"),
                variants: GuardianVariant,
                hasDefault: true,
                defaultValue: guardianCoverDefault),
            new(
                "benefit_multiple",
                "Benefit multiple",
                "Benefit structure",
                "num",
                choices: _masterData.Options("EDU_BENEFIT_MULTIPLES"),
                numType: "float",
                variants: EacVariant,
                enabledWhen: category =>
                    category is IProductRuleCategory ruleCategory
                    && ProductRules.CoverTypeUsesMultiple(ruleCategory, "cover_type"),
                hasDefault: benefitMultipleDefault is not null,
                defaultValue: benefitMultipleDefault),
            new(
                "maximum_cover",
                "Maximum cover",
                "Cover amounts",
                "num",
                numType: "float",
                variants: EacVariant,
                hasDefault: maximumCoverDefault is not null,
                defaultValue: maximumCoverDefault),
            new(
                "nra",
                "NRA",
                "NRA",
                "num",
                choices: _masterData.NraChoices(),
                numType: "float",
                editable: true,
                hasDefault: nraDefault is not null,
                defaultValue: nraDefault),
            new(
                "deferred_retirals",
                "Deferred retirals",
                "NRA",
                "bool"),
            new(
                "deferred_retirement_age",
                "Deferred retirement age",
                "NRA",
                "num",
                choices: _masterData.Options("DEFERRED_NRA_CHOICES"),
                numType: "int",
                enabledWhen: category =>
                    category is EducationCategory education
                    && education.DeferredRetirals,
                hasDefault: deferredAgeDefault is not null,
                defaultValue: deferredAgeDefault),
            new(
                "include_cover_to_continue",
                "Include cover to continue",
                "Additional selections",
                "bool")
        ];
    }

    private static ProductFieldValue? ToProductFieldValue(FieldDefaultValue? value)
    {
        if (value is null)
        {
            return null;
        }

        var fieldDefault = value.Value;
        return fieldDefault.Kind switch
        {
            FieldDefaultValueKind.Integer =>
                ProductFieldValue.FromInteger(
                    checked((long)fieldDefault.IntegerValue!.Value)),
            FieldDefaultValueKind.Number =>
                ProductFieldValue.FromNumber(
                    checked((decimal)fieldDefault.NumberValue!.Value)),
            FieldDefaultValueKind.Boolean =>
                ProductFieldValue.FromBoolean(fieldDefault.BooleanValue == true),
            FieldDefaultValueKind.Text =>
                ProductFieldValue.FromText(fieldDefault.TextValue),
            _ => throw new InvalidOperationException("Unsupported field default kind.")
        };
    }

    private static decimal? ToDecimal(double? value) =>
        value is null ? null : checked((decimal)value.Value);
}
