#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using Xunit;

namespace TenderTool.Tests.Core;

public sealed class MemberLineageTests
{
    [Fact]
    public void IdsUsePythonPrefixesAndUtcTextHasSecondPrecision()
    {
        Assert.StartsWith("dataset_", MemberLineage.NewSourceDatasetId(), StringComparison.Ordinal);
        Assert.StartsWith("quote_dataset_", MemberLineage.NewQuoteDatasetId(), StringComparison.Ordinal);
        Assert.StartsWith("member_row_", MemberLineage.NewMemberRowId(), StringComparison.Ordinal);
        Assert.StartsWith("event_", MemberLineage.NewEventId(), StringComparison.Ordinal);
        Assert.StartsWith("_", MemberLineage.NewId("  "));
        Assert.StartsWith("id_", MemberLineage.NewId(null), StringComparison.Ordinal);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\+00:00$", MemberLineage.UtcNowText());
    }

    [Fact]
    public void IdentityAllocationPreservesExistingValuesAndSkipsBlankRows()
    {
        var blank = new MemberLineageRow();
        var existing = new MemberLineageRow
        {
            Name = "Synthetic",
            MemberRowId = "  stable_id  ",
            RowOrigin = "kept",
            SourceRowNumber = 22,
            ParentMemberRowId = "existing_parent"
        };
        var created = new MemberLineageRow { Name = "Synthetic" };

        Assert.False(MemberLineage.SubstantiveRow(null));
        Assert.False(MemberLineage.SubstantiveRow(blank));
        Assert.True(MemberLineage.SubstantiveRow(existing));
        Assert.True(MemberLineage.SubstantiveRow(new object()));
        Assert.Null(MemberLineage.EnsureMemberIdentity(blank, "invalid"));
        Assert.Equal("  stable_id  ", MemberLineage.EnsureMemberIdentity(
            existing,
            MemberLineage.RowOriginCsvImport,
            sourceRowNumber: 8,
            parentMemberRowId: "new_parent"));
        Assert.Equal("kept", existing.RowOrigin);
        Assert.Equal(22, existing.SourceRowNumber);
        Assert.Equal("existing_parent", existing.ParentMemberRowId);

        var allocated = MemberLineage.EnsureMemberIdentities(
            [blank, created],
            MemberLineage.RowOriginManualEntry,
            sourceRowStart: 5);

        Assert.Equal(1, allocated);
        Assert.Matches(@"^member_row_[0-9a-f]{32}$", created.MemberRowId);
        Assert.Equal(MemberLineage.RowOriginManualEntry, created.RowOrigin);
        Assert.Equal(6, created.SourceRowNumber);
    }

    [Fact]
    public void IdentityValidationAndConditionalAssignmentsMatchPython()
    {
        var row = new MemberLineageRow { Name = "Synthetic" };

        var exception = Assert.Throws<ArgumentException>(
            () => MemberLineage.EnsureMemberIdentity(row, "unrecognized"));

        Assert.Equal("Unsupported member row origin: 'unrecognized'", exception.Message);
        Assert.Equal(string.Empty, row.MemberRowId);
        Assert.Equal(string.Empty, row.RowOrigin);

        Assert.Equal(
            "member_row",
            MemberLineage.EnsureMemberIdentity(
                new MemberLineageRow { Name = "Synthetic", MemberRowId = "member_row" },
                MemberLineage.RowOriginQuoteCopy,
                sourceRowNumber: 4,
                parentMemberRowId: " parent "));
    }

    [Fact]
    public void BooleanSourceRowNumberRaisesAfterIdentityAndOriginAreAssigned()
    {
        var row = new MemberLineageRow { Name = "Synthetic" };

        var exception = Assert.Throws<ArgumentException>(
            () => MemberLineage.EnsureMemberIdentity(
                row,
                MemberLineage.RowOriginCsvImport,
                sourceRowNumber: true));

        Assert.Equal("source_row_number must be an integer or None", exception.Message);
        Assert.StartsWith("member_row_", row.MemberRowId, StringComparison.Ordinal);
        Assert.Equal(MemberLineage.RowOriginCsvImport, row.RowOrigin);
        Assert.Null(row.SourceRowNumber);
    }

    [Fact]
    public void InvalidSourceRowTextUsesPythonConversionMessageAfterMutation()
    {
        var row = new MemberLineageRow { Name = "Synthetic" };

        var exception = Assert.Throws<ArgumentException>(
            () => MemberLineage.EnsureMemberIdentity(
                row,
                MemberLineage.RowOriginCsvImport,
                sourceRowNumber: "x"));

        Assert.Equal("invalid literal for int() with base 10: 'x'", exception.Message);
        Assert.StartsWith("member_row_", row.MemberRowId, StringComparison.Ordinal);
        Assert.Equal(MemberLineage.RowOriginCsvImport, row.RowOrigin);
    }

    [Fact]
    public void LargeSourceRowNumberIsPreserved()
    {
        var row = new MemberLineageRow { Name = "Synthetic" };

        MemberLineage.EnsureMemberIdentity(
            row,
            MemberLineage.RowOriginCsvImport,
            sourceRowNumber: 2147483648L);

        Assert.Equal(2147483648L, row.SourceRowNumber);
    }

    [Fact]
    public void UnderscoreSeparatedSourceRowNumberMatchesPythonInt()
    {
        var row = new MemberLineageRow { Name = "Synthetic" };

        MemberLineage.EnsureMemberIdentity(
            row,
            MemberLineage.RowOriginCsvImport,
            sourceRowNumber: "1_0");

        Assert.Equal(10, row.SourceRowNumber);
    }

    [Fact]
    public void QuoteLineageUsesPythonFallbacksAndDefaults()
    {
        var lineage = MemberLineage.NewQuoteLineage(
            sourceDatasetId: "",
            quoteDatasetId: null,
            derivedFromDatasetId: "",
            lineageStatus: null);

        Assert.StartsWith("dataset_", lineage.SourceDatasetId, StringComparison.Ordinal);
        Assert.StartsWith("quote_dataset_", lineage.QuoteDatasetId, StringComparison.Ordinal);
        Assert.Equal(string.Empty, lineage.DerivedFromDatasetId);
        Assert.Equal("None", lineage.LineageStatus);
        Assert.Equal(1, lineage.SchemaVersion);
        Assert.Null(lineage.InitialSnapshot);
        Assert.Empty(lineage.Changes);
        Assert.Null(lineage.FinalSnapshot);

        var specified = MemberLineage.NewQuoteLineage("source", "quote", "parent", "paused");
        Assert.Equal("source", specified.SourceDatasetId);
        Assert.Equal("quote", specified.QuoteDatasetId);
        Assert.Equal("parent", specified.DerivedFromDatasetId);
        Assert.Equal("paused", specified.LineageStatus);
    }

    [Fact]
    public void CanonicalRowsExcludeBlankAndComputedValuesAndPreserveRowOrder()
    {
        var first = new MemberLineageRow { Name = "First", Salary = 1000.0 };
        var second = new MemberLineageRow { Name = "Second", Salary = 2000.0 };
        var blank = new MemberLineageRow { Computed = new JsonObject { ["x"] = 1 } };
        var canonical = MemberLineage.CanonicalMemberRows([first, blank, second]);

        Assert.Equal(2, canonical.Count);
        Assert.Equal("First", canonical[0].Name);
        Assert.Equal("Second", canonical[1].Name);
        Assert.DoesNotContain("computed", canonical[0].ToString()!, StringComparison.Ordinal);
        Assert.Equal(
            "4f53cda18c2baa0c0354bb5f9a3ecbe5ed12ab4d8e11ba873c2f11161202b945",
            MemberLineage.HashMemberRows([blank]));

        var initialHash = MemberLineage.HashMemberRows([first, second]);
        first.Computed["transient"] = new JsonObject { ["value"] = "changed" };
        Assert.Equal(initialHash, MemberLineage.HashMemberRows([first, second]));
        Assert.NotEqual(initialHash, MemberLineage.HashMemberRows([second, first]));
    }

    [Fact]
    public void CanonicalValueSortsObjectsAndMapsNanToNull()
    {
        var input = new JsonObject
        {
            ["z"] = new JsonArray(2, 1),
            ["a"] = JsonValue.Create(double.NaN)
        };

        var canonical = MemberLineage.CanonicalValue(input);

        Assert.Equal("{\"a\":null,\"z\":[2,1]}", canonical!.ToJsonString());
    }

    [Fact]
    public void CanonicalValueSortsSupplementaryUnicodeKeysLikePython()
    {
        const string privateUseKey = "\uE000";
        const string supplementaryKey = "\U00010000";
        var input = new JsonObject
        {
            [supplementaryKey] = JsonValue.Create("supplementary"),
            [privateUseKey] = JsonValue.Create("private")
        };

        var canonical = MemberLineage.CanonicalValue(input)!.AsObject();
        var keys = new List<string>();
        foreach (var pair in canonical)
        {
            keys.Add(pair.Key);
        }

        Assert.Equal(new[] { privateUseKey, supplementaryKey }, keys);
    }

    [Fact]
    public void InitialSnapshotCapturesRowsAndVerifiesItsCanonicalHash()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");
        var row = new MemberLineageRow { Name = "Original", Salary = 1000 };
        var blank = new MemberLineageRow();

        var snapshot = MemberLineage.CaptureInitialSnapshot(
            lineage,
            [row, blank],
            sourceName: "members.csv",
            sourceType: "csv");

        Assert.Equal("source", snapshot["source_dataset_id"]!.GetValue<string>());
        Assert.Equal("members.csv", snapshot["source_name"]!.GetValue<string>());
        Assert.Equal("csv", snapshot["source_type"]!.GetValue<string>());
        Assert.Equal(1, snapshot["initial_row_count"]!.GetValue<int>());
        Assert.Equal(
            MemberLineage.HashMemberRows([row, blank]),
            snapshot["initial_hash"]!.GetValue<string>());
        Assert.Equal(
            "Original",
            snapshot["rows"]!.AsArray()[0]!["name"]!.GetValue<string>());
        Assert.True(MemberLineage.VerifyInitialSnapshot(lineage));

        row.Name = "Edited";
        Assert.Equal(
            "Original",
            snapshot["rows"]!.AsArray()[0]!["name"]!.GetValue<string>());
        var returnedRows = MemberLineage.InitialSnapshotRows(lineage);
        returnedRows[0]!["name"] = "Changed copy";
        Assert.True(MemberLineage.VerifyInitialSnapshot(lineage));

        var duplicate = Assert.Throws<InvalidOperationException>(
            () => MemberLineage.CaptureInitialSnapshot(lineage, [row]));
        Assert.Equal(
            "Initial Member Data has already been captured for this quote lineage.",
            duplicate.Message);

        snapshot["rows"]!.AsArray()[0]!["name"] = "Tampered";
        Assert.False(MemberLineage.VerifyInitialSnapshot(lineage));
    }

    [Fact]
    public void InitialSnapshotRowsAreEmptyBeforeCapture()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");

        Assert.Empty(MemberLineage.InitialSnapshotRows(lineage));
        Assert.False(MemberLineage.VerifyInitialSnapshot(lineage));
    }

    [Fact]
    public void ChangeEventsPreservePayloadOrderNormalizationAndCopyIsolation()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");
        var metadata = new JsonObject
        {
            ["nested"] = new JsonArray(1, 2)
        };
        var item = MemberLineage.AppendChangeEvent(
            lineage,
            " Member Data ",
            " row_1 ",
            " salary ",
            new JsonObject { ["b"] = 2, ["a"] = 1 },
            new JsonObject { ["a"] = 2, ["b"] = 2 },
            options: new MemberChangeEventOptions
            {
                ChangeSource = 7,
                SuggestionSource = 5,
                RuleVersion = 2d,
                Confidence = 0.75d,
                EventMetadata = metadata
            })!;

        var keys = new List<string>();
        foreach (var pair in item)
        {
            keys.Add(pair.Key);
        }

        Assert.Equal(
            [
                "event_id", "schema_version", "quote_dataset_id", "source_dataset_id",
                "sheet_name", "member_row_id", "field_name", "operation",
                "previous_value", "suggested_value", "final_value", "decision",
                "change_source", "suggestion_source", "rule_version", "model_version",
                "confidence", "changed_at", "metadata"
            ],
            keys);
        Assert.Equal("Member Data", item["sheet_name"]!.GetValue<string>());
        Assert.Equal("row_1", item["member_row_id"]!.GetValue<string>());
        Assert.Equal("salary", item["field_name"]!.GetValue<string>());
        Assert.Equal("cell_change", item["operation"]!.GetValue<string>());
        Assert.Equal("manual_change", item["decision"]!.GetValue<string>());
        Assert.Equal("7", item["change_source"]!.GetValue<string>());
        Assert.Equal("5", item["suggestion_source"]!.GetValue<string>());
        Assert.Equal("2.0", item["rule_version"]!.GetValue<string>());
        Assert.Equal(0.75d, item["confidence"]!.GetValue<double>());

        item["metadata"]!.AsObject()["nested"]!.AsArray()[0] = 9;
        metadata["nested"]!.AsArray()[0] = 8;
        Assert.Equal(
            1,
            lineage.Changes[0]["metadata"]!["nested"]!.AsArray()[0]!.GetValue<int>());

        var noOp = MemberLineage.AppendChangeEvent(
            lineage,
            "Member Data",
            "row_1",
            "salary",
            new JsonObject { ["b"] = 2, ["a"] = 1 },
            new JsonObject { ["a"] = 1, ["b"] = 2 });
        Assert.Null(noOp);
        Assert.Single(lineage.Changes);
    }

    [Fact]
    public void ChangeEventsUsePythonBooleanNumericEqualityForNoOps()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");

        var item = MemberLineage.AppendChangeEvent(
            lineage,
            "Member Data",
            "row_1",
            "salary",
            JsonValue.Create(true),
            JsonValue.Create(1));

        Assert.Null(item);
        Assert.Empty(lineage.Changes);
    }

    [Fact]
    public void ChangeEventIdentityErrorsAreCheckedInPythonOrder()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");

        var missingRow = Assert.Throws<ArgumentException>(() =>
            MemberLineage.AppendChangeEvent(lineage, "", "", "", null, JsonValue.Create(1)));
        var missingField = Assert.Throws<ArgumentException>(() =>
            MemberLineage.AppendChangeEvent(lineage, "", "row", "", null, JsonValue.Create(1)));
        var missingSheet = Assert.Throws<ArgumentException>(() =>
            MemberLineage.AppendChangeEvent(lineage, "", "row", "field", null, JsonValue.Create(1)));

        Assert.Equal("A stable member_row_id is required for a change event.", missingRow.Message);
        Assert.Equal("field_name is required for a cell change event.", missingField.Message);
        Assert.Equal("sheet_name is required for a change event.", missingSheet.Message);
        Assert.Empty(lineage.Changes);
    }

    [Fact]
    public void StructuralEventsDeduplicateRowsAndAllowMetadataOverrides()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");
        var item = MemberLineage.AppendStructuralEvent(
            lineage,
            MemberLineage.OperationRowRemoved,
            sheetName: "Member Data",
            memberRowId: " row_9 ",
            rowOrigin: 3,
            affectedMemberRowIds: ["a", " a ", "", null!, "b", "row_9"],
            metadata: new JsonObject
            {
                ["row_origin"] = "override",
                ["extra"] = 1
            });

        var affectedIds = new List<string>();
        foreach (var id in item["metadata"]!["affected_member_row_ids"]!.AsArray())
        {
            affectedIds.Add(id!.GetValue<string>());
        }

        Assert.Equal(["a", "b", "row_9"], affectedIds);
        Assert.Equal(
            "override",
            item["metadata"]!["row_origin"]!.GetValue<string>());
        Assert.Equal(1, item["metadata"]!["extra"]!.GetValue<int>());
        Assert.Equal("row_9", item["member_row_id"]!.GetValue<string>());

        var invalid = Assert.Throws<ArgumentException>(
            () => MemberLineage.AppendStructuralEvent(lineage, "cell_change"));
        Assert.Equal("Unsupported structural operation: 'cell_change'", invalid.Message);
        Assert.Single(lineage.Changes);
    }

    [Fact]
    public void SuggestionDecisionEventsPreserveValuesAndRecordRejectedNoOps()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");
        var item = MemberLineage.AppendSuggestionDecisionEvent(
            lineage,
            " Member Data ",
            " row_1 ",
            " gender ",
            JsonValue.Create("m"),
            JsonValue.Create("M"),
            JsonValue.Create("m"),
            new SuggestionDecisionEventOptions
            {
                Decision = MemberLineage.DecisionRejected,
                SuggestionSource = "rules",
                RuleVersion = 2,
                Reason = "not applicable",
                Confidence = "0.75"
            });

        Assert.Equal("suggestion_decision", item["operation"]!.GetValue<string>());
        Assert.Equal("Member Data", item["sheet_name"]!.GetValue<string>());
        Assert.Equal("row_1", item["member_row_id"]!.GetValue<string>());
        Assert.Equal("gender", item["field_name"]!.GetValue<string>());
        Assert.Equal("rejected", item["decision"]!.GetValue<string>());
        Assert.Equal("suggested_fix", item["change_source"]!.GetValue<string>());
        Assert.Equal("rules", item["suggestion_source"]!.GetValue<string>());
        Assert.Equal("2", item["rule_version"]!.GetValue<string>());
        Assert.Equal("not applicable", item["metadata"]!["reason"]!.GetValue<string>());
        Assert.Equal(0.75d, item["confidence"]!.GetValue<double>());
        Assert.Single(lineage.Changes);

        var invalidDecision = Assert.Throws<ArgumentException>(() =>
            MemberLineage.AppendSuggestionDecisionEvent(
                lineage,
                "",
                "",
                "",
                null,
                null,
                null,
                new SuggestionDecisionEventOptions { Decision = "maybe" }));
        Assert.Equal("Unsupported suggestion decision: 'maybe'", invalidDecision.Message);
        Assert.Single(lineage.Changes);
    }

    [Fact]
    public void ChangeEventsAreCopiedAndVerifiedAgainstTheirOperationShapes()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendChangeEvent(
            lineage,
            "Member Data",
            "row_1",
            "salary",
            JsonValue.Create(1000d),
            JsonValue.Create(2000d));
        MemberLineage.AppendSuggestionDecisionEvent(
            lineage,
            "Member Data",
            "row_1",
            "gender",
            JsonValue.Create("m"),
            JsonValue.Create("M"),
            JsonValue.Create("M"));
        MemberLineage.AppendStructuralEvent(
            lineage,
            MemberLineage.OperationRowAdded,
            sheetName: "Member Data",
            memberRowId: "row_2");
        MemberLineage.AppendStructuralEvent(
            lineage,
            MemberLineage.OperationSheetImported,
            sheetName: "Member Data",
            affectedMemberRowIds: ["row_1", "row_2"]);
        MemberLineage.AppendStructuralEvent(
            lineage,
            MemberLineage.OperationSheetDerived,
            sheetName: "Member Data - GLA",
            sourceSheet: "Member Data");
        MemberLineage.AppendStructuralEvent(
            lineage,
            MemberLineage.OperationMemberBookCopied,
            sourceQuoteDatasetId: "source-quote");

        Assert.True(MemberLineage.VerifyChangeEvents(lineage));
        Assert.Equal(6, MemberLineage.ChangeEventCount(lineage));

        var events = MemberLineage.ChangeEvents(lineage);
        events[0]!["metadata"] = new JsonObject { ["tampered"] = true };
        Assert.Null(lineage.Changes[0]["metadata"]!["tampered"]);

        var missingKey = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendChangeEvent(
            missingKey, "Member Data", "row", "field", null, JsonValue.Create(1));
        var missingEvent = missingKey.Changes[0];
        missingEvent.Remove("changed_at");
        Assert.False(MemberLineage.VerifyChangeEvents(missingKey));

        var wrongType = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendChangeEvent(
            wrongType, "Member Data", "row", "field", null, JsonValue.Create(1));
        var wrongTypeEvent = wrongType.Changes[0];
        wrongTypeEvent["metadata"] = JsonValue.Create("not a dictionary");
        Assert.False(MemberLineage.VerifyChangeEvents(wrongType));

        var duplicateId = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendChangeEvent(
            duplicateId, "Member Data", "row", "field", null, JsonValue.Create(1));
        MemberLineage.AppendChangeEvent(
            duplicateId, "Member Data", "row", "other", null, JsonValue.Create(1));
        duplicateId.Changes[1]["event_id"] = duplicateId.Changes[0]["event_id"]!.DeepClone();
        Assert.False(MemberLineage.VerifyChangeEvents(duplicateId));

        var unknownOperation = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendChangeEvent(
            unknownOperation, "Member Data", "row", "field", null, JsonValue.Create(1));
        var unknown = unknownOperation.Changes[0];
        unknown["operation"] = JsonValue.Create("unknown_operation");
        Assert.False(MemberLineage.VerifyChangeEvents(unknownOperation));
    }

    [Fact]
    public void ChangeEventVerifierRejectsInvalidStructuralShapesAndTypes()
    {
        var invalidRow = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendStructuralEvent(
            invalidRow,
            MemberLineage.OperationRowRemoved,
            sheetName: "Member Data",
            memberRowId: "row");
        var rowEvent = invalidRow.Changes[0];
        rowEvent["field_name"] = JsonValue.Create(false);
        Assert.False(MemberLineage.VerifyChangeEvents(invalidRow));

        var invalidAffectedRows = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendStructuralEvent(
            invalidAffectedRows,
            MemberLineage.OperationSheetCleared,
            sheetName: "Member Data");
        var sheetEvent = invalidAffectedRows.Changes[0];
        sheetEvent["metadata"]!["affected_member_row_ids"] = new JsonArray("row", "row");
        Assert.False(MemberLineage.VerifyChangeEvents(invalidAffectedRows));

        var unhashableAffectedRow = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendStructuralEvent(
            unhashableAffectedRow,
            MemberLineage.OperationSheetCleared,
            sheetName: "Member Data");
        unhashableAffectedRow.Changes[0]["metadata"]!["affected_member_row_ids"] =
            new JsonArray(new JsonArray("row"));
        Assert.False(MemberLineage.VerifyChangeEvents(unhashableAffectedRow));

        var missingDerivedSource = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendStructuralEvent(
            missingDerivedSource,
            MemberLineage.OperationSheetDerived,
            sheetName: "Member Data - GLA");
        Assert.False(MemberLineage.VerifyChangeEvents(missingDerivedSource));

        var missingCopySource = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendStructuralEvent(
            missingCopySource,
            MemberLineage.OperationMemberBookCopied);
        Assert.False(MemberLineage.VerifyChangeEvents(missingCopySource));

        var changedDataset = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.AppendChangeEvent(
            changedDataset, "Member Data", "row", "field", null, JsonValue.Create(1));
        var changedDatasetEvent = changedDataset.Changes[0];
        changedDatasetEvent["source_dataset_id"] = JsonValue.Create("other");
        Assert.False(MemberLineage.VerifyChangeEvents(changedDataset));
    }

    [Fact]
    public void PersistedLineageVerifierUsesPythonEqualityForDatasetIdentifiers()
    {
        var persistedEvent = new JsonObject
        {
            ["event_id"] = JsonValue.Create("event_1"),
            ["quote_dataset_id"] = JsonValue.Create(7),
            ["source_dataset_id"] = JsonValue.Create(9),
            ["operation"] = JsonValue.Create(MemberLineage.OperationCellChange),
            ["changed_at"] = JsonValue.Create("2026-03-01T00:00:00+00:00"),
            ["sheet_name"] = JsonValue.Create("Member Data"),
            ["member_row_id"] = JsonValue.Create("row_1"),
            ["field_name"] = JsonValue.Create("salary"),
            ["metadata"] = new JsonObject()
        };
        var persistedLineage = new JsonObject
        {
            ["quote_dataset_id"] = JsonValue.Create(7),
            ["source_dataset_id"] = JsonValue.Create(9),
            ["changes"] = new JsonArray(persistedEvent)
        };

        Assert.True(MemberLineage.VerifyChangeEvents(persistedLineage));
        persistedEvent["quote_dataset_id"] = JsonValue.Create(8);
        Assert.False(MemberLineage.VerifyChangeEvents(persistedLineage));
    }

    [Fact]
    public void MemberBookHashesMatchPythonGoldenAndExcludeBlankPadding()
    {
        var memberBook = new Dictionary<string, IEnumerable<MemberLineageRow?>>
        {
            ["Member Data - GLA"] =
            [
                new MemberLineageRow
                {
                    Name = "Bea",
                    MemberId = "id-2",
                    Dob = "1991-04-05",
                    Salary = 0.1d,
                    GlaCat = 1000,
                    MemberRowId = "row-2"
                }
            ],
            ["Member Data"] =
            [
                new MemberLineageRow
                {
                    Name = "Ada",
                    Dob = "1980-01-02",
                    Salary = 1234.5d,
                    Gender = string.Empty,
                    MemberRowId = "row-1"
                },
                new MemberLineageRow()
            ]
        };

        var hashes = MemberLineage.MemberBookSheetHashes(memberBook);
        var counts = MemberLineage.MemberBookSheetRowCounts(memberBook);
        var canonical = MemberLineage.CanonicalMemberBook(memberBook);

        Assert.Equal(
            ["Member Data", "Member Data - GLA"],
            new List<string>(canonical.Select(pair => pair.Key)));
        Assert.Equal(1, counts["Member Data"]!.GetValue<int>());
        Assert.Equal(1, counts["Member Data - GLA"]!.GetValue<int>());
        Assert.Equal(
            "433f1b1522fa2e55b81a27a6597ce94f1cc57b705ee6ed37437430ef690f5d9c",
            hashes["Member Data"]!.GetValue<string>());
        Assert.Equal(
            "d96b4a7a6e175610e851a7c19fdba441934085a17487642e870bd2251a587e50",
            hashes["Member Data - GLA"]!.GetValue<string>());
        Assert.Equal(2, MemberLineage.MemberBookSheetRowCounts(memberBook)
            .Sum(pair => pair.Value!.GetValue<int>()));
        Assert.Equal(
            "4ce2ebc1a70a697e313558681bce45630593649034222d9e3f2af99dc1b2a4bd",
            MemberLineage.HashMemberBook(memberBook));
    }

    [Fact]
    public void FinalSnapshotStoresDefensiveCopyAndRejectsDuplicateCapture()
    {
        var lineage = MemberLineage.NewQuoteLineage("source", "quote");
        var memberBook = new Dictionary<string, IEnumerable<MemberLineageRow?>>
        {
            ["Member Data"] = [new MemberLineageRow { Name = "Ada", Salary = 1234.5d }]
        };

        var snapshot = MemberLineage.CaptureFinalSnapshot(
            lineage,
            memberBook,
            captureReason: "verified save");

        Assert.Equal("quote", snapshot["quote_dataset_id"]!.GetValue<string>());
        Assert.Equal("source", snapshot["source_dataset_id"]!.GetValue<string>());
        Assert.Equal("verified save", snapshot["capture_reason"]!.GetValue<string>());
        Assert.Matches(
            @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\+00:00$",
            snapshot["captured_at"]!.GetValue<string>());
        Assert.Equal(
            MemberLineage.HashMemberBook(memberBook),
            snapshot["member_book_hash"]!.GetValue<string>());
        Assert.Equal(1, snapshot["total_row_count"]!.GetValue<int>());

        snapshot["sheet_hashes"]!["Member Data"] = JsonValue.Create("modified");
        Assert.NotEqual(
            "modified",
            lineage.FinalSnapshot!["sheet_hashes"]!["Member Data"]!.GetValue<string>());
        Assert.Throws<InvalidOperationException>(
            () => MemberLineage.CaptureFinalSnapshot(lineage, memberBook));
    }

    [Fact]
    public void FinalSnapshotVerificationChecksEveryStoredHashAndCount()
    {
        var memberBook = new Dictionary<string, IEnumerable<MemberLineageRow?>>
        {
            ["Member Data"] = [new MemberLineageRow { Name = "Ada", Salary = 1234.5d }],
            ["Member Data - GLA"] = [new MemberLineageRow { Name = "Bea", GlaCat = 1000 }]
        };
        QuoteLineage CapturedLineage()
        {
            var value = MemberLineage.NewQuoteLineage("source", "quote");
            MemberLineage.CaptureFinalSnapshot(value, memberBook);
            return value;
        }

        Assert.False(MemberLineage.VerifyFinalSnapshot(
            MemberLineage.NewQuoteLineage("source", "quote"),
            memberBook));

        var invalidShape = MemberLineage.NewQuoteLineage("source", "quote");
        invalidShape.FinalSnapshot = JsonValue.Create("not a snapshot");
        Assert.False(MemberLineage.VerifyFinalSnapshot(invalidShape, memberBook));

        var valid = CapturedLineage();
        Assert.True(MemberLineage.VerifyFinalSnapshot(valid, memberBook));

        var quoteIdChanged = CapturedLineage();
        quoteIdChanged.FinalSnapshot!["quote_dataset_id"] = JsonValue.Create("other");
        Assert.False(MemberLineage.VerifyFinalSnapshot(quoteIdChanged, memberBook));

        var sourceIdChanged = CapturedLineage();
        sourceIdChanged.FinalSnapshot!["source_dataset_id"] = JsonValue.Create("other");
        Assert.False(MemberLineage.VerifyFinalSnapshot(sourceIdChanged, memberBook));

        var bookHashChanged = CapturedLineage();
        bookHashChanged.FinalSnapshot!["member_book_hash"] = JsonValue.Create("other");
        Assert.False(MemberLineage.VerifyFinalSnapshot(bookHashChanged, memberBook));

        var sheetHashChanged = CapturedLineage();
        sheetHashChanged.FinalSnapshot!["sheet_hashes"]!["Member Data"] =
            JsonValue.Create("other");
        Assert.False(MemberLineage.VerifyFinalSnapshot(sheetHashChanged, memberBook));

        var rowCountChanged = CapturedLineage();
        rowCountChanged.FinalSnapshot!["sheet_row_counts"]!["Member Data"] =
            JsonValue.Create(9);
        Assert.False(MemberLineage.VerifyFinalSnapshot(rowCountChanged, memberBook));

        var totalCountChanged = CapturedLineage();
        totalCountChanged.FinalSnapshot!["total_row_count"] = JsonValue.Create(9);
        Assert.False(MemberLineage.VerifyFinalSnapshot(totalCountChanged, memberBook));

        var memberBookChanged = CapturedLineage();
        memberBook["Member Data"] =
            [new MemberLineageRow { Name = "Edited", Salary = 1234.5d }];
        Assert.False(MemberLineage.VerifyFinalSnapshot(memberBookChanged, memberBook));
    }

    [Fact]
    public void EnsureQuoteLineageAppliesDefaultsAndPreservesExistingState()
    {
        var missing = MemberLineage.EnsureQuoteLineage(null);
        Assert.Matches(@"^dataset_[0-9a-f]{32}$", missing.SourceDatasetId);
        Assert.Matches(@"^quote_dataset_[0-9a-f]{32}$", missing.QuoteDatasetId);
        Assert.Equal(1, missing.SchemaVersion);
        Assert.Equal("active", missing.LineageStatus);
        Assert.Matches(
            @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\+00:00$",
            missing.CreatedAt);
        Assert.Null(missing.InitialSnapshot);
        Assert.Empty(missing.Changes);
        Assert.Null(missing.FinalSnapshot);

        var incomplete = new QuoteLineage
        {
            SchemaVersion = 0,
            SourceDatasetId = string.Empty,
            QuoteDatasetId = string.Empty,
            LineageStatus = null,
            CreatedAt = string.Empty,
            InitialSnapshot = new JsonObject { ["kept"] = true },
            FinalSnapshot = new JsonObject { ["kept"] = true }
        };
        incomplete.Changes.Add(new JsonObject { ["event_id"] = "kept" });
        var ensured = MemberLineage.EnsureQuoteLineage(incomplete);

        Assert.NotSame(incomplete, ensured);
        Assert.Matches(@"^dataset_[0-9a-f]{32}$", ensured.SourceDatasetId);
        Assert.Matches(@"^quote_dataset_[0-9a-f]{32}$", ensured.QuoteDatasetId);
        Assert.Equal(1, ensured.SchemaVersion);
        Assert.Null(ensured.LineageStatus);
        Assert.Equal(string.Empty, ensured.CreatedAt);
        Assert.NotSame(incomplete.InitialSnapshot, ensured.InitialSnapshot);
        Assert.NotSame(incomplete.FinalSnapshot, ensured.FinalSnapshot);
        Assert.NotSame(incomplete.Changes[0], ensured.Changes[0]);

        var populated = MemberLineage.NewQuoteLineage("source", "quote");
        Assert.Same(populated, MemberLineage.EnsureQuoteLineage(populated));
    }

    [Fact]
    public void BranchQuoteLineageRetainsSourceProvenanceAndStartsFresh()
    {
        var source = MemberLineage.NewQuoteLineage("source", "parent-quote");
        source.FinalSnapshot = new JsonObject { ["ignored"] = true };

        var branch = MemberLineage.BranchQuoteLineage(source);
        Assert.Equal("source", branch.SourceDatasetId);
        Assert.Equal("parent-quote", branch.DerivedFromDatasetId);
        Assert.NotEqual("parent-quote", branch.QuoteDatasetId);
        Assert.Equal("active", branch.LineageStatus);
        Assert.Null(branch.InitialSnapshot);
        Assert.Empty(branch.Changes);
        Assert.Null(branch.FinalSnapshot);

        var emptySource = MemberLineage.BranchQuoteLineage(new QuoteLineage
        {
            SourceDatasetId = string.Empty,
            QuoteDatasetId = string.Empty,
            CreatedAt = string.Empty
        });
        Assert.Matches(@"^dataset_[0-9a-f]{32}$", emptySource.SourceDatasetId);
        Assert.Equal(string.Empty, emptySource.DerivedFromDatasetId);

        var noSource = MemberLineage.BranchQuoteLineage(null);
        Assert.Matches(@"^dataset_[0-9a-f]{32}$", noSource.SourceDatasetId);
        Assert.Null(noSource.DerivedFromDatasetId);
    }

    [Fact]
    public void ExistingMemberCensusReferencesRemainCopyable()
    {
        var census = new MemberCensus(["synthetic-member"]);

        var copy = census.Copy();

        Assert.Equal(["synthetic-member"], census.MemberReferences);
        Assert.Equal(census.MemberReferences, copy.MemberReferences);
        Assert.NotSame(census.MemberReferences, copy.MemberReferences);
    }
}
