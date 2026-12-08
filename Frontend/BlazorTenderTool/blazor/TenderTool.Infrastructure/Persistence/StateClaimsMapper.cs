#nullable enable

using TenderTool.Domain.Claims;

namespace TenderTool.Infrastructure.Persistence;

internal static class StateClaimsMapper
{
    public static ClaimsHistoryDocument ToDocument(ClaimsProductHistory history) =>
        new()
        {
            ProductCode = history.ProductCode,
            CurrentInsurer = history.CurrentInsurer,
            PreviousInsurer = history.PreviousInsurer,
            InsurerChanged = history.InsurerChanged,
            ExperienceProducedOn = history.ExperienceProducedOn,
            Periods = history.Periods.Select(ToDocument).ToList()
        };

    public static ClaimsProductHistory ToHistory(ClaimsHistoryDocument document) =>
        new()
        {
            ProductCode = document.ProductCode,
            CurrentInsurer = document.CurrentInsurer,
            PreviousInsurer = document.PreviousInsurer,
            InsurerChanged = document.InsurerChanged,
            ExperienceProducedOn = document.ExperienceProducedOn,
            Periods = document.Periods.Select(ToPeriod).ToList()
        };

    private static ClaimsPeriodDocument ToDocument(ClaimsPeriod period) =>
        new()
        {
            Insurer = period.Insurer, Start = period.Start, End = period.End,
            Incurred = period.Incurred, Paid = period.Paid, Premium = period.Premium,
            Exposure = period.Exposure, ClaimCount = period.ClaimCount, Source = period.Source
        };

    private static ClaimsPeriod ToPeriod(ClaimsPeriodDocument document) =>
        new()
        {
            Insurer = document.Insurer, Start = document.Start, End = document.End,
            Incurred = document.Incurred, Paid = document.Paid, Premium = document.Premium,
            Exposure = document.Exposure, ClaimCount = document.ClaimCount, Source = document.Source
        };
}
