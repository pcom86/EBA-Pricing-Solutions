#nullable enable

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Import;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeReferenceSnapshotReaderTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void VerifiesChecksumAndBindsExactDecimalRates()
    {
        var bytes = Serialize(SchemeReferenceSnapshotFixture.CreateValidSnapshot());

        var verified = SchemeReferenceSnapshotReader.Verify(bytes, Sign(bytes));

        Assert.Equal(Sha256Hex(bytes), verified.Sha256);
        var rate = verified.Snapshot.CommissionBands
            .Single(band => band.CommissionScale == "South Africa" && band.BandNumber == 1)
            .Rate;
        Assert.Equal(0.075m, rate);
    }

    [Fact]
    public void AcceptsChecksumFileWithTrailingFilename()
    {
        var bytes = Serialize(SchemeReferenceSnapshotFixture.CreateValidSnapshot());

        var verified = SchemeReferenceSnapshotReader.Verify(
            bytes,
            $"{Sha256Hex(bytes)}  scheme_reference_data.json\n");

        Assert.NotNull(verified.Snapshot);
    }

    [Fact]
    public void RejectsChecksumMismatchBeforeDeserialization()
    {
        var bytes = Serialize(SchemeReferenceSnapshotFixture.CreateValidSnapshot());
        var wrongChecksum = new string('0', 64);

        var exception = Assert.Throws<SchemeReferenceSnapshotException>(
            () => SchemeReferenceSnapshotReader.Verify(bytes, wrongChecksum));

        Assert.Contains("checksum", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ABCDEF")]
    [InlineData("zz")]
    public void RejectsMalformedChecksumFile(string checksumText)
    {
        var bytes = Serialize(SchemeReferenceSnapshotFixture.CreateValidSnapshot());

        Assert.Throws<SchemeReferenceSnapshotException>(
            () => SchemeReferenceSnapshotReader.Verify(bytes, checksumText));
    }

    [Fact]
    public void RejectsEmptySnapshot()
    {
        Assert.Throws<SchemeReferenceSnapshotException>(
            () => SchemeReferenceSnapshotReader.Verify(Array.Empty<byte>(), Sign(Array.Empty<byte>())));
    }

    [Fact]
    public void RejectsSnapshotLargerThanLimitBeforeHashing()
    {
        var bytes = new byte[SchemeReferenceSnapshotReader.MaxSnapshotBytes + 1];

        Assert.Throws<SchemeReferenceSnapshotException>(
            () => SchemeReferenceSnapshotReader.Verify(bytes, Sign(bytes)));
    }

    [Fact]
    public void RejectsUnknownProperty()
    {
        var json = Encoding.UTF8.GetString(
            Serialize(SchemeReferenceSnapshotFixture.CreateValidSnapshot()));
        var bytes = Encoding.UTF8.GetBytes("{\"unexpected\":1," + json.Substring(1));

        Assert.Throws<SchemeReferenceSnapshotException>(
            () => SchemeReferenceSnapshotReader.Verify(bytes, Sign(bytes)));
    }

    [Fact]
    public void RejectsDuplicatePropertyName()
    {
        var json = Encoding.UTF8.GetString(
            Serialize(SchemeReferenceSnapshotFixture.CreateValidSnapshot()));
        var bytes = Encoding.UTF8.GetBytes("{\"schemaVersion\":1," + json.Substring(1));

        Assert.Throws<SchemeReferenceSnapshotException>(
            () => SchemeReferenceSnapshotReader.Verify(bytes, Sign(bytes)));
    }

    [Fact]
    public void RejectsUnsupportedSchemaVersion()
    {
        var snapshot = SchemeReferenceSnapshotFixture.CreateValidSnapshot() with { SchemaVersion = 2 };
        var bytes = Serialize(snapshot);

        Assert.Throws<SchemeReferenceSnapshotException>(
            () => SchemeReferenceSnapshotReader.Verify(bytes, Sign(bytes)));
    }

    [Fact]
    public void RejectsMalformedJson()
    {
        var bytes = Encoding.UTF8.GetBytes("{\"schemaVersion\":1,");

        Assert.Throws<SchemeReferenceSnapshotException>(
            () => SchemeReferenceSnapshotReader.Verify(bytes, Sign(bytes)));
    }

    [Fact]
    public async Task ReadsFromFilesAndRejectsTamperedFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tt-reader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var snapshotPath = Path.Combine(directory, "scheme_reference_data.json");
            var checksumPath = Path.Combine(directory, "scheme_reference_data.sha256");
            var bytes = Serialize(SchemeReferenceSnapshotFixture.CreateValidSnapshot());
            await File.WriteAllBytesAsync(snapshotPath, bytes, CancellationToken.None);
            await File.WriteAllTextAsync(checksumPath, Sign(bytes), CancellationToken.None);

            var verified = await SchemeReferenceSnapshotReader.ReadFromFilesAsync(
                snapshotPath,
                checksumPath,
                CancellationToken.None);
            Assert.Equal(Sha256Hex(bytes), verified.Sha256);

            await File.WriteAllBytesAsync(snapshotPath, Encoding.UTF8.GetBytes(" "), CancellationToken.None);

            await Assert.ThrowsAsync<SchemeReferenceSnapshotException>(
                () => SchemeReferenceSnapshotReader.ReadFromFilesAsync(
                    snapshotPath,
                    checksumPath,
                    CancellationToken.None));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static byte[] Serialize(SchemeReferenceSnapshot snapshot) =>
        JsonSerializer.SerializeToUtf8Bytes(snapshot, SerializerOptions);

    private static string Sign(byte[] bytes) => Sha256Hex(bytes) + "  scheme_reference_data.json\n";

    private static string Sha256Hex(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
