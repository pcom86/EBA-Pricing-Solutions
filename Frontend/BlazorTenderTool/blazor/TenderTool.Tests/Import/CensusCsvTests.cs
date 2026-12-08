#nullable enable

using System.Text;
using TenderTool.Application.Import;

namespace TenderTool.Tests.Import;

public sealed class CensusCsvTests
{
    [Fact]
    public void ReadCensusCsvHandlesCp1252BomHeadersBlankRowsAndRecordNumbers()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "c.csv");
            File.WriteAllBytes(
                path,
                Encoding.Latin1.GetBytes(
                    "Member name,Gender\r\nZo\u00eb,F\r\n,\r\n\r\nBob,M\r\n"));

            var result = CensusCsvReader.ReadCensusCsv(path);

            Assert.Equal("cp1252", result.Encoding);
            Assert.True(result.HeaderSkipped);
            Assert.Equal(2, result.BlankRowsSkipped);
            Assert.Equal([2, 5], result.Rows.Select(row => row.SourceRowNumber));
            Assert.Equal("Zo\u00eb", result.Rows[0].Cells[0]);

            File.WriteAllBytes(
                path,
                [0xef, 0xbb, 0xbf, .. Encoding.UTF8.GetBytes("Gender,DOB\nM,1990-01-01\n")]);
            result = CensusCsvReader.ReadCensusCsv(path);

            Assert.Equal("utf-8-sig", result.Encoding);
            Assert.True(result.HeaderSkipped);
            Assert.Single(result.Rows);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void HeaderDetectionIsExactAndAppliesOnlyToTheFirstRecord()
    {
        Assert.True(CensusCsvReader.IsHeaderRow(["  Date Of Birth  "]));
        Assert.False(CensusCsvReader.IsHeaderRow(["gender value"]));

        var result = CensusCsvReader.ParseCensusText("DOB,Name\nGender,M\n");

        Assert.True(result.HeaderSkipped);
        var row = Assert.Single(result.Rows);
        Assert.Equal(2, row.SourceRowNumber);
        Assert.Equal(["Gender", "M"], row.Cells);
    }

    [Fact]
    public void ParseCensusTextPreservesQuotedCommasAndMultilineRecords()
    {
        var result = CensusCsvReader.ParseCensusText(
            "\"Name, Last\",Value\r\n\"line one\r\nline two\",x\n");

        Assert.Equal(2, result.Rows.Count);
        Assert.Equal(["Name, Last", "Value"], result.Rows[0].Cells);
        Assert.Equal(["line one\r\nline two", "x"], result.Rows[1].Cells);
        Assert.Equal(2, result.Rows[1].SourceRowNumber);
    }

    [Fact]
    public void DecodeCsvBytesFallsBackFromUtf8AndCp1252ToLatin1()
    {
        var decoded = CensusCsvReader.DecodeCsvBytes([0x81]);

        Assert.Equal("latin-1", decoded.Encoding);
        Assert.Equal("\u0081", decoded.Text);
    }

    [Fact]
    public void ParseCensusTextReportsNulWithLineAndKeepsTheCause()
    {
        var exception = Assert.Throws<CensusCsvError>(
            () => CensusCsvReader.ParseCensusText("First\nSecond\0Field"));

        Assert.Equal("Malformed CSV near line 2: line contains NUL", exception.Message);
        Assert.NotNull(exception.InnerException);
    }

    [Fact]
    public void ParseCensusTextMatchesPythonFieldSizeLimit()
    {
        var exception = Assert.Throws<CensusCsvError>(
            () => CensusCsvReader.ParseCensusText(new string('x', 131073)));

        Assert.Equal(
            "Malformed CSV near line 1: field larger than field limit (131072)",
            exception.Message);
        Assert.NotNull(exception.InnerException);
    }

    [Fact]
    public void ReadCensusCsvWrapsMissingFileWithFilenameAndCause()
    {
        var exception = Assert.Throws<CensusCsvError>(
            () => CensusCsvReader.ReadCensusCsv(
                Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.csv")));

        Assert.Contains("Could not read missing-", exception.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<IOException>(exception.InnerException);
    }

    [Fact]
    public void ReadCensusCsvPrefixesParseErrorsWithFilename()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "broken.csv");
            File.WriteAllText(path, "First\0Field");

            var exception = Assert.Throws<CensusCsvError>(
                () => CensusCsvReader.ReadCensusCsv(path));

            Assert.Equal(
                "broken.csv: Malformed CSV near line 1: line contains NUL",
                exception.Message);
            Assert.IsType<CensusCsvError>(exception.InnerException);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ReadCensusCsvRejectsOversizedFilesBeforeReadingThem()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            const string fileName = "oversized.csv";
            var path = Path.Combine(directory, fileName);
            using (var stream = File.Create(path))
            {
                stream.SetLength(CensusCsvReader.MaxFileBytes + 10L * 1024 * 1024);
            }

            var exception = Assert.Throws<CensusCsvError>(
                () => CensusCsvReader.ReadCensusCsv(path));

            Assert.Equal("oversized.csv is 260 MB; the limit is 250 MB.", exception.Message);
            Assert.Null(exception.InnerException);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"census-csv-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
