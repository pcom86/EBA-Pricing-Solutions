#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using TenderTool.Domain.Orb;
using Xunit;

namespace TenderTool.Tests.Orb;

public sealed class OrbMasterDataTests
{
    [Fact]
    public void ExposesTypedFieldMetadataAndPreservesOptionOrdering()
    {
        var reference = new FakeReferenceData(
            [
                new("plain", "dropdown", "PLAIN_OPTIONS", "Synthetic", "Section", "Notes"),
                new("conditional", "conditional_dropdown", null, "Synthetic", "Section", "Notes"),
                new("free", "numeric_free", null, "Synthetic", "Section", "Notes")
            ],
            [new("PLAIN_OPTIONS", ["second", "first"])]);
        var data = new OrbMasterData(reference);

        Assert.Equal(reference.GetFields(), data.Fields);
        Assert.Equal(OrbFieldKind.Dropdown, data.Fields[0].FieldKind);
        Assert.Equal(OrbFieldKind.ConditionalDropdown, data.Fields[1].FieldKind);
        Assert.Equal(OrbFieldKind.NumericFree, data.Fields[2].FieldKind);
        Assert.Equal(["second", "first"], data.Options("plain"));
        Assert.False(data.IsNumericFree("plain"));
        Assert.True(data.IsNumericFree("free"));
    }

    [Fact]
    public void UnknownFieldsAndWrongKindsRetainPythonMessages()
    {
        var data = CreateData();

        var unknown = Assert.Throws<KeyNotFoundException>(() => data.Options("missing"));
        var wrongPlainKind = Assert.Throws<ArgumentException>(() => data.Options("conditional"));
        var wrongConditionalKind = Assert.Throws<ArgumentException>(() => data.ConditionalOptions("plain", "Multiple"));

        Assert.Equal("Unknown ORB field: 'missing'", unknown.Message);
        Assert.Equal(
            "Field 'conditional' is kind='conditional_dropdown', not a plain " +
            "dropdown -- call conditional_options() for conditional_dropdown " +
            "fields, or treat as a free-numeric spin box for numeric_free.",
            wrongPlainKind.Message);
        Assert.Equal(
            "Field 'plain' is kind='dropdown', not conditional_dropdown",
            wrongConditionalKind.Message);
    }

    [Fact]
    public void FieldAndGroupLookupsAreOrdinalEvenWithCaseInsensitiveCollections()
    {
        var data = new OrbMasterData(
            new FakeReferenceData(
                [new("plain", "dropdown", "plain_options", "", "", "")],
                [new("PLAIN_OPTIONS", ["synthetic"])]));

        var fieldException = Assert.Throws<KeyNotFoundException>(() => data.Options("PLAIN"));
        var groupException = Assert.Throws<KeyNotFoundException>(() => data.Options("plain"));

        Assert.Equal("Unknown ORB field: 'PLAIN'", fieldException.Message);
        Assert.Equal("Field 'plain' references undefined option group 'plain_options'", groupException.Message);
    }

    [Fact]
    public void ConditionalOptionsAreCaseSensitiveAndUseTheMatchingGroup()
    {
        var data = CreateData();

        Assert.Equal(["amount-a", "amount-b"], data.ConditionalOptions("conditional", "Rand Amount"));
        Assert.Equal(["multiple-a"], data.ConditionalOptions("conditional", "Multiple"));

        var nullValue = Assert.Throws<ArgumentException>(() => data.ConditionalOptions("conditional", null));
        var blankValue = Assert.Throws<ArgumentException>(() => data.ConditionalOptions("conditional", string.Empty));
        var differentCase = Assert.Throws<ArgumentException>(() => data.ConditionalOptions("conditional", "multiple"));

        Assert.Equal(
            "Unexpected rand_or_multiple value None; expected one of ['Rand Amount', 'Multiple']",
            nullValue.Message);
        Assert.Equal(
            "Unexpected rand_or_multiple value ''; expected one of ['Rand Amount', 'Multiple']",
            blankValue.Message);
        Assert.Equal(
            "Unexpected rand_or_multiple value 'multiple'; expected one of ['Rand Amount', 'Multiple']",
            differentCase.Message);
    }

    [Fact]
    public void UndefinedAndEmptyOptionGroupsHavePythonSpecificBehavior()
    {
        var data = new OrbMasterData(
            new FakeReferenceData(
                [
                    new("missing-group", "dropdown", "ABSENT", "", "", ""),
                    new("conditional", "conditional_dropdown", null, "", "", "")
                ],
                [new("RAND_AMOUNT_OPTIONS", [])]));

        var missingPlainGroup = Assert.Throws<KeyNotFoundException>(() => data.Options("missing-group"));
        var emptyConditionalGroup =
            Assert.Throws<InvalidOperationException>(() => data.ConditionalOptions("conditional", "Rand Amount"));

        Assert.Equal(
            "Field 'missing-group' references undefined option group 'ABSENT'",
            missingPlainGroup.Message);
        Assert.Equal(
            "Option group 'RAND_AMOUNT_OPTIONS' has zero entries populated -- this should " +
            "not happen (RAND_AMOUNT_OPTIONS/MULTIPLE_OPTIONS were populated " +
            "and verified as of 2026-10-02). Check orb_master.xlsx's " +
            "DropdownOptions!RAND_AMOUNT_OPTIONS column and re-run pyside6/tools/orb_to_parquet.py.",
            emptyConditionalGroup.Message);
    }

    private static OrbMasterData CreateData()
    {
        return new OrbMasterData(
            new FakeReferenceData(
                [
                    new("plain", "dropdown", "PLAIN_OPTIONS", "", "", ""),
                    new("conditional", "conditional_dropdown", null, "", "", ""),
                    new("free", "numeric_free", null, "", "", "")
                ],
                [
                    new("PLAIN_OPTIONS", []),
                    new("RAND_AMOUNT_OPTIONS", ["amount-a", "amount-b"]),
                    new("MULTIPLE_OPTIONS", ["multiple-a"])
                ]));
    }

    private sealed class FakeReferenceData : IOrbMasterReferenceData
    {
        private readonly IReadOnlyList<OrbFieldInfo> _fields;
        private readonly IReadOnlyList<OrbOptionGroup> _groups;

        public FakeReferenceData(
            IReadOnlyList<OrbFieldInfo> fields,
            IReadOnlyList<OrbOptionGroup> groups)
        {
            _fields = fields;
            _groups = groups;
        }

        public IReadOnlyList<OrbFieldInfo> GetFields() => _fields;

        public IReadOnlyList<OrbOptionGroup> GetOptionGroups() => _groups;
    }
}
