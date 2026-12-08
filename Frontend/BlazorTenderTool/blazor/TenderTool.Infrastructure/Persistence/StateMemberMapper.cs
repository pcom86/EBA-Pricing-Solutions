#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class StateMemberMapper
{
    public StateDocument.MemberCensusDocument ToDocument(MemberCensus census) =>
        new()
        {
            Sheets = census.MemberSheetNames.Select(name =>
                new StateDocument.MemberSheetDocument
                {
                    Name = name,
                    Rows = census.GetSheetRows(name).Select(ToDocument).ToList()
                }).ToList(),
            Lineage = census.Lineage is null ? null : ToDocument(census.Lineage)
        };

    public void Restore(
        MemberCensus census,
        StateDocument.MemberCensusDocument document)
    {
        foreach (var sheet in document.Sheets)
        {
            census.SetSheetRows(sheet.Name, sheet.Rows.Select(FromDocument));
        }

        census.Lineage = document.Lineage is null
            ? null
            : FromDocument(document.Lineage);
    }

    private static StateDocument.MemberRowDocument ToDocument(MemberRow row) =>
        new()
        {
            Name = row.Name,
            MemberId = row.MemberId,
            Gender = row.Gender,
            Dob = row.Dob,
            Salary = row.Salary,
            Status = row.Status,
            DateOfDisability = row.DateOfDisability,
            GlaCat = row.GlaCat,
            FcCat = row.FcCat,
            GipCat = row.GipCat,
            TipCat = row.TipCat,
            MaritalStatus = row.MaritalStatus,
            DobFlag = row.DobFlag,
            SalFlag = row.SalFlag,
            MasterFlag = row.MasterFlag,
            Comment = row.Comment,
            MemberRowId = row.MemberRowId,
            SourceRowNumber = row.SourceRowNumber,
            RowOrigin = row.RowOrigin,
            ParentMemberRowId = row.ParentMemberRowId,
            CategoryFlag = row.CategoryFlag,
            Nra = row.Nra,
            HccWaiver = row.HccWaiver,
            WaiverPct = row.WaiverPct
        };

    private static MemberRow FromDocument(StateDocument.MemberRowDocument row) =>
        new()
        {
            Name = row.Name,
            MemberId = row.MemberId,
            Gender = row.Gender,
            Dob = row.Dob,
            Salary = row.Salary,
            Status = row.Status,
            DateOfDisability = row.DateOfDisability,
            GlaCat = row.GlaCat,
            FcCat = row.FcCat,
            GipCat = row.GipCat,
            TipCat = row.TipCat,
            MaritalStatus = row.MaritalStatus,
            DobFlag = row.DobFlag,
            SalFlag = row.SalFlag,
            MasterFlag = row.MasterFlag,
            Comment = row.Comment,
            MemberRowId = row.MemberRowId,
            SourceRowNumber = row.SourceRowNumber,
            RowOrigin = row.RowOrigin,
            ParentMemberRowId = row.ParentMemberRowId,
            CategoryFlag = row.CategoryFlag,
            Nra = row.Nra,
            HccWaiver = row.HccWaiver,
            WaiverPct = row.WaiverPct,
            Computed = []
        };

    private static StateDocument.QuoteLineageDocument ToDocument(QuoteLineage lineage) =>
        new()
        {
            SchemaVersion = lineage.SchemaVersion,
            SourceDatasetId = lineage.SourceDatasetId,
            QuoteDatasetId = lineage.QuoteDatasetId,
            DerivedFromDatasetId = lineage.DerivedFromDatasetId,
            LineageStatus = lineage.LineageStatus,
            CreatedAt = lineage.CreatedAt,
            InitialSnapshot = lineage.InitialSnapshot?.DeepClone(),
            Changes = lineage.Changes
                .Select(change => (JsonObject)change.DeepClone())
                .ToList(),
            FinalSnapshot = lineage.FinalSnapshot?.DeepClone()
        };

    private static QuoteLineage FromDocument(
        StateDocument.QuoteLineageDocument lineage)
    {
        var restored = new QuoteLineage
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
            restored.Changes.Add((JsonObject)change.DeepClone());
        }

        return restored;
    }
}
