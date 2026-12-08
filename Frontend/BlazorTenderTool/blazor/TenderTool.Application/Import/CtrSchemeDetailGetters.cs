#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;

namespace TenderTool.Application.Import;

public static class CtrSchemeDetailGetters
{
    private static readonly DateOnly ExcelEpoch = new(1899, 12, 30);

    private static readonly IReadOnlyDictionary<string, Func<Scheme, CtrCellValue?>> FieldGetters =
        new ReadOnlyDictionary<string, Func<Scheme, CtrCellValue?>>(new Dictionary<string, Func<Scheme, CtrCellValue?>> // standards-allow: HARDCODED_LIST -- fixed Scheme Details row headers select their corresponding typed Scheme values
        {
            ["Quote Type"] = scheme => Text(scheme.Details.QuoteType),
            ["Quote Group"] = scheme => Text(scheme.Details.QuoteGroup),
            ["Quote Number"] = scheme => CtrCellValue.Integer(
                scheme.Details.QuoteNumber == 0 ? 1 : scheme.Details.QuoteNumber),
            ["Doer"] = scheme => Text(scheme.Details.Doer),
            ["Checker"] = scheme => Text(scheme.Details.Checker),
            ["Scheme Name"] = scheme => Text(scheme.Details.SchemeName),
            ["Effective date of Data"] = scheme => Date(
                scheme.Details.EffectiveDateOfData ?? scheme.Details.CommencementDate),
            ["Commencement Date"] = scheme => Date(scheme.Details.CommencementDate),
            ["Calculation Date"] = scheme => Date(scheme.Details.CalculationDate),
            ["Intermediary"] = scheme => Text(scheme.Details.Intermediary),
            ["Broker Name"] = scheme => Text(scheme.Details.Broker),
            ["Client Manager"] = scheme => Text(scheme.Details.ClientManager),
            ["Branch"] = scheme => Text(scheme.Details.Branch),
            ["Alexander Forbes Scheme"] = scheme => Text(
                YesNo(scheme.Details.IsAlexanderForbesScheme)),
            ["Country Scale"] = scheme => Text(scheme.Commission.ScaleCountry),
            ["Region"] = scheme => Text(scheme.Rating.RatingRegion),
            ["% Comm Applied"] = scheme => Number(scheme.Commission.PercentageApplied),
            ["Initial Commission"] = scheme => Text(YesNo(scheme.Commission.InitialCommission)),
            ["Collection Commission"] = scheme => Text(
                YesNo(scheme.Commission.CollectionCommission)),
            ["Collection Fee % of API"] = scheme => Number(scheme.Commission.CollectionFeePercentageOfApi),
            ["Include VAT on Commission"] = scheme => Text(YesNo(scheme.Commission.IncludeVat)),
            ["Namibian Stamp Duty"] = scheme => Text(YesNo(scheme.Commission.NamibianStampDuty)),
            ["Premium Frequency"] = scheme => Text(scheme.Fees.PremiumFrequency),
            ["Fee Structure"] = scheme => Text(scheme.Fees.Structure),
            ["Annual Rand fee per scheme - GLA"] = scheme => Number(scheme.Fees.GlaAnnualRandFee),
            ["Admin fee % of API - GLA"] = scheme => Number(scheme.Fees.GlaAdminFeePercentageOfApi),
            ["Salary Definition"] = scheme => Text(scheme.Rating.SalaryDefinition),
            ["Primary"] = scheme => Text(scheme.Rating.PrimaryIndustry),
            ["Secondary"] = scheme => Text(scheme.Rating.SecondaryIndustry)
        });

    public static string YesNo(bool flag) => flag ? "Yes" : "No";

    public static CtrCellValue? SchemeDetailValue(
        int column,
        string header,
        Quote quote)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(quote);
        if (FieldGetters.TryGetValue(header, out var getter))
        {
            return getter(quote.Scheme);
        }

        if (CtrSchemeDetailsTables.CodeHeaders.TryGetValue(header, out var code))
        {
            return quote.SchemeCodes.TryGetValue(code, out var schemeCode)
                && !string.IsNullOrEmpty(schemeCode)
                    ? CtrCellValue.Text(schemeCode)
                    : null;
        }

        if (column is >= 66 and <= 80
            && CtrSchemeDetailsTables.PresenceHeaders.TryGetValue(header, out var productCode))
        {
            return CtrCellValue.Text(YesNo(quote.Selection?.IsOn(productCode) == true));
        }

        return null;
    }

    private static CtrCellValue Text(string value) => CtrCellValue.Text(value);

    private static CtrCellValue? Number(decimal? value) =>
        value is { } number ? CtrCellValue.Number((double)number) : null;

    private static CtrCellValue? Date(DateOnly? value) =>
        value is { } date
            ? CtrCellValue.Number((double)(date.DayNumber - ExcelEpoch.DayNumber))
            : null;
}
