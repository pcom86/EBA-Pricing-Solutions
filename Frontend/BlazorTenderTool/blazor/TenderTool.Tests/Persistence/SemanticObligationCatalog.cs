#nullable enable

namespace TenderTool.Tests.Persistence;

internal static class SemanticObligationCatalog
{
    public static IReadOnlyList<SemanticObligation> All { get; } =
    [
        O("AppState/root", "root.schema", true, "root"),
        O("AppState/root", "root.quote-collection-order-active-metadata", false, "root", "root-computed", "whole"),
        O("AppState/root", "root.multiquote-save-recovery", false, "whole"),
        O("Scheme", "scheme.reflected-scalars-nested-mapping", true, "root", "nested"),
        O("Scheme", "scheme.save-recovery-copy-nine-ports", false, "nested", "whole"),
        O("Categories", "categories.schema-order-code-name", true, "root", "category-computed", "whole"),
        O("Categories", "categories.zero-one-multiple-allocations", false, "collections"),
        O("Categories", "categories.copy-nine-ports", false, "whole"),
        O("Products", "products.registry-matrix-schema", true, "matrix"),
        O("Products", "products.matrix-save-recovery-copy-port", false, "matrix"),
        O("Benefits", "benefits.implementations", true, "benefit-guard"),
        O("Benefits", "benefits.premium-refund-rich-fields", false, "nested", "semantic"),
        O("Benefits", "benefits.collections-save-recovery-copy-port", false, "collections", "semantic", "whole"),
        O("Benefits", "benefits.placeholder-disposition", false, "placeholder", "benefit-guard", "placeholder-rejection"),
        O("Members", "members.persisted-row-schema", true, "member-schema", "member-fields"),
        O("Members", "members.sheets-rows-assignments", false, "member-fields", "semantic"),
        O("Members", "members.book-replacement", false, "book"),
        O("Members", "members.census-confirmed-empty-refused-malformed", false, "census"),
        O("Members", "members.save-recovery-copy-port", false, "semantic", "whole"),
        O("Members", "members.references-disposition", false, "placeholder", "references"),
        O("Lineage", "lineage.fields-operations-required-keys", true, "lineage-contract"),
        O("Lineage", "lineage.approved-source-calls", true, "source-boundary"),
        O("Lineage", "lineage.compiled-calls", true, "compiled-boundary"),
        O("Lineage", "lineage.reflection-dynamic-search", true, "reflection-boundary"),
        O("Lineage", "lineage.metadata-open-lossless", false, "lineage-metadata"),
        O("Lineage", "lineage.first-save-resave-hashes", false, "lineage-first", "lineage-life"),
        O("Lineage", "lineage.save-recovery-copy-nine-ports", false, "lineage-life", "whole"),
        O("Lineage", "lineage.book-and-census", false, "book", "census", "lineage-census"),
        O("Summary", "summary.root-schema", true, "root"),
        O("Summary", "summary.nested-save-recovery-copy-port", false, "semantic", "whole")
    ];

    private static SemanticObligation O(string branch, string id, bool schema, params string[] evidence) =>
        new(branch, id, schema, evidence);
}
