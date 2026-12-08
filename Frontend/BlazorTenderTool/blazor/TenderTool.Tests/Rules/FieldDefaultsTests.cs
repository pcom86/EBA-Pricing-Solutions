#nullable enable

using System.Numerics;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Rules;

public sealed class FieldDefaultsTests
{
    [Fact]
    public void DefaultUsesExactKeysFirstMatchAndVariantRules()
    {
        var data = new FakeFieldDefaults(
        [
            new("SYN", "field", null, "11", "num"),
            new("SYN", "field", null, "12", "num"),
            new("SYN", "field", "", "21", "num"),
            new("SYN", "field", "variant-a", "31", "num"),
            new("SYN", "other", null, "41", "num"),
            new("OTHER", "field", null, "51", "num")
        ]);
        var defaults = new FieldDefaults(data);

        Assert.Equal(
            new BigInteger(11),
            defaults.Default("SYN", "field")?.IntegerValue);
        Assert.Equal(
            new BigInteger(21),
            defaults.Default("SYN", "field", "")?.IntegerValue);
        Assert.Equal(
            new BigInteger(31),
            defaults.Default("SYN", "field", "variant-a")?.IntegerValue);
        Assert.Null(defaults.Default("SYN", "field", "missing"));
        Assert.Null(defaults.Default("syn", "field"));
        Assert.Null(defaults.Default("SYN", "FIELD"));
        Assert.Null(defaults.Default(null, "field"));
        Assert.Null(defaults.Default("SYN", null));
    }

    [Fact]
    public void MissingRowsAreDistinctFromMatchedNullTextValues()
    {
        var defaults = new FieldDefaults(new FakeFieldDefaults(
        [
            new("SYN", "null-text", null, null, "text")
        ]));

        var matched = defaults.Default("SYN", "null-text");
        var missing = defaults.Default("SYN", "missing");

        Assert.NotNull(matched);
        Assert.Equal(FieldDefaultValueKind.Text, matched.Value.Kind);
        Assert.Null(matched.Value.TextValue);
        Assert.Null(missing);
    }

    [Fact]
    public void NumericCoercionPreservesIntegerAndFloatingResults()
    {
        var defaults = new FieldDefaults(new FakeFieldDefaults(
        [
            new("SYN", "integer", null, " 42 ", "num"),
            new("SYN", "fraction", null, "4.25", "num"),
            new("SYN", "exponent", null, "1e2", "num"),
            new("SYN", "underscore", null, "4_2", "num")
        ]));

        Assert.Equal(
            new BigInteger(42),
            defaults.Default("SYN", "integer")?.IntegerValue);
        Assert.Equal(
            4.25,
            defaults.Default("SYN", "fraction")?.NumberValue);
        Assert.Equal(
            new BigInteger(100),
            defaults.Default("SYN", "exponent")?.IntegerValue);
        Assert.Equal(
            new BigInteger(42),
            defaults.Default("SYN", "underscore")?.IntegerValue);
    }

    [Fact]
    public void InvalidAndNonFiniteNumericValuesFailExplicitly()
    {
        var malformed = new FieldDefaults(new FakeFieldDefaults(
        [new("SYN", "bad", null, "not numeric", "num")]));
        var nan = new FieldDefaults(new FakeFieldDefaults(
        [new("SYN", "nan", null, "NaN", "num")]));
        var infinity = new FieldDefaults(new FakeFieldDefaults(
        [new("SYN", "infinity", null, "Infinity", "num")]));
        var shortInfinity = new FieldDefaults(new FakeFieldDefaults(
        [new("SYN", "short-infinity", null, "inf", "num")]));
        var missingValue = new FieldDefaults(new FakeFieldDefaults(
        [new("SYN", "missing-value", null, null, "num")]));

        Assert.Throws<ArgumentException>(() =>
            malformed.Default("SYN", "bad"));
        Assert.Throws<ArgumentException>(() =>
            nan.Default("SYN", "nan"));
        Assert.Throws<OverflowException>(() =>
            infinity.Default("SYN", "infinity"));
        Assert.Throws<OverflowException>(() =>
            shortInfinity.Default("SYN", "short-infinity"));
        Assert.Throws<ArgumentNullException>(() =>
            missingValue.Default("SYN", "missing-value"));
    }

    [Fact]
    public void BooleanCoercionUsesPythonAcceptedSpellings()
    {
        var rows = new[]
        {
            ("yes", " YES ", true),
            ("true", "TrUe", true),
            ("y", " y ", true),
            ("one", "1", true),
            ("no", "no", false),
            ("false", "false", false),
            ("zero", "0", false),
            ("empty", "", false),
            ("null", null, false)
        };
        var defaults = new FieldDefaults(new FakeFieldDefaults(
            rows.Select(row =>
                new FieldDefaultRecord(
                    "SYN",
                    row.Item1,
                    null,
                    row.Item2,
                    "bool"))
                .ToArray()));

        foreach (var (fieldKey, _, expected) in rows)
        {
            Assert.Equal(
                expected,
                defaults.Default("SYN", fieldKey)?.BooleanValue);
        }
    }

    [Fact]
    public void TextAndUnknownTypesReturnRawValues()
    {
        var defaults = new FieldDefaults(new FakeFieldDefaults(
        [
            new("SYN", "numeric-looking", null, "40", "text"),
            new("SYN", "unknown-type", null, "  unchanged  ", "other"),
            new("SYN", "null-type", null, "raw", null)
        ]));

        Assert.Equal(
            "40",
            defaults.Default("SYN", "numeric-looking")?.TextValue);
        Assert.Equal(
            "  unchanged  ",
            defaults.Default("SYN", "unknown-type")?.TextValue);
        Assert.Equal(
            "raw",
            defaults.Default("SYN", "null-type")?.TextValue);
    }

    private sealed class FakeFieldDefaults(
        IReadOnlyList<FieldDefaultRecord> defaults) : IFieldDefaults
    {
        public IReadOnlyList<FieldDefaultRecord> GetDefaults() => defaults;
    }
}
