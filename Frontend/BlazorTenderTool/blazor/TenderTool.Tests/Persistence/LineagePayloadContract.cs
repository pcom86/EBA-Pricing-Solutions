#nullable enable

using TenderTool.Domain.Core;

namespace TenderTool.Tests.Persistence;

internal static class LineagePayloadContract
{
    public static readonly string[] EventFields =
    [
        "event_id", "schema_version", "quote_dataset_id", "source_dataset_id", "sheet_name",
        "member_row_id", "field_name", "operation", "previous_value", "suggested_value",
        "final_value", "decision", "change_source", "suggestion_source", "rule_version",
        "model_version", "confidence", "changed_at", "metadata"
    ];

    public static readonly IReadOnlyDictionary<string, string[]> RequiredMetadata =
        new Dictionary<string, string[]>
        {
            [MemberLineage.OperationCellChange] = [],
            [MemberLineage.OperationSuggestionDecision] = ["reason"],
            [MemberLineage.OperationRowAdded] = ["affected_member_row_ids", "row_origin", "source_quote_dataset_id", "source_sheet"],
            [MemberLineage.OperationRowRemoved] = ["affected_member_row_ids", "reason", "row_origin", "source_quote_dataset_id", "source_sheet"],
            [MemberLineage.OperationDuplicateRowRemoved] = ["affected_member_row_ids", "reason", "row_origin", "source_quote_dataset_id", "source_sheet"],
            [MemberLineage.OperationSheetCleared] = ["affected_member_row_ids", "removed_row_count", "row_origin", "source_quote_dataset_id", "source_sheet"],
            [MemberLineage.OperationSheetImported] = ["affected_member_row_ids", "imported_row_count", "row_origin", "source_name", "source_quote_dataset_id", "source_sheet", "source_type"],
            [MemberLineage.OperationSheetDerived] = ["affected_member_row_ids", "derived_row_count", "family", "row_origin", "source_quote_dataset_id", "source_sheet"],
            [MemberLineage.OperationMemberBookCopied] = ["affected_member_row_ids", "destination_quote_dataset_id", "row_origin", "source_quote_dataset_id", "source_quote_name", "source_sheet"]
        };
}
