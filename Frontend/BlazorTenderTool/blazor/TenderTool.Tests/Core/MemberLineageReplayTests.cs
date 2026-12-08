#nullable enable

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using Xunit;

namespace TenderTool.Tests.Core;

public sealed class MemberLineageReplayTests
{
    [Fact]
    public void SubstantiveFiltersBlankRowsWithoutChangingOrderOrInput()
    {
        var rows = new List<MemberRow>
        {
            new() { Name = "First" },
            new() { Comment = "metadata only" },
            new() { MemberId = "Third" }
        };

        var substantive = MemberLineageReplay.Substantive(rows);

        Assert.Equal(3, rows.Count);
        Assert.Equal(["First", "Third"], substantive.Select(row => row.Name.Length > 0 ? row.Name : row.MemberId));
    }

    [Fact]
    public void InitialMemberRowsRebuildsDetachedRowsFromCanonicalSnapshot()
    {
        var lineage = MemberLineage.NewQuoteLineage();
        MemberLineage.CaptureInitialSnapshot(
            lineage,
            [
                new MemberLineageRow
                {
                    Name = "Synthetic member",
                    MemberId = "123",
                    MemberRowId = "member-1",
                    SourceRowNumber = 12,
                    Salary = 1234.5d
                }
            ]);
        lineage.InitialSnapshot!["rows"]![0]!["computed"] =
            JsonNode.Parse("""{"key":"value"}""");
        var quote = new Quote("Synthetic", members: new MemberCensus { Lineage = lineage });

        var rows = MemberLineageReplay.InitialMemberRows(quote);
        rows[0].Name = "Changed";
        rows[0].Computed["key"] = "changed";
        var storedRows = MemberLineage.InitialSnapshotRows(lineage);

        Assert.Equal("Synthetic member", storedRows[0]!["name"]!.GetValue<string>());
        Assert.Equal("value", storedRows[0]!["computed"]!["key"]!.GetValue<string>());
        Assert.Equal("value", MemberLineageReplay.InitialMemberRows(quote)[0].Computed["key"]!.GetValue<string>());
        Assert.Equal(12, rows[0].SourceRowNumber);
        Assert.Equal(1234.5d, rows[0].Salary);
        Assert.NotSame(rows[0], MemberLineageReplay.InitialMemberRows(quote)[0]);
    }

    [Fact]
    public void InitialMemberRowsReturnsEmptyWithoutLineageOrInitialRows()
    {
        Assert.Empty(MemberLineageReplay.InitialMemberRows(new Quote("Synthetic")));

        var lineage = MemberLineage.NewQuoteLineage();
        var quote = new Quote("Synthetic", members: new MemberCensus { Lineage = lineage });

        Assert.Empty(MemberLineageReplay.InitialMemberRows(quote));
    }

    [Fact]
    public void IndexStripsIdsAndRejectsMissingOrDuplicateIds()
    {
        var row = new MemberRow { MemberRowId = " member-1 " };

        var index = MemberLineageReplay.Index([row]);

        Assert.Same(row, index["member-1"]);
        var missing = Assert.Throws<System.ArgumentException>(
            () => MemberLineageReplay.Index([new MemberRow()]));
        var duplicate = Assert.Throws<System.ArgumentException>(
            () => MemberLineageReplay.Index([
                new MemberRow { MemberRowId = " member-1 " },
                new MemberRow { MemberRowId = "member-1" }
            ]));

        Assert.Equal("Reconstruction encountered a substantive row without member_row_id.", missing.Message);
        Assert.Equal("Reconstruction encountered duplicate member_row_id 'member-1'.", duplicate.Message);
    }

    [Fact]
    public void RowPositionUsesExactIdsAndRemoveDeletesOnlyTheFirstMatch()
    {
        var first = new MemberRow { MemberRowId = "member-1" };
        var second = new MemberRow { MemberRowId = " member-1 " };
        var rows = new List<MemberRow> { first, second };

        Assert.Equal(1, MemberLineageReplay.RowPosition(rows, " member-1 "));
        Assert.Null(MemberLineageReplay.RowPosition(rows, "missing"));
        Assert.True(MemberLineageReplay.RemoveRow(rows, "member-1"));
        Assert.Single(rows);
        Assert.Same(second, rows[0]);
        Assert.False(MemberLineageReplay.RemoveRow(rows, "missing"));
    }

    [Fact]
    public void ApplyCellValueUpdatesTypedFieldsAndDeepCopiesJsonObjects()
    {
        var row = new MemberRow { MemberRowId = "member-1" };
        var rows = new List<MemberRow> { row };
        var computed = JsonNode.Parse("""{"nested":{"value":"original"}}""")!.AsObject();

        MemberLineageReplay.ApplyCellValue(rows, "member-1", "name", JsonValue.Create("Synthetic"));
        MemberLineageReplay.ApplyCellValue(rows, "member-1", "salary", JsonValue.Create(25.5d));
        MemberLineageReplay.ApplyCellValue(rows, "member-1", "computed", computed);
        computed["nested"]!["value"] = "changed";

        Assert.Equal("Synthetic", row.Name);
        Assert.Equal(25.5d, row.Salary);
        Assert.Equal("original", row.Computed["nested"]!["value"]!.GetValue<string>());
    }

    [Fact]
    public void ApplyCellValueReportsUnknownRowAndFieldWithPythonMessages()
    {
        var rows = new List<MemberRow> { new() { MemberRowId = "member-1" } };

        var unknownRow = Assert.Throws<System.ArgumentException>(
            () => MemberLineageReplay.ApplyCellValue(rows, "missing", "name", JsonValue.Create("x")));
        var unknownField = Assert.Throws<System.ArgumentException>(
            () => MemberLineageReplay.ApplyCellValue(rows, "member-1", "unknown", JsonValue.Create("x")));

        Assert.Equal("Cell event references unknown member_row_id 'missing'.", unknownRow.Message);
        Assert.Equal("Cell event references unknown MemberRow field 'unknown'.", unknownField.Message);
    }

    [Fact]
    public void MemberCensusCopyDetachesLineageSnapshots()
    {
        var lineage = MemberLineage.NewQuoteLineage();
        MemberLineage.CaptureInitialSnapshot(
            lineage,
            [new MemberLineageRow { Name = "Synthetic", MemberRowId = "member-1" }]);
        var census = new MemberCensus { Lineage = lineage };

        var copy = census.Copy();
        copy.Lineage!.InitialSnapshot!["rows"]![0]!["name"] = "Changed";

        Assert.Equal(
            "Synthetic",
            MemberLineage.InitialSnapshotRows(lineage)[0]!["name"]!.GetValue<string>());
    }

    [Fact]
    public void ReplayMasterReturnsNoInitialShapeAndMessage()
    {
        var result = MemberLineageReplay.ReplayMaster(new Quote("Synthetic"));

        Assert.Equal(MemberReplayStatus.NoInitial, result.Status);
        Assert.Empty(result.Rows);
        Assert.Empty(result.AppliedEventIds);
        Assert.Empty(result.IgnoredEventIds);
        Assert.Empty(result.BoundaryEventIds);
        Assert.Equal(["No Initial master snapshot is available."], result.Notes);
    }

    [Fact]
    public void ReplayMasterAppliesCellAndSuggestionEventsAndIgnoresOtherSheets()
    {
        var quote = CreateReplayQuote(
            new MemberLineageRow { Name = "Original", MemberRowId = "member-1" });
        var lineage = quote.Members.Lineage!;
        var cell = ReplayEvent(
            "cell",
            MemberLineage.OperationCellChange,
            rowId: "member-1",
            fieldName: "name",
            finalValue: JsonValue.Create("Cell update"));
        lineage.Changes.Add(cell);
        lineage.Changes.Add(ReplayEvent(
            "accepted",
            MemberLineage.OperationSuggestionDecision,
            rowId: "member-1",
            fieldName: "status",
            finalValue: JsonValue.Create("Accepted"),
            decision: MemberLineage.DecisionAccepted));
        lineage.Changes.Add(ReplayEvent(
            "edited",
            MemberLineage.OperationSuggestionDecision,
            rowId: "member-1",
            fieldName: "comment",
            finalValue: JsonValue.Create("Edited"),
            decision: MemberLineage.DecisionEdited));
        lineage.Changes.Add(ReplayEvent(
            "rejected",
            MemberLineage.OperationSuggestionDecision,
            rowId: "member-1",
            fieldName: "name",
            finalValue: JsonValue.Create("Must not apply"),
            decision: MemberLineage.DecisionRejected));
        lineage.Changes.Add(ReplayEvent(
            "product-sheet",
            "unsupported_product_operation",
            sheetName: "Member Data - GLA"));
        lineage.Changes.Add(ReplayEvent(
            "derived",
            MemberLineage.OperationSheetDerived,
            sheetName: MemberData.MasterSheet));

        var result = MemberLineageReplay.ReplayMaster(quote);

        Assert.Equal(MemberReplayStatus.VerifiedCandidate, result.Status);
        Assert.Equal(["cell", "accepted", "edited", "rejected"], result.AppliedEventIds);
        Assert.Equal(["product-sheet", "derived"], result.IgnoredEventIds);
        Assert.Empty(result.BoundaryEventIds);
        Assert.Equal("Cell update", result.Rows[0].Name);
        Assert.Equal("Accepted", result.Rows[0].Status);
        Assert.Equal("Edited", result.Rows[0].Comment);
        Assert.Equal("Cell update", cell["final_value"]!.GetValue<string>());
        Assert.Equal("Current", quote.Members.GetSheetRows(MemberData.MasterSheet)[0].Name);
    }

    [Fact]
    public void ReplayMasterMarksSparseBookCopyAndMasterImportAsBoundaries()
    {
        var quote = CreateReplayQuote(new MemberLineageRow { Name = "Original", MemberRowId = "member-1" });
        var lineage = quote.Members.Lineage!;
        lineage.Changes.Add(ReplayEvent(
            "book-copy",
            MemberLineage.OperationMemberBookCopied));
        lineage.Changes.Add(ReplayEvent(
            "master-import",
            MemberLineage.OperationSheetImported,
            sheetName: MemberData.MasterSheet));
        lineage.Changes.Add(ReplayEvent(
            "other-import",
            MemberLineage.OperationSheetImported,
            sheetName: "Member Data - FC"));

        var result = MemberLineageReplay.ReplayMaster(quote);

        Assert.Equal(MemberReplayStatus.Boundary, result.Status);
        Assert.Equal(["book-copy", "master-import"], result.BoundaryEventIds);
        Assert.Equal(["other-import"], result.IgnoredEventIds);
        Assert.Equal(
            [
                "member_book_copied cannot be reconstructed from the sparse event alone because the complete source member book is not embedded in that event.",
                "master sheet_imported cannot be reconstructed from the structural event alone because the replacement dataset is not embedded in that event."
            ],
            result.Notes);
    }

    [Fact]
    public void ReplayMasterAddsOnceRemovesRowsAndClearsInEventOrder()
    {
        var quote = CreateReplayQuote(
            new MemberLineageRow { Name = "First", MemberRowId = "first" },
            new MemberLineageRow { Name = "Second", MemberRowId = "second" });
        var lineage = quote.Members.Lineage!;
        lineage.Changes.Add(ReplayEvent(
            "add",
            MemberLineage.OperationRowAdded,
            rowId: "added",
            metadata: new JsonObject { ["row_origin"] = "manual_entry" }));
        lineage.Changes.Add(ReplayEvent(
            "add-again",
            MemberLineage.OperationRowAdded,
            rowId: "added"));
        lineage.Changes.Add(ReplayEvent(
            "remove",
            MemberLineage.OperationRowRemoved,
            rowId: "first"));
        lineage.Changes.Add(ReplayEvent(
            "remove-duplicate",
            MemberLineage.OperationDuplicateRowRemoved,
            rowId: "second"));
        lineage.Changes.Add(ReplayEvent("clear", MemberLineage.OperationSheetCleared));
        lineage.Changes.Add(ReplayEvent(
            "add-after-clear",
            MemberLineage.OperationRowAdded,
            rowId: "last"));

        var result = MemberLineageReplay.ReplayMaster(quote);

        Assert.Equal(MemberReplayStatus.VerifiedCandidate, result.Status);
        Assert.Equal(
            ["add", "add-again", "remove", "remove-duplicate", "clear", "add-after-clear"],
            result.AppliedEventIds);
        var row = Assert.Single(result.Rows);
        Assert.Equal("last", row.MemberRowId);
        Assert.Equal(string.Empty, row.RowOrigin);
    }

    [Fact]
    public void ReplayMasterReportsUnsupportedDecisionsOperationsAndMissingRows()
    {
        var quote = CreateReplayQuote(new MemberLineageRow { Name = "Original", MemberRowId = "member-1" });
        var lineage = quote.Members.Lineage!;
        lineage.Changes.Add(ReplayEvent(
            "bad-decision",
            MemberLineage.OperationSuggestionDecision,
            decision: "maybe"));
        var decision = Assert.Throws<System.ArgumentException>(
            () => MemberLineageReplay.ReplayMaster(quote));
        Assert.Equal("Unsupported suggestion decision during replay: 'maybe'", decision.Message);

        lineage.Changes.Clear();
        lineage.Changes.Add(ReplayEvent("bad-operation", "mystery"));
        var operation = Assert.Throws<System.ArgumentException>(
            () => MemberLineageReplay.ReplayMaster(quote));
        Assert.Equal("Unsupported lineage operation during master replay: 'mystery'", operation.Message);

        lineage.Changes.Clear();
        lineage.Changes.Add(ReplayEvent(
            "missing-row",
            MemberLineage.OperationRowRemoved,
            rowId: "missing"));
        var missingRow = Assert.Throws<System.ArgumentException>(
            () => MemberLineageReplay.ReplayMaster(quote));
        Assert.Equal(
            "row_removed references a row not present in the reconstruction.",
            missingRow.Message);

        lineage.Changes.Clear();
        lineage.Changes.Add(ReplayEvent("missing-id", MemberLineage.OperationRowAdded));
        var missingId = Assert.Throws<System.ArgumentException>(
            () => MemberLineageReplay.ReplayMaster(quote));
        Assert.Equal("row_added event has no member_row_id.", missingId.Message);
    }

    [Fact]
    public void CompareReplayedMasterReturnsNoInitialAndCurrentSubstantiveCount()
    {
        var members = new MemberCensus();
        members.SetSheetRows(
            MemberData.MasterSheet,
            [new MemberRow { Name = "Current" }, new MemberRow()]);

        var result = MemberLineageReplay.CompareReplayedMasterToCurrent(new Quote("Synthetic", members: members));

        Assert.Equal(MemberReplayComparisonStatus.NoInitial, result.Status);
        Assert.Null(result.MatchesCurrent);
        Assert.Null(result.ReplayedHash);
        Assert.Null(result.CurrentHash);
        Assert.Equal(0, result.ReplayedRowCount);
        Assert.Equal(1, result.CurrentRowCount);
        Assert.Equal(MemberReplayStatus.NoInitial, result.Replay.Status);
    }

    [Fact]
    public void CompareReplayedMasterVerifiesCanonicalSubstantiveRowsAndHashes()
    {
        var quote = CreateReplayQuote(new MemberLineageRow
        {
            Name = "Synthetic",
            MemberId = "123",
            Status = "Active",
            MemberRowId = "member-1",
            Comment = "current"
        });
        quote.Members.SetSheetRows(
            MemberData.MasterSheet,
            [
                new MemberRow
                {
                    Name = "Synthetic",
                    MemberId = "123",
                    Status = "Active",
                    MemberRowId = "member-1",
                    Comment = "current",
                    Computed = new JsonObject { ["transient"] = true }
                },
                new MemberRow()
            ]);

        var result = MemberLineageReplay.CompareReplayedMasterToCurrent(quote);

        Assert.Equal(MemberReplayComparisonStatus.Verified, result.Status);
        Assert.True(result.MatchesCurrent);
        Assert.Equal(result.ReplayedHash, result.CurrentHash);
        Assert.Equal(1, result.ReplayedRowCount);
        Assert.Equal(1, result.CurrentRowCount);
    }

    [Fact]
    public void CompareReplayedMasterReturnsMismatchAndDifferentHashesForChangedRows()
    {
        var quote = CreateReplayQuote(new MemberLineageRow
        {
            Name = "Initial",
            MemberRowId = "member-1"
        });
        quote.Members.SetSheetRows(
            MemberData.MasterSheet,
            [new MemberRow { Name = "Current", MemberRowId = "member-1" }]);

        var result = MemberLineageReplay.CompareReplayedMasterToCurrent(quote);

        Assert.Equal(MemberReplayComparisonStatus.Mismatch, result.Status);
        Assert.False(result.MatchesCurrent);
        Assert.NotEqual(result.ReplayedHash, result.CurrentHash);
    }

    [Fact]
    public void CompareReplayedMasterKeepsBoundaryStatusAndCountsReplayBlankRows()
    {
        var quote = CreateReplayQuote(new MemberLineageRow
        {
            Name = "Synthetic",
            MemberRowId = "member-1"
        });
        quote.Members.Lineage!.Changes.Add(ReplayEvent(
            "book-copy",
            MemberLineage.OperationMemberBookCopied));
        quote.Members.Lineage.Changes.Add(ReplayEvent(
            "row-added",
            MemberLineage.OperationRowAdded,
            rowId: "blank-row"));
        quote.Members.SetSheetRows(
            MemberData.MasterSheet,
            [new MemberRow { Name = "Synthetic", MemberRowId = "member-1" }]);

        var result = MemberLineageReplay.CompareReplayedMasterToCurrent(quote);

        Assert.Equal(MemberReplayComparisonStatus.Boundary, result.Status);
        Assert.True(result.MatchesCurrent);
        Assert.Equal(result.ReplayedHash, result.CurrentHash);
        Assert.Equal(2, result.ReplayedRowCount);
        Assert.Equal(1, result.CurrentRowCount);
    }

    [Fact]
    public void CompareReplayedMasterDoesNotMutateSnapshotEventsOrCurrentRows()
    {
        var quote = CreateReplayQuote(new MemberLineageRow
        {
            Name = "Initial",
            MemberRowId = "member-1"
        });
        var change = ReplayEvent(
            "cell",
            MemberLineage.OperationCellChange,
            rowId: "member-1",
            fieldName: "name",
            finalValue: JsonValue.Create("Current"));
        quote.Members.Lineage!.Changes.Add(change);
        quote.Members.SetSheetRows(
            MemberData.MasterSheet,
            [new MemberRow { Name = "Current", MemberRowId = "member-1" }]);

        var result = MemberLineageReplay.CompareReplayedMasterToCurrent(quote);

        Assert.Equal(MemberReplayComparisonStatus.Verified, result.Status);
        Assert.Equal("Initial", quote.Members.Lineage.InitialSnapshot!["rows"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("Current", quote.Members.GetSheetRows(MemberData.MasterSheet)[0].Name);
        Assert.Equal("Current", change["final_value"]!.GetValue<string>());
        Assert.Equal("Current", result.Replay.Rows[0].Name);
    }

    private static Quote CreateReplayQuote(params MemberLineageRow[] rows)
    {
        var lineage = MemberLineage.NewQuoteLineage();
        MemberLineage.CaptureInitialSnapshot(lineage, rows);
        var members = new MemberCensus { Lineage = lineage };
        members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Current" }]);
        return new Quote("Synthetic", members: members);
    }

    private static JsonObject ReplayEvent(
        string eventId,
        string operation,
        string? sheetName = null,
        string? rowId = null,
        string? fieldName = null,
        JsonNode? finalValue = null,
        string? decision = null,
        JsonObject? metadata = null)
    {
        return new JsonObject
        {
            ["event_id"] = eventId,
            ["operation"] = operation,
            ["sheet_name"] = sheetName,
            ["member_row_id"] = rowId,
            ["field_name"] = fieldName,
            ["final_value"] = finalValue?.DeepClone(),
            ["decision"] = decision,
            ["metadata"] = metadata?.DeepClone() ?? new JsonObject()
        };
    }
}
