#nullable enable

using System.Text.Json;
using TenderTool.Domain.Quotes;

namespace TenderTool.Tests.Persistence;

internal static class BenefitStateProjection
{
    public static IReadOnlyDictionary<string, string> Project(Quote quote)
    {
        var writer = new SemanticProjectionWriter();
        writer.Add("Quote.PremiumRefund", quote.PremiumRefund, quote.PremiumRefund.GetType());
        var portfolio = quote.Benefits;
        var codes = portfolio.ProductCodes.Order(StringComparer.Ordinal).ToArray();
        writer.Add("Quote.Benefits.ProductCodes", codes, codes.GetType());
        foreach (var code in codes)
        {
            var prefix = $"Quote.Benefits[{JsonSerializer.Serialize(code)}]";
            foreach (var id in portfolio.GetBenefitCellCategoryIds(code).OrderBy(id => id.Value))
                AddBenefit(writer, $"{prefix}.Cells[{id.Value}]", portfolio.GetBenefitCell(code, id)!);
            foreach (var id in portfolio.GetBenefitDetailCategoryIds(code).OrderBy(id => id.Value))
                AddBenefit(writer, $"{prefix}.Details[{id.Value}]", portfolio.GetBenefitDetail(code, id)!);
        }
        return writer.Values;
    }

    private static void AddBenefit(SemanticProjectionWriter writer, string path, IBenefitValue value)
    {
        writer.AddLiteral(path + ".$type", value.GetType().FullName!);
        writer.Add(path, value, value.GetType());
    }
}
