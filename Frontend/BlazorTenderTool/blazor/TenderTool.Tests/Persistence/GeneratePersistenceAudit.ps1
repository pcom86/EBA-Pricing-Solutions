$ErrorActionPreference = 'Stop'
$lines = @(& dotnet test dotnet\TenderTool.Tests\TenderTool.Tests.csproj --no-build `
    --filter 'FullyQualifiedName~SemanticClosureTests.AllSemanticEvidenceCloses' `
    --logger 'console;verbosity=detailed')
if ($LASTEXITCODE -ne 0) { throw 'Semantic closure test failed; the audit was not written.' }
$evidenceLines = @($lines | Where-Object { $_ -match '^\s*SEMANTIC_CLOSURE \{' })
if ($evidenceLines.Count -ne 1) { throw 'Expected exactly one semantic closure result.' }
$result = ($evidenceLines[0] -replace '^\s*SEMANTIC_CLOSURE ', '') | ConvertFrom-Json
$matrix = $result.ProductMatrix
$lineageBranch = $result.Branches | Where-Object Branch -eq 'Lineage'
$out = [System.Collections.Generic.List[string]]::new()
$out.Add('# Tender Tool persistence completeness audit')
$out.Add('')
$out.Add('Regenerate after building: `pwsh -File dotnet\TenderTool.Tests\Persistence\GeneratePersistenceAudit.ps1`. The generator executes the closure test and writes only on success.')
$out.Add('')
$out.Add('## Product matrix')
$out.Add('')
$out.Add("- Products: $($matrix.Products); variants: $($matrix.Variants); keys: $($matrix.CoveredKeys)/$($matrix.ExpectedKeys).")
$out.Add("- Missing: $($matrix.MissingKeys); duplicate: $($matrix.DuplicateKeys); invalid: $($matrix.InvalidKeys).")
$out.Add("- Save/load: $($matrix.SaveLoadDifferences); autosave: $($matrix.AutosaveDifferences); copy: $($matrix.CopyDifferences); port: $($matrix.PortDifferences).")
$out.Add('- The matrix comprises independently exercised fixtures; the complete suite provides coverage.')
$out.Add('')
$out.Add('## Lineage')
$out.Add('')
$out.Add('- Approved APIs: `AppendChangeEvent`, `AppendStructuralEvent`, `AppendSuggestionDecisionEvent`.')
$out.Add('- Source, compiled-call, and reflection/dynamic boundary checks are executed by the closure test; no unclassified sites were found.')
$out.Add("- Operations: $($result.Lineage.CoveredOperations)/$($result.Lineage.ExpectedOperations); fields: $($result.Lineage.CoveredFields)/$($result.Lineage.ExpectedFields); required operation/key pairs: $($result.Lineage.CoveredRequiredPayloadKeys)/$($result.Lineage.ExpectedRequiredPayloadKeys).")
$out.Add('- Metadata mode: open extension metadata, persisted losslessly. Copy and port create new branches without source event history.')
$out.Add("- Metadata save/load differences: $($result.Metadata.PersistenceDifferences); metadata autosave differences: $($result.Metadata.AutosaveDifferences).")
$out.Add("- Unclassified contract entries: $(@($result.Lineage.Unclassified).Count).")
$out.Add("- Save/load: $($lineageBranch.SaveLoadDifferences); autosave: $($lineageBranch.AutosaveDifferences); copy: $($lineageBranch.CopyDifferences); port: $($lineageBranch.PortDifferences).")
$out.Add('')
$out.Add('## Dispositions')
$out.Add('')
$out.Add('| Branch | Semantic path | Disposition | Reason | Evidence ID |')
$out.Add('|---|---|---|---|---|')
foreach ($branch in $result.Branches) {
    foreach ($item in $branch.Dispositions) {
        $out.Add("| $($item.Branch) | ``$($item.Path)`` | $($item.Disposition) | $($item.Reason) | ``$($item.EvidenceIdentifier)`` |")
    }
}
$out.Add('')
$out.Add('## Eight branches')
$out.Add('')
$out.Add('| Branch | Schema | Save/load | Autosave | Copy | Port | Unexplained |')
$out.Add('|---|---|---:|---:|---:|---:|---:|')
foreach ($branch in $result.Branches) {
    $schema = if ($branch.SchemaGuard) { 'PASS' } else { 'FAIL' }
    $out.Add("| $($branch.Branch) | $schema | $($branch.SaveLoadDifferences) | $($branch.AutosaveDifferences) | $($branch.CopyDifferences) | $($branch.PortDifferences) | $($branch.UnexplainedSemanticPaths) |")
}
$out.Add('')
$out.Add('## Aggregate')
$out.Add('')
$out.Add("- Save/load: $($result.Aggregate.SaveLoadDifferences); autosave: $($result.Aggregate.AutosaveDifferences); copy: $($result.Aggregate.CopyDifferences); port: $($result.Aggregate.PortDifferences); lineage unexplained: $($result.Aggregate.LineageUnexplained).")
$out.Add('')
$out.Add('## Executable evidence')
$out.Add('')
foreach ($branch in $result.Branches) {
    $out.Add("- **$($branch.Branch):** $($branch.CoveredObligations -join ', ').")
}
$out.Add('')
foreach ($source in $result.SourceTests.PSObject.Properties) {
    $out.Add("- ``$($source.Name)``: $($source.Value -join '; ').")
}
$out | Set-Content -Encoding utf8 'Tender_Tool_Persistence_Completeness_Audit.md'
Write-Output 'Generated persistence audit from executable closure evidence.'
