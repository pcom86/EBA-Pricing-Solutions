#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class StatePersistenceMapper
{
    private readonly StateQuoteMapper _quoteMapper;

    public StatePersistenceMapper(ProductRegistry? products)
    {
        _quoteMapper = new StateQuoteMapper(products);
    }

    public StateDocument ToDocument(AppState state) =>
        new()
        {
            Payload = new StateDocument.AppStateDocument
            {
                ActiveIndex = state.ActiveIndex,
                Summary = (JsonObject)state.Summary.DeepClone(),
                Categories = state.Categories.Items
                    .Select(category => new StateDocument.CategoryDocument
                    {
                        Id = category.Id.Value,
                        Name = category.Name
                    })
                    .ToList(),
                Quotes = state.Quotes.Select(_quoteMapper.ToDocument).ToList()
            }
        };

    public AppState ToState(StateDocument.AppStateDocument document)
    {
        ValidateStateShape(document);
        var state = new AppState(_quoteMapper.Products);
        state.Categories.Restore(document.Categories.Select(category =>
            (new CategoryId(category.Id), category.Name)));
        state.Summary = (JsonObject)document.Summary.DeepClone();

        for (var index = 1; index < document.Quotes.Count; index++)
        {
            state.AddQuote();
        }

        for (var index = 0; index < document.Quotes.Count; index++)
        {
            _quoteMapper.Restore(state.Quotes[index], document.Quotes[index]);
        }

        state.SetActive(document.ActiveIndex);
        return state;
    }

    internal static StateDocument.SchemeDocument ToSchemeDocument(Scheme scheme) =>
        new()
        {
            Details = ToSchemeDetailsDocument(scheme.Details),
            Commission = ToCommissionDocument(scheme.Commission),
            Fees = ToFeeDocument(scheme.Fees),
            Rating = ToRatingDocument(scheme.Rating)
        };

    internal static Scheme ToScheme(StateDocument.SchemeDocument document) =>
        new()
        {
            Details = ToSchemeDetails(document.Details),
            Commission = ToCommissionSettings(document.Commission),
            Fees = ToFeeSettings(document.Fees),
            Rating = ToRatingSelections(document.Rating)
        };

    private static StateDocument.SchemeDetailsDocument ToSchemeDetailsDocument(
        SchemeDetails details) =>
            new()
            {
                QuoteType = details.QuoteType,
                QuoteGroup = details.QuoteGroup,
                QuoteNumber = details.QuoteNumber,
                Doer = details.Doer,
                Checker = details.Checker,
                SchemeName = details.SchemeName,
                EffectiveDateOfData = details.EffectiveDateOfData,
                CalculationDate = details.CalculationDate,
                CommencementDate = details.CommencementDate,
                Intermediary = details.Intermediary,
                Broker = details.Broker,
                ClientManager = details.ClientManager,
                Branch = details.Branch,
                IsAlexanderForbesScheme = details.IsAlexanderForbesScheme
            };

    private static SchemeDetails ToSchemeDetails(
        StateDocument.SchemeDetailsDocument details) =>
            new()
            {
                QuoteType = details.QuoteType,
                QuoteGroup = details.QuoteGroup,
                QuoteNumber = details.QuoteNumber,
                Doer = details.Doer,
                Checker = details.Checker,
                SchemeName = details.SchemeName,
                EffectiveDateOfData = details.EffectiveDateOfData,
                CalculationDate = details.CalculationDate,
                CommencementDate = details.CommencementDate,
                Intermediary = details.Intermediary,
                Broker = details.Broker,
                ClientManager = details.ClientManager,
                Branch = details.Branch,
                IsAlexanderForbesScheme = details.IsAlexanderForbesScheme
            };

    private static StateDocument.CommissionDocument ToCommissionDocument(
        CommissionSettings commission) =>
            new()
            {
                ScaleCountry = commission.ScaleCountry,
                PercentageApplied = commission.PercentageApplied,
                InitialCommission = commission.InitialCommission,
                CollectionCommission = commission.CollectionCommission,
                CollectionFeePercentageOfApi = commission.CollectionFeePercentageOfApi,
                IncludeVat = commission.IncludeVat,
                NamibianStampDuty = commission.NamibianStampDuty
            };

    private static CommissionSettings ToCommissionSettings(
        StateDocument.CommissionDocument commission) =>
            new()
            {
                ScaleCountry = commission.ScaleCountry,
                PercentageApplied = commission.PercentageApplied,
                InitialCommission = commission.InitialCommission,
                CollectionCommission = commission.CollectionCommission,
                CollectionFeePercentageOfApi = commission.CollectionFeePercentageOfApi,
                IncludeVat = commission.IncludeVat,
                NamibianStampDuty = commission.NamibianStampDuty
            };

    private static StateDocument.FeeDocument ToFeeDocument(FeeSettings fees) =>
        new()
        {
            PremiumFrequency = fees.PremiumFrequency,
            Structure = fees.Structure,
            GlaAnnualRandFee = fees.GlaAnnualRandFee,
            GlaAdminFeePercentageOfApi = fees.GlaAdminFeePercentageOfApi
        };

    private static FeeSettings ToFeeSettings(StateDocument.FeeDocument fees) =>
        new()
        {
            PremiumFrequency = fees.PremiumFrequency,
            Structure = fees.Structure,
            GlaAnnualRandFee = fees.GlaAnnualRandFee,
            GlaAdminFeePercentageOfApi = fees.GlaAdminFeePercentageOfApi
        };

    private static StateDocument.RatingDocument ToRatingDocument(RatingSelections rating) =>
        new()
        {
            PrimaryIndustry = rating.PrimaryIndustry,
            SecondaryIndustry = rating.SecondaryIndustry,
            RatingRegion = rating.RatingRegion,
            SalaryDefinition = rating.SalaryDefinition,
            PearTgpPercentage = rating.PearTgpPercentage
        };

    private static RatingSelections ToRatingSelections(StateDocument.RatingDocument rating) =>
        new()
        {
            PrimaryIndustry = rating.PrimaryIndustry,
            SecondaryIndustry = rating.SecondaryIndustry,
            RatingRegion = rating.RatingRegion,
            SalaryDefinition = rating.SalaryDefinition,
            PearTgpPercentage = rating.PearTgpPercentage
        };

    private static void ValidateStateShape(StateDocument.AppStateDocument document)
    {
        if (document.Summary is null
            || document.Categories is null
            || document.Quotes is null
            || document.Quotes.Count is < 1 or > TenderState.MaxQuotes
            || document.ActiveIndex < 0
            || document.ActiveIndex >= document.Quotes.Count)
        {
            throw new InvalidDataException("state_persistence: saved application state is malformed.");
        }
    }
}
