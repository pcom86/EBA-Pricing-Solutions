#nullable enable

using System.Globalization;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Core;

public sealed class CoerceTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(-2, true)]
    [InlineData(0.0, false)]
    [InlineData(0.25, true)]
    [InlineData(-0.25, true)]
    [InlineData(" yes ", true)]
    [InlineData("TrUe", true)]
    [InlineData(" Y ", true)]
    [InlineData("1", true)]
    [InlineData("no", false)]
    [InlineData("2", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void AsBoolMatchesPythonCoercion(object? value, bool expected)
    {
        Assert.Equal(expected, Coerce.AsBool(value));
    }

    [Fact]
    public void AsBoolTreatsFloatingPointSpecialValuesAsNonzero()
    {
        Assert.True(Coerce.AsBool(double.NaN));
        Assert.True(Coerce.AsBool(double.PositiveInfinity));
        Assert.True(Coerce.AsBool(double.NegativeInfinity));
    }

    [Fact]
    public void AsBoolUsesStringFallbackForDecimalValues()
    {
        Assert.False(Coerce.AsBool(2m));
    }

    [Fact]
    public void AsNumHandlesBooleansNullAndNativeNumbers()
    {
        Assert.Equal(1, Coerce.AsNum(true, true));
        Assert.Equal(0, Coerce.AsNum(false, true));
        Assert.Equal(1.0, Coerce.AsNum(true, false));
        Assert.Equal(0.0, Coerce.AsNum(false, false));
        Assert.Null(Coerce.AsNum(null, true));
        Assert.Null(Coerce.AsNum(null, false));
        Assert.Equal(12.0, Coerce.AsNum(12, false));
        Assert.Equal(-1.25, Coerce.AsNum(-1.25, false));
    }

    [Fact]
    public void AsNumUsesStringFallbackForDecimalValues()
    {
        Assert.Equal(2.5, Coerce.AsNum(2.5m, false));
    }

    [Theory]
    [InlineData(" ", false)]
    [InlineData("not a number", false)]
    [InlineData("ZAR 12", true)]
    [InlineData("USD 12", true)]
    [InlineData("GBP 12", true)]
    [InlineData("EUR 12", true)]
    [InlineData("RANDS 12", true)]
    [InlineData("RAND 12", true)]
    [InlineData("R12", true)]
    [InlineData("$12", true)]
    [InlineData("£12", true)]
    [InlineData("€12", true)]
    [InlineData("1,234.5", true)]
    [InlineData("1 234.5", true)]
    [InlineData("1\u00a0234.5", true)]
    [InlineData("1\u202f234.5", true)]
    [InlineData("1.25", true)]
    [InlineData("(1,234.5)", true)]
    [InlineData("123-", true)]
    [InlineData("1RAND2", true)]
    public void AsNumParsesCurrencyAndAccountingText(string value, bool valid)
    {
        var result = Coerce.AsNum(value, false);

        Assert.Equal(valid, result is double);
        if (!valid)
        {
            Assert.Null(result);
        }
    }

    [Theory]
    [InlineData("ZAR 12", 12.0)]
    [InlineData("USD 12", 12.0)]
    [InlineData("GBP 12", 12.0)]
    [InlineData("EUR 12", 12.0)]
    [InlineData("RANDS 12", 12.0)]
    [InlineData("RAND 12", 12.0)]
    [InlineData("R12", 12.0)]
    [InlineData("$12", 12.0)]
    [InlineData("£12", 12.0)]
    [InlineData("€12", 12.0)]
    [InlineData("1,234.5", 1234.5)]
    [InlineData("1 234.5", 1234.5)]
    [InlineData("1\u00a0234.5", 1234.5)]
    [InlineData("1\u202f234.5", 1234.5)]
    [InlineData("1.25", 1.25)]
    [InlineData("(1,234.5)", -1234.5)]
    [InlineData("123-", -123.0)]
    [InlineData("1RAND2", 12.0)]
    public void AsNumReturnsExpectedParsedValues(string value, double expected)
    {
        Assert.Equal(expected, Coerce.AsNum(value, false));
    }

    [Theory]
    [InlineData(2.5, 2)]
    [InlineData(3.5, 4)]
    [InlineData(-2.5, -2)]
    [InlineData(-3.5, -4)]
    [InlineData(2.6, 3)]
    [InlineData(-2.6, -3)]
    public void AsNumIntegerConversionUsesTiesToEven(double value, int expected)
    {
        Assert.Equal(new System.Numerics.BigInteger(expected), Coerce.AsNum(value, true));
    }

    [Fact]
    public void AsNumIntegerConversionRoundsTextValues()
    {
        Assert.Equal(new System.Numerics.BigInteger(2), Coerce.AsNum("2.5", true));
        Assert.Equal(new System.Numerics.BigInteger(-4), Coerce.AsNum("-3.5", true));
    }

    [Fact]
    public void AsNumPreservesFloatingPointSpecialValuesAndRejectsIntegerConversionOfThem()
    {
        Assert.True(double.IsNaN(Assert.IsType<double>(Coerce.AsNum(double.NaN, false))));
        Assert.Equal(double.PositiveInfinity, Coerce.AsNum(double.PositiveInfinity, false));
        Assert.Equal(double.NegativeInfinity, Coerce.AsNum(double.NegativeInfinity, false));
        Assert.Throws<OverflowException>(() => Coerce.AsNum(double.NaN, true));
        Assert.Throws<OverflowException>(() => Coerce.AsNum(double.PositiveInfinity, true));
        Assert.Throws<OverflowException>(() => Coerce.AsNum(double.NegativeInfinity, true));
    }

    [Theory]
    [InlineData(10000, 1927, 5, 18)]
    [InlineData(60000, 2064, 4, 8)]
    [InlineData(9999.99, null, null, null)]
    [InlineData(60000.01, null, null, null)]
    [InlineData(10000.5, 1927, 5, 18)]
    [InlineData(10001.5, 1927, 5, 20)]
    public void ParseDateConvertsExcelSerialsWithInclusiveBoundsAndTiesToEven(
        double serial,
        int? year,
        int? month,
        int? day)
    {
        var expected = year.HasValue ? new DateOnly(year.Value, month!.Value, day!.Value) : (DateOnly?)null;

        Assert.Equal(expected, Coerce.ParseDate(serial));
    }

    [Theory]
    [InlineData("10000", 1927, 5, 18)]
    [InlineData("60000", 2064, 4, 8)]
    [InlineData("not a serial", null, null, null)]
    public void ParseDateConvertsNumericStringsToExcelSerials(
        string value,
        int? year,
        int? month,
        int? day)
    {
        var expected = year.HasValue ? new DateOnly(year.Value, month!.Value, day!.Value) : (DateOnly?)null;

        Assert.Equal(expected, Coerce.ParseDate(value));
    }

    [Fact]
    public void ParseDateHandlesNullEmptyAndTypedDates()
    {
        var date = new DateOnly(2024, 6, 7);
        Assert.Null(Coerce.ParseDate(null));
        Assert.Null(Coerce.ParseDate(string.Empty));
        Assert.Null(Coerce.ParseDate("  "));
        Assert.Equal(date, Coerce.ParseDate(date));
        Assert.Equal(date, Coerce.ParseDate(new DateTime(2024, 6, 7, 22, 30, 0)));
        Assert.Equal(date, Coerce.ParseDate(new DateTimeOffset(2024, 6, 7, 22, 30, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void ParseDateDoesNotTreatBooleansAsExcelSerials()
    {
        Assert.Null(Coerce.ParseDate(true));
        Assert.Null(Coerce.ParseDate(false));
    }

    [Theory]
    [InlineData("2024-06-07", 2024, 6, 7)]
    [InlineData("2024/06/07", 2024, 6, 7)]
    [InlineData("07/06/2024", 2024, 6, 7)]
    [InlineData("07-06-2024", 2024, 6, 7)]
    [InlineData("07.06.2024", 2024, 6, 7)]
    [InlineData("07/06/24", 2024, 6, 7)]
    [InlineData("07-06-24", 2024, 6, 7)]
    [InlineData("7 Jun 2024", 2024, 6, 7)]
    [InlineData("7 June 2024", 2024, 6, 7)]
    [InlineData("7-Jun-2024", 2024, 6, 7)]
    [InlineData("7-Jun-24", 2024, 6, 7)]
    [InlineData("Jun 7 2024", 2024, 6, 7)]
    [InlineData("June 7 2024", 2024, 6, 7)]
    [InlineData("Jun 7, 2024", 2024, 6, 7)]
    [InlineData("June 7, 2024", 2024, 6, 7)]
    [InlineData("01/01/68", 2068, 1, 1)]
    [InlineData("01/01/69", 1969, 1, 1)]
    public void ParseDateSupportsPythonDateFormatsAndTwoDigitYearBoundaries(
        string value,
        int year,
        int month,
        int day)
    {
        Assert.Equal(new DateOnly(year, month, day), Coerce.ParseDate(value));
    }

    [Theory]
    [InlineData("2023-02-29")]
    [InlineData("31/04/2024")]
    [InlineData("not a date")]
    public void ParseDateRejectsInvalidDates(string value)
    {
        Assert.Null(Coerce.ParseDate(value));
    }

    [Theory]
    [InlineData("2024-06-07T12:30:45", 2024, 6, 7)]
    [InlineData("2024-06-07 12:30:45", 2024, 6, 7)]
    [InlineData("2026-03-01T12", 2026, 3, 1)]
    [InlineData("2024-06-07T12:30:45Z", 2024, 6, 7)]
    [InlineData("2024-06-07T12:30:45+02:00", 2024, 6, 7)]
    [InlineData("2024-06-07T12:30:45,123", 2024, 6, 7)]
    public void ParseDateSupportsIsoDateTimes(string value, int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), Coerce.ParseDate(value));
    }

    [Fact]
    public void ParseDateUsesTheStrippedStringAsFinalExcelSerialFallback()
    {
        Assert.Equal(new DateOnly(1927, 5, 18), Coerce.ParseDate("10,000"));
        Assert.Equal(new DateOnly(1927, 5, 18), Coerce.ParseDate("10 000"));
        Assert.Equal(new DateOnly(1927, 5, 18), Coerce.ParseDate("10\u00a0000"));
        Assert.Equal(new DateOnly(1927, 5, 18), Coerce.ParseDate("10\u202f000"));
        Assert.Null(Coerce.ParseDate("10000Z"));
    }
}
