#nullable enable

using System.Numerics;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class Lsdb : Product
{
    private static readonly IReadOnlySet<string> AcceleratorField =
        new HashSet<string>([LsdbVariants.Accelerator], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> StandaloneField =
        new HashSet<string>([LsdbVariants.Standalone], StringComparer.Ordinal);

    private readonly CategoryMasterData _masterData;
    private readonly FieldDefaults _fieldDefaults;
    private readonly IReadOnlyList<CategoryFieldReference> _fieldReferences;
    private readonly IReadOnlyList<string> _coverTypeChoices;
    private readonly IReadOnlyList<string> _orbChoices;
    private readonly IReadOnlyList<string> _deferredNraChoices;
    private readonly IReadOnlyList<string> _disabilityDefinitions;
    private readonly IReadOnlyList<string> _waitingPeriodChoices;
    private readonly IReadOnlyList<string> _reductionPeriodChoices;
    private readonly IReadOnlyList<string> _installmentPeriodChoices;
    private readonly IReadOnlyList<FieldSpec> _fields;
    private readonly string _coverTypeDefault;
    private readonly string _orbDefault;
    private readonly string _disabilityDefault;
    private readonly decimal? _benefitMultipleMaximum;
    private readonly MaxCoverCap? _maximumCoverCap;

    public Lsdb(CategoryMasterData masterData, FieldDefaults fieldDefaults)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        ArgumentNullException.ThrowIfNull(fieldDefaults);

        _masterData = masterData;
        _fieldDefaults = fieldDefaults;
        _fieldReferences = _masterData.FieldsFor(Code);
        _coverTypeChoices = _masterData.Options("COVER_TYPES_STD");
        _orbChoices = _masterData.Options("INCLUDE_ORB");
        _deferredNraChoices = _masterData.Options("DEFERRED_NRA_CHOICES");
        _disabilityDefinitions = _masterData.Options("DISABILITY_DEFS");
        _waitingPeriodChoices = _masterData.Options("WAITING_PERIODS_LSDB");
        _reductionPeriodChoices = _masterData.Options("REDUCTION_PERIODS");
        _installmentPeriodChoices = _masterData.Options("LSDB_INSTALLMENT_PERIODS");
        _coverTypeDefault = GetTextDefault("cover_type", _coverTypeChoices);
        _orbDefault = GetTextDefault("include_orb", _orbChoices);
        _disabilityDefault = GetTextDefault(
            "definition_of_disability",
            _disabilityDefinitions);
        _benefitMultipleMaximum = ToDecimal(
            _masterData.BenefitMultipleMax(Code));
        _maximumCoverCap = _masterData.MaxCoverCap(Code);
        _fields = BuildFields();
    }

    public override string Code => "LSDB";

    public override string Name => "LSDB";

    public override IReadOnlyList<Variant> Variants { get; } =
    [
        new(LsdbVariants.Standalone, "Standalone"),
        new(LsdbVariants.Accelerator, "Accelerator")
    ];

    public override IReadOnlyList<FieldSpec> Fields => _fields;

    public override IProductCategoryData New() =>
        new LsdbCategory(
            LsdbVariants.Standalone,
            _coverTypeDefault,
            _orbDefault,
            _disabilityDefault);

    public new IProductCategoryData NewFor(string? variantKey = null)
    {
        var selectedVariant = variantKey ?? DefaultVariant();
        var category = (LsdbCategory)New();
        category.Variant = selectedVariant ?? LsdbVariants.Standalone;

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

        return FromTile(new LsdbTile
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

    public LsdbCategory FromTile(LsdbTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var selection = tile.Selection;
        var fields = selection.Fields;
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        var coverType = Get("cover_type");
        var includeOrb = Get("include_orb");
        var disabilityDefinition = Get("definition_of_disability");
        var installmentPeriod = Get("lsdb_installment_period");

        return new LsdbCategory(
            ProductRules.VariantFrom(selection, LsdbVariants.Standalone),
            _coverTypeDefault,
            _orbDefault,
            _disabilityDefault)
        {
            CategoryName = tile.HasCategoryName
                ? AccidentalDeathCategory.PythonString(tile.CategoryName)
                : "",
            CoverType = AccidentalDeathCategory.IsTruthy(coverType)
                ? AccidentalDeathCategory.PythonString(coverType)
                : _coverTypeDefault,
            BenefitMultiple = ToDecimal(Get("benefit_multiple")),
            MaximumCoverAmount = ToDecimal(Get("maximum_cover_amount")),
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
            DefinitionOfDisability =
                AccidentalDeathCategory.IsTruthy(disabilityDefinition)
                    ? AccidentalDeathCategory.PythonString(disabilityDefinition)
                    : _disabilityDefault,
            WaitingPeriod = EducationCategory.ToInteger(Get("waiting_period")),
            ReductionPeriod = ToText(Get("reduction_period")),
            IncludeInstallments = EducationCategory.ToBoolean(
                Get("include_installments")),
            LsdbInstallmentPeriod = ProductFieldValue.FromText(
                ToText(installmentPeriod)),
            AllowBackdating = EducationCategory.ToBoolean(
                Get("allow_backdating"))
        };
    }

    public override List<ValidationIssue> ValidateFields(
        IProductCategoryData? category,
        int index)
    {
        if (category is not LsdbCategory lsdb
            || category is not IProductRuleCategory ruleCategory)
        {
            return [];
        }

        var issues = ProductRules.CheckChoiceFields(
            Code,
            FieldsFor(lsdb.Variant),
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
            "maximum_cover_amount",
            GetFieldReference("maximum_cover_amount").Label,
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
        var fields = new List<FieldSpec>
        {
            CreateField(
                "cover_type",
                choices: _coverTypeChoices),
            CreateField(
                "benefit_multiple",
                variants: AcceleratorField,
                enabledWhen: MultipleCoverEnabled,
                defaultValue: GetRequiredDefault(
                    "benefit_multiple",
                    LsdbVariants.Accelerator,
                    ProductFieldValueKind.Number)),
            CreateField(
                "benefit_multiple",
                variants: StandaloneField,
                enabledWhen: MultipleCoverEnabled,
                defaultValue: GetRequiredDefault(
                    "benefit_multiple",
                    LsdbVariants.Standalone,
                    ProductFieldValueKind.Number)),
            CreateField(
                "maximum_cover_amount",
                variants: AcceleratorField,
                defaultValue: GetRequiredDefault(
                    "maximum_cover_amount",
                    LsdbVariants.Accelerator,
                    ProductFieldValueKind.Number)),
            CreateField(
                "maximum_cover_amount",
                variants: StandaloneField,
                defaultValue: GetRequiredDefault(
                    "maximum_cover_amount",
                    LsdbVariants.Standalone,
                    ProductFieldValueKind.Number)),
            CreateField("cover_net_of_tax"),
            CreateField("include_orb", choices: _orbChoices),
            CreateField(
                "nra",
                choices: _masterData.NraChoices(),
                editable: true,
                defaultValue: GetRequiredDefault(
                    "nra",
                    variant: null,
                    ProductFieldValueKind.Number)),
            CreateField("deferred_retirals"),
            CreateField(
                "deferred_retirement_age",
                choices: _deferredNraChoices,
                enabledWhen: DeferredAgeEnabled,
                variants: AcceleratorField,
                defaultValue: GetRequiredDefault(
                    "deferred_retirement_age",
                    LsdbVariants.Accelerator,
                    ProductFieldValueKind.Integer)),
            CreateField(
                "deferred_retirement_age",
                choices: _deferredNraChoices,
                enabledWhen: DeferredAgeEnabled,
                variants: StandaloneField,
                defaultValue: GetRequiredDefault(
                    "deferred_retirement_age",
                    LsdbVariants.Standalone,
                    ProductFieldValueKind.Integer)),
            CreateField("include_conversion_option"),
            CreateField(
                "definition_of_disability",
                choices: _disabilityDefinitions),
            CreateField(
                "waiting_period",
                choices: _waitingPeriodChoices,
                defaultValue: GetRequiredDefault(
                    "waiting_period",
                    variant: null,
                    ProductFieldValueKind.Integer)),
            CreateField(
                "reduction_period",
                choices: _reductionPeriodChoices,
                defaultValue: GetRequiredDefault(
                    "reduction_period",
                    variant: null,
                    ProductFieldValueKind.Text)),
            CreateField("include_installments"),
            CreateField(
                "lsdb_installment_period",
                choices: _installmentPeriodChoices,
                enabledWhen: InstallmentPeriodEnabled,
                defaultValue: GetRequiredDefault(
                    "lsdb_installment_period",
                    variant: null,
                    ProductFieldValueKind.Integer)),
            CreateField("allow_backdating")
        };

        return fields;
    }

    private FieldSpec CreateField(
        string key,
        IReadOnlyList<string>? choices = null,
        Func<IProductCategoryData?, bool>? enabledWhen = null,
        IReadOnlySet<string>? variants = null,
        bool editable = false,
        ProductFieldValue? defaultValue = null)
    {
        var field = GetFieldReference(key, variants?.SingleOrDefault());
        return new FieldSpec(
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
    }

    private ProductFieldValue GetRequiredDefault(
        string key,
        string? variant,
        ProductFieldValueKind expectedKind)
    {
        var fieldDefault = _fieldDefaults.Default(Code, key, variant);
        if (fieldDefault is { } value)
        {
            return ConvertFieldDefault(value, expectedKind, key);
        }

        var rawValue = GetFieldReference(key, variant).Default;
        if (rawValue is null)
        {
            throw new InvalidOperationException(
                $"Reference data is missing LSDB default for field '{key}'"
                + (variant is null ? "." : $" ({variant})."));
        }

        return ParseReferenceDefault(rawValue, expectedKind, key);
    }

    private CategoryFieldReference GetFieldReference(
        string key,
        string? variant = null)
    {
        var candidates = variant is null
            ? _fieldReferences
            : _masterData.FieldsFor(Code, variant);
        var exact = variant is null
            ? null
            : candidates.FirstOrDefault(field =>
                field.FieldKey == key && field.Variant == variant);
        var shared = candidates.FirstOrDefault(field =>
            field.FieldKey == key && string.IsNullOrEmpty(field.Variant));
        var match = exact ?? shared ?? candidates.FirstOrDefault(
            field => field.FieldKey == key);

        return match
            ?? throw new InvalidOperationException(
                $"Category master data is missing LSDB field '{key}'.");
    }

    private string GetTextDefault(
        string key,
        IReadOnlyList<string> choices)
    {
        var value = GetFieldReference(key).Default;
        if (value is null || !choices.Contains(value, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Category master data must provide a valid LSDB default for field '{key}'.");
        }

        return value;
    }

    private static ProductFieldValue ConvertFieldDefault(
        FieldDefaultValue value,
        ProductFieldValueKind expectedKind,
        string key)
    {
        return expectedKind switch
        {
            ProductFieldValueKind.Number => value.Kind switch
            {
                FieldDefaultValueKind.Integer =>
                    ProductFieldValue.FromNumber(
                        checked((decimal)value.IntegerValue!.Value)),
                FieldDefaultValueKind.Number =>
                    ProductFieldValue.FromNumber(
                        checked((decimal)value.NumberValue!.Value)),
                _ => throw InvalidFieldDefault(key)
            },
            ProductFieldValueKind.Integer => value.Kind switch
            {
                FieldDefaultValueKind.Integer =>
                    ProductFieldValue.FromInteger(
                        checked((long)value.IntegerValue!.Value)),
                FieldDefaultValueKind.Number =>
                    ProductFieldValue.FromInteger(
                        checked((long)Math.Round(
                            value.NumberValue!.Value,
                            MidpointRounding.ToEven))),
                _ => throw InvalidFieldDefault(key)
            },
            ProductFieldValueKind.Boolean when value.Kind == FieldDefaultValueKind.Boolean =>
                ProductFieldValue.FromBoolean(value.BooleanValue!.Value),
            ProductFieldValueKind.Text when value.Kind == FieldDefaultValueKind.Text =>
                ProductFieldValue.FromText(value.TextValue),
            _ => throw InvalidFieldDefault(key)
        };
    }

    private static ProductFieldValue ParseReferenceDefault(
        string value,
        ProductFieldValueKind expectedKind,
        string key)
    {
        if (expectedKind == ProductFieldValueKind.Text)
        {
            return ProductFieldValue.FromText(value);
        }

        if (expectedKind == ProductFieldValueKind.Boolean)
        {
            return ProductFieldValue.FromBoolean(Coerce.AsBool(value));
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
            _ => throw InvalidFieldDefault(key)
        };
    }

    private static InvalidOperationException InvalidFieldDefault(string key) =>
        new($"Reference data contains an invalid LSDB default for field '{key}'.");

    private static bool MultipleCoverEnabled(IProductCategoryData? category) =>
        category is IProductRuleCategory ruleCategory
        && ProductRules.CoverTypeUsesMultiple(ruleCategory, "cover_type");

    private static bool DeferredAgeEnabled(IProductCategoryData? category) =>
        category is LsdbCategory lsdb && lsdb.DeferredRetirals;

    private static bool InstallmentPeriodEnabled(IProductCategoryData? category) =>
        category is LsdbCategory lsdb && lsdb.IncludeInstallments;

    private static string ToText(ProductFieldValue? value) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : "";

    private static decimal? ToDecimal(ProductFieldValue? value) =>
        AccidentalDeathCategory.ToDecimal(value);

    private static decimal? ToDecimal(double? value) =>
        value is null ? null : checked((decimal)value.Value);
}
