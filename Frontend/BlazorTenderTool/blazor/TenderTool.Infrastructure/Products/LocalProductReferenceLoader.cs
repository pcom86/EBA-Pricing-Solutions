#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Infrastructure.Products;

public static class LocalProductReferenceLoader
{
    public static async Task<LocalProductReferences> LoadAsync(
        LocalProductReferenceFiles files, string contentRoot, CancellationToken cancellationToken = default)
    {
        files.Validate();
        var references = new LocalProductReferences
        {
            Fields = await FieldsAsync(files.Fields, contentRoot, cancellationToken),
            DetailFields = await DetailFieldsAsync(files.DetailFields, contentRoot, cancellationToken),
            Dropdowns = await DropdownsAsync(files.Dropdowns, contentRoot, cancellationToken),
            KeyedCaps = await KeyedCapsAsync(files.KeyedCaps, contentRoot, cancellationToken),
            CrossFieldRules = await CrossFieldRulesAsync(files.CrossFieldRules, contentRoot, cancellationToken),
            Defaults = await DefaultsAsync(files.Defaults, contentRoot, cancellationToken)
        };
        EnsureUnique(references.Fields, row => (row.ProductCode, row.Variant, row.FieldKey), "category fields");
        EnsureUnique(references.Dropdowns, row => (row.OptionGroup, row.Value), "dropdown values");
        EnsureUnique(references.KeyedCaps, row => (row.TableName, row.Col1), "keyed caps");
        EnsureUnique(references.Defaults, row => (row.ProductCode, row.FieldKey, row.VariantKey), "field defaults");
        return references;
    }

    private static Task<IReadOnlyList<CategoryFieldReference>> FieldsAsync(
        string path, string root, CancellationToken token) =>
        ReadAsync(path, root, row => new CategoryFieldReference
        {
            ProductCode = row.Required("product_code"), ProductLabel = row.Required("product_label"),
            Variant = row.Optional("variant"), FieldKey = row.Required("field_key"),
            Label = row.Required("label"), Section = row.Required("section"), Kind = row.Required("kind"),
            NumType = row.Optional("numtype"), OptionGroup = row.Optional("option_group"),
            Min = row.Optional("min"), Max = row.Optional("max"), CapGroup = row.Optional("cap_group"),
            Editable = row.Optional("editable"), Default = row.Optional("default"),
            EnabledWhen = row.Optional("enabled_when"), Notes = row.Optional("notes")
        }, token,
        // standards-allow: HARDCODED_LIST -- required Parquet schema column names, not reference values.
        ["product_code", "product_label", "variant", "field_key", "label", "section", "kind", "numtype",
            "option_group", "min", "max", "cap_group", "editable", "default", "enabled_when", "notes"]);

    private static Task<IReadOnlyList<CategoryDetailFieldReference>> DetailFieldsAsync(
        string path, string root, CancellationToken token) =>
        ReadAsync(path, root, row => new CategoryDetailFieldReference
        {
            ProductGroup = row.Required("product_group"), SubBlock = row.Optional("sub_block"),
            FieldKey = row.Required("field_key"), Label = row.Required("label"), Kind = row.Required("kind"),
            OptionGroup = row.Optional("option_group"), NumType = row.Optional("numtype"), Notes = row.Optional("notes")
        // standards-allow: HARDCODED_LIST -- required Parquet schema column names, not reference values.
        }, token, ["product_group", "sub_block", "field_key", "label", "kind", "option_group", "numtype", "notes"]);

    private static Task<IReadOnlyList<CategoryDropdownOption>> DropdownsAsync(
        string path, string root, CancellationToken token) =>
        ReadAsync(path, root, row => new CategoryDropdownOption(
            row.Required("option_group"), row.Required("value"), row.Integer("sort_order"),
        // standards-allow: HARDCODED_LIST -- required Parquet schema column names, not dropdown values.
            row.Boolean("allows_conversion")), token, ["option_group", "value", "sort_order", "allows_conversion"]);

    private static Task<IReadOnlyList<CategoryKeyedCap>> KeyedCapsAsync(
        string path, string root, CancellationToken token) =>
        ReadAsync(path, root, row => new CategoryKeyedCap(
            row.Required("table_name"), row.Optional("col1"), row.Optional("col2"),
        // standards-allow: HARDCODED_LIST -- required Parquet schema column names, not reference values.
            row.Optional("col3"), row.Optional("col4")), token, ["table_name", "col1", "col2", "col3", "col4"]);

    private static Task<IReadOnlyList<CategoryCrossFieldRule>> CrossFieldRulesAsync(
        string path, string root, CancellationToken token) =>
        ReadAsync(path, root, row => new CategoryCrossFieldRule
        {
            AppliesTo = row.Optional("applies_to"), Field = row.Optional("field"),
            RuleType = row.Optional("rule_type"), DependsOnField = row.Optional("depends_on_field"),
            Condition = row.Optional("condition"), Notes = row.Optional("notes")
        // standards-allow: HARDCODED_LIST -- required Parquet schema column names, not reference values.
        }, token, ["applies_to", "field", "rule_type", "depends_on_field", "condition", "notes"]);

    private static Task<IReadOnlyList<FieldDefaultRecord>> DefaultsAsync(
        string path, string root, CancellationToken token) =>
        ReadAsync(path, root, row => new FieldDefaultRecord(
            row.Required("product_code"), row.Required("field_key"), row.Optional("variant_key"),
            row.Optional("default_value"), row.Required("value_type")),
        // standards-allow: HARDCODED_LIST -- required Parquet schema column names, not reference values.
            token, ["product_code", "field_key", "variant_key", "default_value", "value_type"]);

    private static async Task<IReadOnlyList<T>> ReadAsync<T>(
        string path, string root, Func<ReferenceParquetRow, T> map, CancellationToken token,
        IReadOnlyList<string> columns)
    {
        var table = await ReferenceParquetTable.ReadAsync(Path.GetFullPath(path, root), token);
        table.RequireColumns(columns);
        return Array.AsReadOnly(table.Rows.Select(map).ToArray());
    }

    private static void EnsureUnique<T, TKey>(IReadOnlyList<T> rows, Func<T, TKey> identity, string source)
    {
        if (rows.GroupBy(identity).Any(group => group.Skip(1).Any()))
        {
            throw new InvalidDataException($"Local {source} contain duplicate identities.");
        }
    }
}
