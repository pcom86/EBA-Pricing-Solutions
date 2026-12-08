#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Infrastructure.Products;

public sealed record LocalProductReferences : ICategoryReferenceData, IFieldDefaults
{
    public required IReadOnlyList<CategoryFieldReference> Fields { get; init; }
    public required IReadOnlyList<CategoryDetailFieldReference> DetailFields { get; init; }
    public required IReadOnlyList<CategoryDropdownOption> Dropdowns { get; init; }
    public required IReadOnlyList<CategoryKeyedCap> KeyedCaps { get; init; }
    public required IReadOnlyList<CategoryCrossFieldRule> CrossFieldRules { get; init; }
    public required IReadOnlyList<FieldDefaultRecord> Defaults { get; init; }

    public IReadOnlyList<CategoryFieldReference> GetFields() => Fields;
    public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => DetailFields;
    public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() => Dropdowns;
    public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() => KeyedCaps;
    public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => CrossFieldRules;
    public IReadOnlyList<FieldDefaultRecord> GetDefaults() => Defaults;
}
