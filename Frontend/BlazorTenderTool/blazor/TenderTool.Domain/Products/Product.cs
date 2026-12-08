#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public abstract class Product
{
    public static FieldSpec NameSpec { get; } =
        new("category_name", "Category name", "Identity", "name");

    public virtual string Code => "";
    public virtual string Name => "";
    public virtual IReadOnlyList<FieldSpec> Fields => Array.Empty<FieldSpec>();
    public virtual IReadOnlyList<Variant> Variants => Array.Empty<Variant>();

    public bool HasVariants() => Variants.Count != 0;

    public string? DefaultVariant() =>
        Variants.Count == 0 ? null : Variants[0].Key;

    public Variant? Variant(string? key) =>
        Variants.FirstOrDefault(variant => variant.Key == key);

    public string VariantLabel(string? key) =>
        Variant(key)?.Label ?? Name;

    public string? BasisFor(string? key) =>
        Variant(key)?.Basis;

    public List<FieldSpec> FieldsFor(string? variantKey = null) =>
        Fields.Where(field => field.AppliesToVariant(variantKey)).ToList();

    public List<FieldSpec> GridRows(string? variantKey = null) =>
        [NameSpec, .. FieldsFor(variantKey)];

    public List<FieldSpec> VisibleRows(
        IProductCategoryData? category,
        string? variantKey = null) =>
        [NameSpec, .. FieldsFor(variantKey)
            .Where(field => field.IsRevealed(category))];

    public virtual IProductCategoryData New() =>
        throw new NotImplementedException();

    public IProductCategoryData NewFor(string? variantKey = null)
    {
        var category = New();
        if (category.HasVariantField)
        {
            category.Variant = variantKey ?? DefaultVariant();
        }

        foreach (var field in FieldsFor(variantKey))
        {
            if (field.HasDefault && category.HasField(field.Key))
            {
                category.SetFieldValue(field.Key, field.DefaultValue);
            }
        }

        return category;
    }

    public virtual IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile) =>
        throw new NotImplementedException();

    public virtual List<ValidationIssue> ValidateFields(
        IProductCategoryData? category,
        int index) => [];
}
