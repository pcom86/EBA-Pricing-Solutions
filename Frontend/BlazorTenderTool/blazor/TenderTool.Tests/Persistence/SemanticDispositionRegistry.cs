#nullable enable

namespace TenderTool.Tests.Persistence;

internal static class SemanticDispositionRegistry
{
    public static IReadOnlyDictionary<string, string[]> ExcludedPaths { get; } =
        new Dictionary<string, string[]>
        {
            ["AppState/root"] = ["AppState.ActiveQuote", "AppState.Scheme", "AppState.CanAddQuote", "AppState.CopyOrPort"],
            ["Categories"] = ["Categories.Count", "Categories.Codes"],
            ["Benefits"] = ["Benefits.MemberDataBenefit"],
            ["Members"] = ["Members.MemberReferences", "Members.Sheets[].Rows[].Computed"],
            ["Lineage"] = ["Lineage.FinalSnapshot.captured_at", "Lineage.QuoteDatasetId.Copy",
                "Lineage.QuoteDatasetId.Port", "Lineage.Changes.Copy", "Lineage.Changes.Port",
                "Lineage.CreatedAt.Copy", "Lineage.CreatedAt.Port",
                "Lineage.InitialSnapshot.Copy", "Lineage.InitialSnapshot.Port",
                "Lineage.FinalSnapshot.Copy", "Lineage.FinalSnapshot.Port",
                "Lineage.SchemaVersion.Copy", "Lineage.SchemaVersion.Port",
                "Lineage.DerivedFromDatasetId.Copy", "Lineage.DerivedFromDatasetId.Port",
                "Lineage.LineageStatus.Copy", "Lineage.LineageStatus.Port",
                "Lineage.SourceDatasetId.Generated", "Lineage.QuoteDatasetId.Generated", "Lineage.CreatedAt.Generated"]
        };

    public static IReadOnlyList<SemanticDisposition> All { get; } =
    [
        new("AppState/root", "AppState.ActiveQuote", "Computed", "Alias of the active quote.", "root-computed"),
        new("AppState/root", "AppState.Scheme", "Computed", "Alias of the active quote Scheme.", "root-computed"),
        new("AppState/root", "AppState.CanAddQuote", "Computed", "Derived from the quote count.", "root-computed"),
        new("AppState/root", "AppState.CopyOrPort", "TransferNotApplicable",
            "Copy and port add a quote; they do not clone the AppState root.", "whole"),
        new("Categories", "Categories.Count", "Computed", "Derived from the category collection.", "category-computed"),
        new("Categories", "Categories.Codes", "Computed", "Derived from the ordered category collection.", "category-computed"),
        new("Benefits", "Benefits.MemberDataBenefit", "UnreachableCompatibility",
            "No production consumer constructs this compatibility type; persistence rejects it.", "placeholder"),
        new("Members", "Members.MemberReferences", "UnreachableCompatibility",
            "Constructor-only placeholder has no production writer or meaningful Python counterpart.", "references"),
        new("Members", "Members.Sheets[].Rows[].Computed", "Computed",
            "Pricing scratch values are omitted from persistence and retained by in-memory transfer.", "semantic"),
        new("Lineage", "Lineage.FinalSnapshot.captured_at", "GeneratedPersistenceMetadata",
            "Saving or recovery recaptures the final snapshot timestamp.", "lineage-first"),
        new("Lineage", "Lineage.QuoteDatasetId.Copy", "RegeneratedOnCopy",
            "Ordinary copy starts a new lineage branch.", "lineage-life"),
        new("Lineage", "Lineage.QuoteDatasetId.Port", "RegeneratedOnPort",
            "Member-source port starts a new lineage branch.", "lineage-life"),
        new("Lineage", "Lineage.Changes.Copy", "RegeneratedOnCopy",
            "A new copy branch starts without its source event history.", "lineage-life"),
        new("Lineage", "Lineage.Changes.Port", "RegeneratedOnPort",
            "A new port branch starts without its source event history.", "lineage-life"),
        Copy("CreatedAt"), Port("CreatedAt"),
        Copy("InitialSnapshot"), Port("InitialSnapshot"),
        Copy("FinalSnapshot"), Port("FinalSnapshot"),
        Copy("SchemaVersion"), Port("SchemaVersion"),
        Copy("DerivedFromDatasetId"), Port("DerivedFromDatasetId"),
        Copy("LineageStatus"), Port("LineageStatus"),
        Generated("SourceDatasetId"), Generated("QuoteDatasetId"), Generated("CreatedAt")
    ];

    private static SemanticDisposition Copy(string field) => new("Lineage", $"Lineage.{field}.Copy", "RegeneratedOnCopy",
        Reason(field), "lineage-life");

    private static SemanticDisposition Port(string field) => new("Lineage", $"Lineage.{field}.Port", "RegeneratedOnPort",
        Reason(field), "lineage-life");

    private static string Reason(string field) => field.EndsWith("Snapshot", StringComparison.Ordinal)
        ? "The new branch starts without the source snapshot."
        : "The new branch derives its own value rather than copying the source value.";

    private static SemanticDisposition Generated(string field) => new("Lineage", $"Lineage.{field}.Generated",
        "GeneratedPersistenceMetadata", "The first save creates this value when lineage is absent.", "lineage-first");
}
