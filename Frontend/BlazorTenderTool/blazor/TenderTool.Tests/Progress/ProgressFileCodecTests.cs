#nullable enable

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Progress;
using TenderTool.Domain.Core;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Infrastructure.Progress;
using TenderTool.Tests;

namespace TenderTool.Tests.Progress;

public sealed class ProgressFileCodecTests
{
    private static ProgressFileLimits Limits => new()
    {
        MaximumUploadBytes = 8 * 1024 * 1024,
        MaximumExpandedBytes = 32 * 1024 * 1024,
        MaximumParquetRows = 10000
    };

    [Fact]
    public async Task ByteLimitAcceptsExactSizeAndRejectsOversizeNonSeekableStream()
    {
        var bytes = Encoding.UTF8.GetBytes(new StatePersistence().SaveStateJson(new AppState()));
        using var exact = new MemoryStream(bytes);
        Assert.Single((await Codec(Limits with { MaximumUploadBytes = bytes.Length }).ReadAsync(exact)).Quotes);
        using var packed = new MemoryStream();
        using (var compressor = new GZipStream(packed, CompressionMode.Compress, leaveOpen: true))
            await compressor.WriteAsync(bytes);
        packed.Position = 0;
        using var source = new GZipStream(packed, CompressionMode.Decompress);

        var error = await Assert.ThrowsAsync<ProgressFileException>(() =>
            Codec(Limits with { MaximumUploadBytes = bytes.Length - 1 }).ReadAsync(source));

        Assert.Contains("upload size limit", error.Message);
    }

    [Fact]
    public async Task ExpansionLimitAcceptsExactTotalAndRejectsCompressedExcess()
    {
        var bytes = await new StatePersistence().SaveStateBytesAsync(new AppState());
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var total = archive.Entries.Sum(entry => entry.Length);
        using var exact = new MemoryStream(bytes);
        Assert.Single((await Codec(Limits with { MaximumExpandedBytes = total }).ReadAsync(exact)).Quotes);
        using var oversized = new MemoryStream(bytes);

        var error = await Assert.ThrowsAsync<ProgressFileException>(() =>
            Codec(Limits with { MaximumExpandedBytes = total - 1 }).ReadAsync(oversized));

        Assert.Contains("expanded size limit", error.Message);
        Assert.True(total > bytes.Length);
    }

    [Fact]
    public async Task TruncatedUnderstatedZipEntryIsRejected()
    {
        var bytes = Zip(("state.json", Encoding.UTF8.GetBytes(new string('A', 10000))));
        var central = bytes.AsSpan().IndexOf(new byte[] { 0x50, 0x4b, 0x01, 0x02 });
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(central + 24), 1);
        using var source = new MemoryStream(bytes);

        var error = await Assert.ThrowsAsync<ProgressFileException>(() =>
            Codec(Limits with { MaximumExpandedBytes = 16 }).ReadAsync(source));

        // .NET 8 exposes only the declared byte, so this is rejected as truncated JSON, not expanded excess.
        Assert.Contains("not a valid or supported", error.Message);
        Assert.IsType<InvalidDataException>(error.InnerException);
    }

    [Fact]
    public async Task ParquetLimitCountsAllEntriesAndAcceptsExactAggregate()
    {
        var state = new AppState();
        state.ActiveQuote.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Synthetic A" }, new MemberRow { Name = "Synthetic B" }]);
        var bytes = await new StatePersistence().SaveStateBytesAsync(state);
        using var original = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var member = original.Entries.First(entry => entry.FullName.StartsWith("members/", StringComparison.Ordinal)).Open();
        using var body = new MemoryStream();
        await member.CopyToAsync(body);
        using var combined = new MemoryStream();
        await combined.WriteAsync(bytes);
        using (var updated = new ZipArchive(combined, ZipArchiveMode.Update, leaveOpen: true))
        using (var extra = updated.CreateEntry("extra.parquet").Open())
            await extra.WriteAsync(body.ToArray());
        using var exact = new MemoryStream(combined.ToArray());
        var loaded = await Codec(Limits with { MaximumParquetRows = 4 }).ReadAsync(exact);
        Assert.Equal(2, loaded.ActiveQuote.Members.GetSheetRows("Member Data").Count);
        using var oversized = new MemoryStream(combined.ToArray());

        var error = await Assert.ThrowsAsync<ProgressFileException>(() =>
            Codec(Limits with { MaximumParquetRows = 3 }).ReadAsync(oversized));

        Assert.Contains("Parquet row limit", error.Message);
    }

    [Fact]
    public async Task DuplicateEntriesAreRejectedBeforeParsing()
    {
        using var source = new MemoryStream(Zip(
            ("state.json", Encoding.UTF8.GetBytes("{}")), ("state.json", Encoding.UTF8.GetBytes("{}"))));

        var error = await Assert.ThrowsAsync<ProgressFileException>(() => Codec().ReadAsync(source));

        Assert.Contains("duplicate entries", error.Message);
    }

    [Theory]
    [InlineData("not JSON")]
    [InlineData("{\"save_format_version\":999,\"payload\":{}}")]
    [InlineData("{\"client\":{\"name\":\"Do not expose synthetic payload\"}}")]
    public async Task MalformedAndUnsupportedFilesReturnPayloadFreeErrors(string text)
    {
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(text));

        var error = await Assert.ThrowsAsync<ProgressFileException>(() => Codec().ReadAsync(source));

        Assert.Contains("not a valid or supported", error.Message);
        Assert.DoesNotContain("Do not expose synthetic payload", error.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PythonGoldenContainerAndItsLegacyJsonShellRemainSupported(bool legacyJson)
    {
        var bytes = ReadGolden();
        if (legacyJson)
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            using var reader = new StreamReader(archive.GetEntry("state.json")!.Open());
            var envelope = JsonNode.Parse(await reader.ReadToEndAsync())!.AsObject();
            envelope["save_format_version"] = 1;
            envelope["payload"]!["fields"]!["quotes"]![0]!["fields"]!["members"] = JsonNode.Parse(
                """
                {"__dict__":[["Synthetic members",[
                  {"__dataclass__":"MemberRow","fields":{
                    "name":"Synthetic member","member_id":"SYN-001","salary":1000.0
                  }}
                ]]]}
                """);
            bytes = Encoding.UTF8.GetBytes(envelope.ToJsonString());
        }
        using var source = new MemoryStream(bytes);
        using var provider = new ServiceCollection()
            .AddTenderToolApplication().AddTenderToolInfrastructure().AddSingleton(Limits)
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var codec = scope.ServiceProvider.GetRequiredService<IProgressFileCodec>();
        var loaded = await codec.ReadAsync(source);

        Assert.Equal(["Quote 1", "Quote 2"], loaded.Quotes.Select(quote => quote.Name));
        Assert.Equal(["Category A", "Category B", "Other members"],
            loaded.Categories.Items.Select(category => category.Name));
        AssertPythonProductValues(loaded);
        if (legacyJson)
        {
            var member = Assert.Single(loaded.Quotes[0].Members.GetSheetRows("Synthetic members"));
            Assert.Equal("Synthetic member", member.Name);
            Assert.Equal("SYN-001", member.MemberId);
            Assert.Equal(1000d, member.Salary);
        }
        if (!legacyJson)
        {
            Assert.NotEmpty(loaded.ActiveQuote.Members.GetSheetRows("Member Data"));
            Assert.True(MemberLineage.VerifyInitialSnapshot(loaded.Quotes[0].Members.Lineage!));
        }
        using var roundTrip = new MemoryStream(await codec.WriteAsync(loaded));
        var restored = await codec.ReadAsync(roundTrip);
        Assert.Equal(loaded.Quotes.Select(quote => quote.Name), restored.Quotes.Select(quote => quote.Name));
        Assert.Equal(loaded.Categories.Items.Select(category => category.Name),
            restored.Categories.Items.Select(category => category.Name));
        AssertPythonProductValues(restored);
        if (!legacyJson)
        {
            Assert.True(MemberLineage.VerifyInitialSnapshot(restored.Quotes[0].Members.Lineage!));
            Assert.Equal(loaded.Quotes[0].Members.Lineage!.InitialSnapshot!["initial_hash"]!.GetValue<string>(),
                restored.Quotes[0].Members.Lineage!.InitialSnapshot!["initial_hash"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task CancellationIsNotConvertedIntoAnInvalidFileError()
    {
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Codec().ReadAsync(source, stop.Token));
    }

    [Theory]
    [InlineData(0, 100, 1)]
    [InlineData(100, 0, 1)]
    [InlineData(100, 100, 0)]
    [InlineData(2147483648, 100, 1)]
    public void InvalidCapacityConfigurationIsRejected(long upload, long expanded, long rows)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Codec(new ProgressFileLimits
        {
            MaximumUploadBytes = upload, MaximumExpandedBytes = expanded, MaximumParquetRows = rows
        }));
    }

    private static ProgressFileCodec Codec(ProgressFileLimits? limits = null) =>
        new(new StatePersistence(), limits ?? Limits);

    private static void AssertPythonProductValues(AppState state)
    {
        foreach (var quote in state.Quotes)
        {
            Assert.Equal(["GLA", "LSDB", "FC", "GIP"], quote.Selection!.SelectedCodes());
            Assert.Equal("accelerator", quote.Selection.Variant("LSDB"));
            Assert.Equal(3, quote.ProductBenefits["GLA"].Count);
            var gla = Assert.IsType<GlaCategory>(quote.ProductBenefits["GLA"][new CategoryId(1000)]);
            Assert.Equal("Multiple", gla.CoverType);
            Assert.Equal(3m, gla.BenefitMultiple);
            Assert.Equal(63, gla.Nra);
            Assert.True(gla.IncludeConversionOption);
            var lsdb = Assert.IsType<LsdbCategory>(quote.ProductBenefits["LSDB"][new CategoryId(1000)]);
            Assert.Equal("accelerator", lsdb.Variant);
            Assert.Equal(3m, lsdb.BenefitMultiple);
            Assert.Equal(6, lsdb.WaitingPeriod);
            var fc = Assert.IsType<FcCategory>(quote.ProductBenefits["FC"][new CategoryId(1000)]);
            Assert.Equal(20000m, fc.PrimaryInsuredPerson);
            var gip = Assert.IsType<GipCategory>(quote.ProductBenefits["GIP"][new CategoryId(1001)]);
            Assert.Equal("Flat", gip.CoverType);
            Assert.Equal("5", gip.EscalationPct);
        }
    }

    private static byte[] Zip(params (string Name, byte[] Body)[] entries)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, body) in entries)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(body);
            }
        }
        return output.ToArray();
    }

    private static byte[] ReadGolden()
    {
        return File.ReadAllBytes(Path.Combine(
            TestRepositoryRoot.Find(), TestRepositoryRoot.SharedGoldenFile));
    }
}
