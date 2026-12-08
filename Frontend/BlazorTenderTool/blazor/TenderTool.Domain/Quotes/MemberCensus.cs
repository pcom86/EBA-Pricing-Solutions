#nullable enable

using TenderTool.Domain.Rules;
using TenderTool.Domain.Core;
using System.Text.Json.Nodes;

namespace TenderTool.Domain.Quotes;

/// <summary>
/// Minimal typed census representation for independent quote porting.
/// Full validated member fields will be added during the member migration slice.
/// </summary>
public sealed record MemberCensus
{
    private readonly List<string> _memberReferences;
    private readonly Dictionary<string, List<MemberRow>> _memberSheets = new(StringComparer.Ordinal);

    public MemberCensus(IEnumerable<string>? memberReferences = null)
    {
        _memberReferences = memberReferences is null
            ? []
            : [.. memberReferences];
    }

    public IReadOnlyList<string> MemberReferences => _memberReferences;

    public IReadOnlyList<string> MemberSheetNames =>
        _memberSheets.Keys.ToArray();

    public QuoteLineage? Lineage { get; set; }

    public IReadOnlyList<MemberRow> GetSheetRows(string sheetName)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        return _memberSheets.TryGetValue(sheetName, out var rows)
            ? rows
            : Array.Empty<MemberRow>();
    }

    public void SetSheetRows(string sheetName, IEnumerable<MemberRow> rows)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(rows);
        _memberSheets[sheetName] = [.. rows];
    }

    public MemberCensus Copy()
    {
        var copy = new MemberCensus(_memberReferences)
        {
            Lineage = CopyLineage(Lineage)
        };
        foreach (var (sheetName, rows) in _memberSheets)
        {
            copy.SetSheetRows(sheetName, rows.Select(MemberData.CopyMemberRow));
        }

        return copy;
    }

    private static QuoteLineage? CopyLineage(QuoteLineage? lineage)
    {
        if (lineage is null)
        {
            return null;
        }

        var copy = new QuoteLineage
        {
            SchemaVersion = lineage.SchemaVersion,
            SourceDatasetId = lineage.SourceDatasetId,
            QuoteDatasetId = lineage.QuoteDatasetId,
            DerivedFromDatasetId = lineage.DerivedFromDatasetId,
            LineageStatus = lineage.LineageStatus,
            CreatedAt = lineage.CreatedAt,
            InitialSnapshot = lineage.InitialSnapshot?.DeepClone(),
            FinalSnapshot = lineage.FinalSnapshot?.DeepClone()
        };
        foreach (var change in lineage.Changes)
        {
            copy.Changes.Add((JsonObject)change.DeepClone());
        }

        return copy;
    }
}
