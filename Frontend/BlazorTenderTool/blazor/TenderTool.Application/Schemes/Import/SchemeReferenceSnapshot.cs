#nullable enable

namespace TenderTool.Application.Schemes.Import;

/// <summary>
/// Wire contract for the checksummed Scheme reference-data snapshot written by
/// pyside6/tools/export_scheme_reference_data.py. JSON uses camelCase property names. The reader
/// rejects unknown properties and missing required properties.
/// Lists are in legacy source order; that order becomes DisplayOrder on import.
/// </summary>
public sealed record SchemeReferenceSnapshot
{
    public const int SupportedSchemaVersion = 1;

    public required int SchemaVersion { get; init; }

    public required SchemeReferenceSnapshotSource Source { get; init; }

    public required SchemeReferenceSnapshotSettings Settings { get; init; }

    public required SchemeReferenceSnapshotOptions Options { get; init; }

    public required IReadOnlyList<SchemeReferenceSnapshotDoerChecker>
        DoerCheckerAssignments { get; init; }

    public required IReadOnlyList<SchemeReferenceSnapshotSecondaryIndustry>
        SecondaryIndustries { get; init; }

    public required IReadOnlyList<SchemeReferenceSnapshotCommissionBand>
        CommissionBands { get; init; }
}
