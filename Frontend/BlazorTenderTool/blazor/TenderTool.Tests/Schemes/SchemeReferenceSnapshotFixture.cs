#nullable enable

using TenderTool.Application.Schemes.Import;

namespace TenderTool.Tests.Schemes;

internal static class SchemeReferenceSnapshotFixture
{
    public static SchemeReferenceSnapshot CreateValidSnapshot() => new()
    {
        SchemaVersion = SchemeReferenceSnapshot.SupportedSchemaVersion,
        Source = new SchemeReferenceSnapshotSource
        {
            Type = SchemeReferenceSnapshotValidator.LegacyParquetSourceType,
            Name = "tender_tool_master_validations.xlsx",
        },
        Settings = new SchemeReferenceSnapshotSettings
        {
            EffectiveDataMinimumDate = new DateOnly(2022, 1, 1),
            CalculationMinimumDate = new DateOnly(2022, 1, 1),
            CommencementMinimumDate = new DateOnly(2022, 1, 1),
        },
        Options = new SchemeReferenceSnapshotOptions
        {
            QuoteType = ["New Business", "Review"],
            QuoteGroup = ["Group A"],
            QuoteNumber = ["1", "2"],
            Intermediary = ["Broker", "Direct"],
            Branch = ["Branch A"],
            CommissionScale = ["South Africa", "No Commission"],
            PremiumFrequency = ["Monthly"],
            FeeStructure = ["Fee A"],
            PrimaryIndustry = ["Industry A"],
            Region = ["Region A"],
            SalaryDefinition = ["Salary A"],
        },
        DoerCheckerAssignments =
        [
            new SchemeReferenceSnapshotDoerChecker
            {
                Role = "Doer",
                QuoteType = "New Business",
                Name = "Alice",
            },
            new SchemeReferenceSnapshotDoerChecker
            {
                Role = "Checker",
                QuoteType = "New Business",
                Name = "Bob",
            },
        ],
        SecondaryIndustries =
        [
            new SchemeReferenceSnapshotSecondaryIndustry
            {
                PrimaryIndustry = "Industry A",
                Value = "Sub A",
            },
        ],
        CommissionBands =
        [
            new SchemeReferenceSnapshotCommissionBand
            {
                CommissionScale = "South Africa",
                Intermediary = "Broker",
                BandNumber = 1,
                Rate = 0.075m,
                Threshold = 200000m,
            },
            new SchemeReferenceSnapshotCommissionBand
            {
                CommissionScale = "South Africa",
                Intermediary = "Broker",
                BandNumber = 2,
                Rate = 0.05m,
                Threshold = null,
            },
            new SchemeReferenceSnapshotCommissionBand
            {
                CommissionScale = "No Commission",
                Intermediary = "*",
                BandNumber = 1,
                Rate = 0m,
                Threshold = null,
            },
        ],
    };

    public static ValidatedSchemeReferenceSnapshot CreateValidatedSnapshot() =>
        SchemeReferenceSnapshotValidator.Validate(CreateValidSnapshot()).Snapshot!;
}
