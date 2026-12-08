#nullable enable

using System.Numerics;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class Gip : Product
{
    private static readonly string[] FieldKeys =
    [
        "cover_type",
        "nra",
        "tax_options",
        "escalation_type",
        "escalation_pct",
        "waiting_period",
        "backdating",
        "include_conversion_option",
        "pre_ex_before",
        "pre_ex_after"
    ];

    private static readonly HashSet<string> PricingRequiredKeys =
        new(StringComparer.Ordinal)
        {
            "tax_options",
            "escalation_pct",
            "waiting_period",
            "backdating"
        };

    private readonly CategoryMasterData _masterData;
    private readonly FieldDefaults _fieldDefaults;
    private readonly IReadOnlyDictionary<string, CategoryFieldReference> _fieldReferences;
    private readonly IReadOnlyList<string> _coverTypeChoices;
    private readonly IReadOnlyList<string> _taxOptions;
    private readonly IReadOnlyList<string> _escalationTypes;
    private readonly IReadOnlyList<string> _escalationPercentages;
    private readonly IReadOnlyList<string> _waitingPeriods;
    private readonly IReadOnlyList<string> _backdatingOptions;
    private readonly IReadOnlyList<string> _preExistingOptions;
    private readonly IReadOnlyList<FieldSpec> _fields;
    private readonly string _coverTypeDefault;

    public Gip(CategoryMasterData masterData, FieldDefaults fieldDefaults)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        ArgumentNullException.ThrowIfNull(fieldDefaults);

        _masterData = masterData;
        _fieldDefaults = fieldDefaults;
        _fieldReferences = _masterData.FieldsFor(Code)
            .ToDictionary(field => field.FieldKey, StringComparer.Ordinal);
        _coverTypeChoices = _masterData.Options("COVER_TYPES_GIPTIP");
        _taxOptions = _masterData.Options("TAX_OPTIONS");
        _escalationTypes = _masterData.Options("ESCALATION_TYPES_GIPTIP");
        _escalationPercentages = _masterData.Options("ESCALATION_PCTS");
        _waitingPeriods = _masterData.Options("WAITING_PERIODS_GIPTIP");
        _backdatingOptions = _masterData.Options("BACKDATING");
        _preExistingOptions = _masterData.Options("PRE_EX");
        _coverTypeDefault = GetCoverTypeDefault();
        _fields = BuildFields();
    }

    public override string Code => "GIP";

    public override string Name => "Group Income Protection";

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() =>
        new GipCategory(_coverTypeDefault);

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var hasCategoryName = tile.TryGetValue("category_name", out var categoryName);
        return FromTile(new GipTile
        {
            HasCategoryName = hasCategoryName,
            CategoryName = categoryName,
            Fields = tile
        });
    }

    public GipCategory FromTile(GipTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var fields = tile.Fields;
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        var coverType = Get("cover_type");
        return new GipCategory(_coverTypeDefault)
        {
            CategoryName = tile.HasCategoryName
                ? AccidentalDeathCategory.PythonString(tile.CategoryName)
                : "",
            CoverType = AccidentalDeathCategory.IsTruthy(coverType)
                ? AccidentalDeathCategory.PythonString(coverType)
                : _coverTypeDefault,
            Nra = EducationCategory.ToDecimal(Get("nra")),
            TaxOptions = ToText(Get("tax_options")),
            EscalationType = ToText(Get("escalation_type")),
            EscalationPct = ToText(Get("escalation_pct")),
            WaitingPeriod = ToText(Get("waiting_period")),
            Backdating = ToText(Get("backdating")),
            IncludeConversionOption = EducationCategory.ToBoolean(
                Get("include_conversion_option")),
            PreExBefore = ToText(Get("pre_ex_before")),
            PreExAfter = ToText(Get("pre_ex_after"))
        };
    }

    public override List<ValidationIssue> ValidateFields(
        IProductCategoryData? category,
        int index)
    {
        if (category is not GipCategory
            || category is not IProductRuleCategory ruleCategory)
        {
            return [];
        }

        var issues = new List<Issue>();
        issues.AddRange(ProductRules.CheckNra(
            Code,
            ruleCategory,
            index,
            _masterData,
            gipTip: true));

        var requiredFields = _fields
            .Where(field => PricingRequiredKeys.Contains(field.Key))
            .ToList();
        issues.AddRange(ProductRules.CheckChoiceFields(
            Code,
            requiredFields,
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
        var fields = new List<FieldSpec>(FieldKeys.Length);
        foreach (var key in FieldKeys)
        {
            var field = GetFieldReference(key);
            switch (key)
            {
                case "cover_type":
                    fields.Add(CreateField(field, _coverTypeChoices));
                    break;
                case "nra":
                    fields.Add(CreateField(
                        field,
                        _masterData.NraChoices(giptip: true),
                        editable: true,
                        useFieldDefault: true));
                    break;
                case "tax_options":
                    fields.Add(CreateField(field, _taxOptions, useFieldDefault: true));
                    break;
                case "escalation_type":
                    fields.Add(CreateField(
                        field,
                        _escalationTypes,
                        useFieldDefault: true));
                    break;
                case "escalation_pct":
                    fields.Add(CreateField(
                        field,
                        _escalationPercentages,
                        useFieldDefault: true));
                    break;
                case "waiting_period":
                    fields.Add(CreateField(
                        field,
                        _waitingPeriods,
                        useFieldDefault: true));
                    break;
                case "backdating":
                    fields.Add(CreateField(
                        field,
                        _backdatingOptions,
                        useFieldDefault: true));
                    break;
                case "pre_ex_before":
                case "pre_ex_after":
                    fields.Add(CreateField(
                        field,
                        _preExistingOptions,
                        useFieldDefault: true));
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
        bool editable = false,
        bool useFieldDefault = false)
    {
        var defaultValue = useFieldDefault
            ? ToProductFieldValue(_fieldDefaults.Default(Code, field.FieldKey))
            : null;
        return new FieldSpec(
            field.FieldKey,
            field.Label,
            field.Section,
            field.Kind,
            choices,
            field.NumType,
            editable: editable,
            hasDefault: defaultValue is not null,
            defaultValue: defaultValue);
    }

    private string GetCoverTypeDefault()
    {
        var defaultValue = GetFieldReference("cover_type").Default;
        if (defaultValue is null
            || !_coverTypeChoices.Contains(defaultValue, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                "Category master data must provide a valid GIP cover-type default.");
        }

        return defaultValue;
    }

    private CategoryFieldReference GetFieldReference(string key) =>
        _fieldReferences.TryGetValue(key, out var field)
            ? field
            : throw new InvalidOperationException(
                $"Category master data is missing GIP field '{key}'.");

    private static string ToText(ProductFieldValue? value) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : "";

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
