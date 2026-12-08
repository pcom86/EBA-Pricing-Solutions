#nullable enable

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes;
using TenderTool.Infrastructure.Schemes.Import;
using TenderTool.Tests;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeReferenceImportEquivalenceTests
{
    private const string SnapshotFile = "scheme_reference_data.json";
    private const string ChecksumFile = "scheme_reference_data.sha256";
    private const string LegacyFile = "legacy_lookups.json";
    private const string DateFormat = "yyyy-MM-dd";
    private const string Actor = "bootstrap@test";
    private const string Reason = "Bootstrap import from legacy Python snapshot";

    [Fact]
    public async Task EfProviderMatchesLegacyPythonReferenceDataExactly()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tt-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await RunExporterAsync(directory);

            var verified = await SchemeReferenceSnapshotReader.ReadFromFilesAsync(
                Path.Combine(directory, SnapshotFile),
                Path.Combine(directory, ChecksumFile),
                CancellationToken.None);
            var validation = SchemeReferenceSnapshotValidator.Validate(verified.Snapshot);
            Assert.True(validation.IsValid, string.Join(Environment.NewLine, validation.Errors));

            await using var database = await ReferenceDataTestDatabase.CreateAsync();
            var importer = new EfSchemeReferenceImporter(database.Context, TimeProvider.System);

            var first = await importer.ImportAsync(
                validation.Snapshot!,
                verified.Sha256,
                Actor,
                Reason,
                CancellationToken.None);
            Assert.Equal(ReferenceDataImportOutcome.Published, first.Outcome);

            var rerun = await importer.ImportAsync(
                validation.Snapshot!,
                verified.Sha256,
                Actor,
                Reason,
                CancellationToken.None);
            Assert.Equal(ReferenceDataImportOutcome.AlreadyPublished, rerun.Outcome);
            Assert.Equal(1, await database.Context.ReferenceDataVersions.CountAsync());

            using var legacy = JsonDocument.Parse(
                await File.ReadAllBytesAsync(Path.Combine(directory, LegacyFile), CancellationToken.None));
            var provider = new EfSchemeReferenceData(database.Context);

            await AssertSettingsAndOptionsMatchLegacyAsync(provider, legacy.RootElement);
            await AssertDoerCheckerMatchLegacyAsync(provider, legacy.RootElement);
            await AssertSecondaryIndustriesMatchLegacyAsync(provider, legacy.RootElement);
            await AssertCommissionBandsMatchLegacyAsync(provider, legacy.RootElement);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task AssertSettingsAndOptionsMatchLegacyAsync(
        EfSchemeReferenceData provider,
        JsonElement root)
    {
        var options = await provider.GetOptionsAsync(CancellationToken.None);
        var legacyOptions = root.GetProperty("options");

        var comparisons = new (string Key, IReadOnlyList<ReferenceOption> Actual)[]
        {
            ("quoteType", options.QuoteTypes),
            ("quoteGroup", options.QuoteGroups),
            ("intermediary", options.Intermediaries),
            ("branch", options.Branches),
            ("commissionScale", options.CommissionScales),
            ("premiumFrequency", options.PremiumFrequencies),
            ("feeStructure", options.FeeStructures),
            ("primaryIndustry", options.Industries),
            ("region", options.Regions),
            ("salaryDefinition", options.SalaryDefinitions),
        };

        foreach (var (key, actual) in comparisons)
        {
            var expected = Strings(legacyOptions.GetProperty(key));
            Assert.NotEmpty(expected);
            Assert.Equal(expected, actual.Select(option => option.Value).ToArray());
        }

        var expectedQuoteNumbers = Strings(legacyOptions.GetProperty("quoteNumber"))
            .Select(value => int.Parse(value, CultureInfo.InvariantCulture))
            .ToArray();
        Assert.Equal(expectedQuoteNumbers, options.QuoteNumbers);

        var settings = root.GetProperty("settings");
        Assert.Equal(ParseDate(settings, "effectiveDataMinimumDate"), options.EffectiveDataMinimumDate);
        Assert.Equal(ParseDate(settings, "calculationMinimumDate"), options.CalculationMinimumDate);
        Assert.Equal(ParseDate(settings, "commencementMinimumDate"), options.CommencementMinimumDate);
    }

    private static async Task AssertDoerCheckerMatchLegacyAsync(
        EfSchemeReferenceData provider,
        JsonElement root)
    {
        var comparedAssignments = 0;
        foreach (var entry in root.GetProperty("doerCheckerAssignments").EnumerateArray())
        {
            var role = entry.GetProperty("role").GetString()!;
            var quoteType = entry.GetProperty("quoteType").GetString()!;
            // Legacy names may carry surrounding whitespace; the stored display value is trimmed.
            var expected = Strings(entry.GetProperty("names"))
                .Select(name => name.Trim())
                .ToArray();

            var actual = string.Equals(role, "Doer", StringComparison.OrdinalIgnoreCase)
                ? await provider.GetDoersAsync(quoteType, CancellationToken.None)
                : string.Equals(role, "Checker", StringComparison.OrdinalIgnoreCase)
                    ? await provider.GetCheckersAsync(quoteType, CancellationToken.None)
                    : throw new InvalidOperationException($"Unexpected legacy role '{role}'.");

            Assert.Equal(expected, actual);
            comparedAssignments++;
        }

        Assert.True(comparedAssignments > 0);
    }

    private static async Task AssertSecondaryIndustriesMatchLegacyAsync(
        EfSchemeReferenceData provider,
        JsonElement root)
    {
        var comparedPrimaries = 0;
        foreach (var entry in root.GetProperty("secondaryIndustries").EnumerateArray())
        {
            var primary = entry.GetProperty("primaryIndustry").GetString()!;
            var expected = Strings(entry.GetProperty("values"));

            var actual = await provider.GetSecondaryIndustriesAsync(primary, CancellationToken.None);

            Assert.Equal(expected, actual);
            comparedPrimaries++;
        }

        Assert.True(comparedPrimaries > 0);
    }

    private static async Task AssertCommissionBandsMatchLegacyAsync(
        EfSchemeReferenceData provider,
        JsonElement root)
    {
        var comparedBandRows = 0;
        foreach (var entry in root.GetProperty("commissionBands").EnumerateArray())
        {
            var scale = entry.GetProperty("commissionScale").GetString()!;
            var intermediary = entry.GetProperty("intermediary").GetString()!;
            var expectedBands = entry.GetProperty("bands").EnumerateArray().ToArray();

            var actual = await provider.GetCommissionBandsAsync(
                scale,
                intermediary,
                CancellationToken.None);

            Assert.Equal(expectedBands.Length, actual.Count);
            for (var index = 0; index < expectedBands.Length; index++)
            {
                var expected = expectedBands[index];
                var band = actual[index];

                Assert.Equal(expected.GetProperty("band").GetInt32(), band.BandNumber);
                Assert.Equal(expected.GetProperty("rate").GetDecimal(), band.Rate);

                var threshold = expected.GetProperty("threshold");
                Assert.Equal<decimal?>(
                    threshold.ValueKind == JsonValueKind.Null ? null : threshold.GetDecimal(),
                    band.Threshold);
            }

            comparedBandRows += actual.Count;
        }

        Assert.True(comparedBandRows > 0);
    }

    private static string[] Strings(JsonElement array) =>
        array.EnumerateArray().Select(value => value.GetString()!).ToArray();

    private static DateOnly ParseDate(JsonElement settings, string property) =>
        DateOnly.ParseExact(
            settings.GetProperty(property).GetString()!,
            DateFormat,
            CultureInfo.InvariantCulture);

    private static async Task RunExporterAsync(string outputDirectory)
    {
        var repositoryRoot = TestRepositoryRoot.Find();
        var startInfo = new ProcessStartInfo("python")
        {
            WorkingDirectory = repositoryRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(Path.Combine(
            repositoryRoot,
            "pyside6",
            "tools",
            "export_scheme_reference_data.py"));
        startInfo.ArgumentList.Add("--output-dir");
        startInfo.ArgumentList.Add(outputDirectory);
        startInfo.Environment["PYTHONIOENCODING"] = "utf-8";

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The Python exporter could not be started.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await process.WaitForExitAsync(timeout.Token);
        await stdoutTask;
        var stderr = await stderrTask;

        Assert.True(process.ExitCode == 0, $"The Python exporter failed: {stderr}");
    }

}
