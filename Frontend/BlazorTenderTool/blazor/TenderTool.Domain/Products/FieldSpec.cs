#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace TenderTool.Domain.Products;

public sealed record FieldSpec
{
    public FieldSpec(
        string key,
        string label,
        string section,
        string kind,
        IReadOnlyList<string>? choices = null,
        string? numType = null,
        IReadOnlySet<string>? variants = null,
        Func<IProductCategoryData?, bool>? visibleWhen = null,
        Func<IProductCategoryData?, bool>? enabledWhen = null,
        bool editable = false,
        bool hasDefault = false,
        ProductFieldValue? defaultValue = null)
    {
        Key = key;
        Label = label;
        Section = section;
        Kind = kind;
        Choices = choices;
        NumType = numType;
        Variants = variants;
        VisibleWhen = visibleWhen;
        EnabledWhen = enabledWhen;
        Editable = editable;
        HasDefault = hasDefault;
        DefaultValue = defaultValue;
    }

    public string Key { get; }
    public string Label { get; }
    public string Section { get; }
    public string Kind { get; }
    public IReadOnlyList<string>? Choices { get; }
    public string? NumType { get; }
    public IReadOnlySet<string>? Variants { get; }
    public Func<IProductCategoryData?, bool>? VisibleWhen { get; }
    public Func<IProductCategoryData?, bool>? EnabledWhen { get; }
    public bool Editable { get; }
    public bool HasDefault { get; }
    public ProductFieldValue? DefaultValue { get; }

    public bool AppliesToVariant(string? variantKey) =>
        Variants is null
        || Variants.Any(variant =>
            string.Equals(variant, variantKey, StringComparison.Ordinal));

    public bool IsRevealed(IProductCategoryData? category) =>
        VisibleWhen?.Invoke(category) ?? true;

    public bool IsEnabled(IProductCategoryData? category) =>
        EnabledWhen?.Invoke(category) ?? true;
}
