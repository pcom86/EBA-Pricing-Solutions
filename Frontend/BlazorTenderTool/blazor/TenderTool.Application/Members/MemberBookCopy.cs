#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;

namespace TenderTool.Application.Members;

public sealed class MemberBookCopy(AppState state)
{
    public void CopyFrom(int sourceIndex)
    {
        if (sourceIndex < 0 || sourceIndex >= state.Quotes.Count || sourceIndex == state.ActiveIndex)
            throw new InvalidOperationException("Choose another existing quote as the member-data source.");

        var source = state.Quotes[sourceIndex];
        var target = state.ActiveQuote;
        var replacedRows = target.Members.MemberSheetNames.Sum(
            sheet => target.Members.GetSheetRows(sheet).Count(row => !row.IsBlank()));
        var sourceLineage = source.Members.Lineage = MemberLineage.EnsureQuoteLineage(source.Members.Lineage);
        var destinationLineage = MemberLineage.EnsureQuoteLineage(target.Members.Lineage);
        var members = source.Members.Copy();
        members.Lineage = destinationLineage;
        MemberLineage.AppendStructuralEvent(destinationLineage, MemberLineage.OperationMemberBookCopied,
            sourceQuoteDatasetId: sourceLineage.QuoteDatasetId,
            metadata: new JsonObject
            {
                ["source_quote_name"] = source.Name,
                ["destination_quote_dataset_id"] = destinationLineage.QuoteDatasetId,
                ["replaced_row_count"] = replacedRows
            });
        target.SetMembers(members);
    }
}
