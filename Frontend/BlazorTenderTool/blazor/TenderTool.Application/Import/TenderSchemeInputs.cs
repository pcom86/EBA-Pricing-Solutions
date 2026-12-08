#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Schemes;

namespace TenderTool.Application.Import;

public static class TenderSchemeInputs
{
    public static SchemeInputs BuildSchemeInputs(
        JsonObject metadata,
        JsonObject client,
        DateOnly today)
    {
        var date = Coerce.ParseDate(TenderCoercion.PythonString(metadata["renewal_date"]))
            ?? Coerce.ParseDate(TenderCoercion.PythonString(metadata["due_date"]))
            ?? today;

        return new SchemeInputs
        {
            SchemeName = TenderCoercion.FirstTruthyText(
                client["name"],
                client["fund_name"],
                metadata["tender_name"]),
            Broker = TenderCoercion.FirstTruthyText(
                TenderJsonReader.Get(metadata, "broker", "company"),
                TenderJsonReader.Get(metadata, "broker", "name")),
            Country = TenderCoercion.FirstTruthyText(client["country"]),
            Industry = TenderCoercion.FirstTruthyText(
                client["industry_primary"],
                client["industry"]),
            SecondaryIndustry = TenderCoercion.FirstTruthyText(client["industry_secondary"]),
            Commencement = date,
            CalcDate = date
        };
    }

    public static Scheme ToScheme(SchemeInputs inputs) =>
        new()
        {
            Details = BuildDetails(inputs),
            Commission = BuildCommission(inputs),
            Fees = BuildFees(inputs),
            Rating = BuildRating(inputs)
        };

    private static SchemeDetails BuildDetails(SchemeInputs inputs) =>
        new()
        {
            QuoteType = inputs.QuoteType,
            QuoteGroup = inputs.QuoteGroup,
            QuoteNumber = inputs.QuoteNumber,
            Doer = inputs.Doer,
            Checker = inputs.Checker,
            SchemeName = inputs.SchemeName,
            EffectiveDateOfData = inputs.EffectiveDateOfData,
            CalculationDate = inputs.CalcDate,
            CommencementDate = inputs.Commencement,
            Intermediary = inputs.Intermediary,
            Broker = inputs.Broker,
            ClientManager = inputs.ClientManager,
            Branch = inputs.Branch,
            IsAlexanderForbesScheme = inputs.AlexanderForbesScheme
        };

    private static CommissionSettings BuildCommission(SchemeInputs inputs) =>
        new()
        {
            ScaleCountry = inputs.CommissionScaleCountry,
            PercentageApplied = inputs.PctCommissionApplied,
            InitialCommission = inputs.InitialCommission,
            CollectionCommission = inputs.CollectionCommission,
            CollectionFeePercentageOfApi = inputs.CollectionFeePctApi,
            IncludeVat = inputs.IncludeVatOnCommission,
            NamibianStampDuty = inputs.NamibianStampDuty
        };

    private static FeeSettings BuildFees(SchemeInputs inputs) =>
        new()
        {
            PremiumFrequency = inputs.PremiumFrequency,
            Structure = inputs.FeeStructure,
            GlaAnnualRandFee = inputs.GlaAnnualRandFee,
            GlaAdminFeePercentageOfApi = inputs.GlaAdminFeePctApi
        };

    private static RatingSelections BuildRating(SchemeInputs inputs) =>
        new()
        {
            PrimaryIndustry = inputs.Industry,
            SecondaryIndustry = inputs.SecondaryIndustry,
            RatingRegion = inputs.Country,
            SalaryDefinition = inputs.SalaryDefinition,
            PearTgpPercentage = inputs.PearTgpPct
        };
}
