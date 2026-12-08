#nullable enable

using System.Globalization;
using System.Numerics;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class Fc : Product
{
    private static readonly string[] FieldKeys =
    [
        "pensioner_category",
        "deferred_retirals",
        "deferred_retirement_age",
        "nra",
        "maximum_no_of_spouses",
        "include_cover_to_continue",
        "paid_up_benefits",
        "death_paid_up_benefits",
        "lsdb_paid_up_benefits",
        "death_and_lsdb_paid_up_benefits",
        "family_unit",
        "primary_insured_person",
        "insured_spouse",
        "child_14_plus",
        "child_6_13",
        "child_2_5",
        "child_under_2",
        "child_stillborn",
        "parents_cover"
    ];

    private static readonly string[] AmountFieldKeys =
    [
        "primary_insured_person",
        "insured_spouse",
        "child_14_plus",
        "child_6_13",
        "child_2_5",
        "child_under_2",
        "child_stillborn",
        "parents_cover"
    ];

    private readonly CategoryMasterData _masterData;
    private readonly FieldDefaults _fieldDefaults;
    private readonly IReadOnlyDictionary<string, CategoryFieldReference> _fieldReferences;
    private readonly IReadOnlyList<string> _deferredNraChoices;
    private readonly IReadOnlyList<string> _nraChoices;
    private readonly IReadOnlyList<string> _spouseChoices;
    private readonly IReadOnlyList<string> _familyUnitChoices;
    private readonly IReadOnlyList<FieldSpec> _fields;

    public Fc(CategoryMasterData masterData, FieldDefaults fieldDefaults)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        ArgumentNullException.ThrowIfNull(fieldDefaults);

        _masterData = masterData;
        _fieldDefaults = fieldDefaults;
        _fieldReferences = _masterData.FieldsFor(Code)
            .ToDictionary(field => field.FieldKey, StringComparer.Ordinal);
        _deferredNraChoices = _masterData.Options("DEFERRED_NRA_CHOICES");
        _nraChoices = _masterData.NraChoices();
        _spouseChoices = _masterData.Options("FC_MAX_SPOUSES");
        _familyUnitChoices = _masterData.Options("FAMILY_UNITS");
        _fields = BuildFields();
    }

    public override string Code => "FC";

    public override string Name => "Family Cover";

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() => new FcCategory();

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var hasCategoryName = tile.TryGetValue("category_name", out var categoryName);
        return FromTile(new FcTile
        {
            HasCategoryName = hasCategoryName,
            CategoryName = categoryName,
            Fields = tile
        });
    }

    public FcCategory FromTile(FcTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var fields = tile.Fields;
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        return new FcCategory
        {
            CategoryName = tile.HasCategoryName
                ? AccidentalDeathCategory.PythonString(tile.CategoryName)
                : "",
            PensionerCategory = EducationCategory.ToBoolean(Get("pensioner_category")),
            DeferredRetirals = EducationCategory.ToBoolean(Get("deferred_retirals")),
            DeferredRetirementAge = EducationCategory.ToInteger(
                Get("deferred_retirement_age")),
            Nra = EducationCategory.ToDecimal(Get("nra")),
            MaximumNoOfSpouses = EducationCategory.ToInteger(
                Get("maximum_no_of_spouses")),
            IncludeCoverToContinue = EducationCategory.ToBoolean(
                Get("include_cover_to_continue")),
            PaidUpBenefits = EducationCategory.ToBoolean(Get("paid_up_benefits")),
            DeathPaidUpBenefits = EducationCategory.ToBoolean(
                Get("death_paid_up_benefits")),
            LsdbPaidUpBenefits = EducationCategory.ToBoolean(
                Get("lsdb_paid_up_benefits")),
            DeathAndLsdbPaidUpBenefits = EducationCategory.ToBoolean(
                Get("death_and_lsdb_paid_up_benefits")),
            FamilyUnit = AccidentalDeathCategory.IsTruthy(Get("family_unit"))
                ? AccidentalDeathCategory.PythonString(Get("family_unit"))
                : "",
            PrimaryInsuredPerson = ToDecimal(Get("primary_insured_person")),
            InsuredSpouse = ToDecimal(Get("insured_spouse")),
            Child14Plus = ToDecimal(Get("child_14_plus")),
            Child6To13 = ToDecimal(Get("child_6_13")),
            Child2To5 = ToDecimal(Get("child_2_5")),
            ChildUnder2 = ToDecimal(Get("child_under_2")),
            ChildStillborn = ToDecimal(Get("child_stillborn")),
            ParentsCover = ToDecimal(Get("parents_cover"))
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

        var issues = new List<Issue>();
        issues.AddRange(ProductRules.CheckNra(
            Code,
            ruleCategory,
            index,
            _masterData));
        issues.AddRange(ProductRules.CheckDeferred(Code, ruleCategory, index));

        foreach (var key in AmountFieldKeys[..^1].Where(key => Fields.Single(spec => spec.Key == key).IsEnabled(category)))
        {
            var field = GetFieldReference(key);
            issues.AddRange(ProductRules.CheckAmount(
                Code,
                ruleCategory,
                index,
                key,
                key == "child_6_13" ? "Child 6-13" : field.Label,
                minimum: GetLimit(field, isMinimum: true),
                maximum: GetLimit(field, isMinimum: false)));
        }

        var parentsCover = GetFieldReference("parents_cover");
        issues.AddRange(ProductRules.CheckAmount(
            Code,
            ruleCategory,
            index,
            "parents_cover",
            parentsCover.Label,
            minimum: GetLimit(parentsCover, isMinimum: true),
            maximum: GetLimit(parentsCover, isMinimum: false),
            floorInclusive: true));

        issues.AddRange(ProductRules.CheckNumChoice(
            Code,
            ruleCategory,
            index,
            "maximum_no_of_spouses",
            GetFieldReference("maximum_no_of_spouses").Label,
            _spouseChoices,
            requiredWhenActive: false));

        var familyUnit = ((FcCategory)category).FamilyUnit.Trim();
        if (familyUnit.Length > 0
            && !_familyUnitChoices.Contains(familyUnit, StringComparer.Ordinal))
        {
            issues.Add(new Issue(
                Code,
                "family_unit",
                index,
                $"Family unit must be one of: {string.Join(", ", _familyUnitChoices)}."));
        }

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
                case "deferred_retirement_age":
                    fields.Add(CreateField(
                        field,
                        choices: _deferredNraChoices,
                        enabledWhen: category =>
                            category is FcCategory fc && fc.DeferredRetirals,
                        useFieldDefault: true));
                    break;
                case "nra":
                    fields.Add(CreateField(
                        field,
                        choices: _nraChoices,
                        editable: true,
                        defaultValue: ProductFieldValue.FromNumber(65m)));
                    break;
                case "maximum_no_of_spouses":
                    fields.Add(CreateField(
                        field,
                        choices: _spouseChoices,
                        useFieldDefault: true));
                    break;
                case "family_unit":
                    fields.Add(CreateField(
                        field,
                        choices: _familyUnitChoices,
                        useFieldDefault: true));
                    break;
                case "insured_spouse":
                    fields.Add(CreateField(
                        field,
                        enabledWhen: category => IsFamilyUnitMember(category, "Spouse"),
                        useFieldDefault: true));
                    break;
                case "child_14_plus":
                case "child_6_13":
                case "child_2_5":
                case "child_under_2":
                case "child_stillborn":
                    fields.Add(CreateField(
                        field,
                        enabledWhen: category => IsFamilyUnitMember(category, "Child"),
                        useFieldDefault: true));
                    break;
                case "primary_insured_person":
                case "parents_cover":
                    fields.Add(CreateField(field, useFieldDefault: true));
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
        bool useFieldDefault = false,
        ProductFieldValue? defaultValue = null)
    {
        var referenceDefault = useFieldDefault
            ? _fieldDefaults.Default(Code, field.FieldKey)
            : null;
        var hasDefault = defaultValue is not null || referenceDefault is not null;
        return new FieldSpec(
            field.FieldKey,
            field.Label,
            field.Section,
            field.Kind,
            choices,
            field.NumType,
            enabledWhen: enabledWhen,
            editable: editable,
            hasDefault: hasDefault,
            defaultValue: defaultValue ?? ToProductFieldValue(referenceDefault));
    }

    private bool IsFamilyUnitMember(
        IProductCategoryData? category,
        string member)
    {
        if (category is not FcCategory fc
            || !_familyUnitChoices.Contains(fc.FamilyUnit, StringComparer.Ordinal))
        {
            return false;
        }

        return fc.FamilyUnit.Contains(member, StringComparison.Ordinal);
    }

    private CategoryFieldReference GetFieldReference(string key) =>
        _fieldReferences.TryGetValue(key, out var field)
            ? field
            : throw new InvalidOperationException(
                $"Category master data is missing FC field '{key}'.");

    private static decimal GetLimit(CategoryFieldReference field, bool isMinimum)
    {
        var name = isMinimum ? "minimum" : "maximum";
        var value = isMinimum ? field.Min : field.Max;
        if (value is null
            || !decimal.TryParse(
                value.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsed))
        {
            throw new InvalidOperationException(
                $"Category master data is missing a valid {name} for FC field '{field.FieldKey}'.");
        }

        return parsed;
    }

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

    private static decimal? ToDecimal(ProductFieldValue? value) =>
        AccidentalDeathCategory.ToDecimal(value);
}
