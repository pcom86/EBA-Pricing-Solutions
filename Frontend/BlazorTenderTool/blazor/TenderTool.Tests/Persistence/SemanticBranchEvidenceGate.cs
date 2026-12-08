#nullable enable

namespace TenderTool.Tests.Persistence;

internal static class SemanticBranchEvidenceGate
{
    public static void Validate(IReadOnlyList<SemanticBranchEvidence> results)
    {
        string[] required = ["AppState/root", "Scheme", "Categories", "Products",
            "Benefits", "Members", "Lineage", "Summary"];
        var issues = new List<string>();
        if (!required.SequenceEqual(results.Select(item => item.Branch)))
            issues.Add("Expected exactly the eight semantic branches in contract order.");
        foreach (var result in results)
        {
            if (result.SchemaGuard != true) issues.Add($"{result.Branch}: schema guard is not proven.");
            if (result.SaveLoadDifferences != 0) issues.Add($"{result.Branch}: save/load differences {result.SaveLoadDifferences}.");
            if (result.AutosaveDifferences != 0) issues.Add($"{result.Branch}: autosave differences {result.AutosaveDifferences}.");
            if (result.CopyDifferences != 0) issues.Add($"{result.Branch}: copy differences {result.CopyDifferences}.");
            if (result.PortDifferences != 0) issues.Add($"{result.Branch}: port differences {result.PortDifferences}.");
            if (result.UnexplainedSemanticPaths != 0)
                issues.Add($"{result.Branch}: unexplained semantic paths are not proven zero.");
            if (result.EvidenceIdentifiers.Count == 0 || result.EvidenceIdentifiers.Any(string.IsNullOrWhiteSpace))
                issues.Add($"{result.Branch}: evidence identifiers are missing.");
            CheckObligations(result, issues);
            CheckDispositions(result, issues);
        }
        if (issues.Count > 0) throw new InvalidOperationException(string.Join("\n", issues));
    }

    private static void CheckObligations(SemanticBranchEvidence result, List<string> issues)
    {
        if (result.ExpectedObligations is null || result.CoveredObligations is null
            || result.MissingObligations is null || result.DisposedObligations is null)
        {
            issues.Add($"{result.Branch}: obligation evidence is missing.");
            return;
        }
        var missing = result.ExpectedObligations.Except(result.CoveredObligations, StringComparer.Ordinal)
            .Except(result.DisposedObligations, StringComparer.Ordinal).ToArray();
        if (result.ExpectedObligations.Count == 0
            || result.ExpectedObligations.Distinct(StringComparer.Ordinal).Count() != result.ExpectedObligations.Count)
            issues.Add($"{result.Branch}: expected obligations are absent or duplicated.");
        foreach (var id in result.CoveredObligations.Except(result.ExpectedObligations, StringComparer.Ordinal))
            issues.Add($"{result.Branch}: unexpected covered obligation {id}.");
        var registered = (result.Dispositions ?? []).Select(item => "disposition:" + item.Path);
        foreach (var id in result.DisposedObligations.Except(registered, StringComparer.Ordinal))
            issues.Add($"{result.Branch}: unregistered disposition obligation {id}.");
        if (!missing.Order(StringComparer.Ordinal).SequenceEqual(result.MissingObligations.Order(StringComparer.Ordinal)))
            issues.Add($"{result.Branch}: missing-obligation count is inconsistent.");
        if (missing.Length != result.UnexplainedSemanticPaths)
            issues.Add($"{result.Branch}: unexplained count is inconsistent.");
        foreach (var id in missing) issues.Add($"{result.Branch}: missing obligation {id}.");
    }

    private static void CheckDispositions(SemanticBranchEvidence result, List<string> issues)
    {
        if (result.ExcludedPaths is null || result.Dispositions is null)
        {
            issues.Add($"{result.Branch}: exclusion registry is missing.");
            return;
        }
        foreach (var path in result.ExcludedPaths)
        {
            var matches = result.Dispositions.Where(item => item.Path == path).ToArray();
            if (matches.Length != 1 || string.IsNullOrWhiteSpace(matches[0].Disposition)
                || string.IsNullOrWhiteSpace(matches[0].Reason)
                || matches[0].Branch != result.Branch
                || !new[] { "Transient", "Computed", "UnreachableCompatibility", "RegeneratedOnCopy",
                    "RegeneratedOnPort", "TransferNotApplicable", "GeneratedPersistenceMetadata" }
                    .Contains(matches[0].Disposition, StringComparer.Ordinal)
                || !result.EvidenceIdentifiers.Contains(matches[0].EvidenceIdentifier, StringComparer.Ordinal))
                issues.Add($"{result.Branch}: exclusion {path} lacks an evidenced disposition.");
        }
        foreach (var item in result.Dispositions.Where(item => !result.ExcludedPaths.Contains(item.Path, StringComparer.Ordinal)))
            issues.Add($"{result.Branch}: disposition {item.Path} has no registered exclusion.");
    }
}
