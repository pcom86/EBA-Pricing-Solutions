#nullable enable

using System.Globalization;
using System.Numerics;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Benefits;

public sealed class ExtendedFamilyDetailEditor(
    AppState state, CategoryMasterData masterData, LocalAutosaveSession autosave)
{
    public const string ProductCode = "Extended Family Cover";
    public IReadOnlyList<string> Choices => masterData.Options("YES_NO");

    public IReadOnlyList<Category> AllocatedCategories() => state.Categories.Items
        .Where(category => state.ActiveQuote.IsAllocated(ProductCode, category.Id)).ToArray();

    public (Quote Quote, ExtFcBenefit Draft) Load(CategoryId categoryId)
    {
        var quote = state.ActiveQuote;
        EnsureAllocated(categoryId, quote);
        return (quote, (ExtFcBenefit)Detail(quote, categoryId).Copy());
    }

    public bool IsActiveQuote(Quote quote) => ReferenceEquals(quote, state.ActiveQuote);

    public static bool IsEnabled(string value) =>
        Coerce.AsBool(value);

    public IReadOnlyList<Issue> Validate(CategoryId categoryId, Quote quote, ExtFcBenefit draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureAllocated(categoryId, quote);
        return AgeBandIntegration.ValidateExtFcBands(ProductCode, draft, categoryId.Value);
    }

    public async Task<IReadOnlyList<Issue>> SaveAsync(
        CategoryId categoryId, Quote quote, ExtFcBenefit draft, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureAllocated(categoryId, quote);
        var current = Detail(quote, categoryId);
        var candidate = (ExtFcBenefit)draft.Copy();
        candidate.ProportionMales = current.ProportionMales;
        candidate.AverageAnnualSalary = current.AverageAnnualSalary;
        var issues = Validate(categoryId, quote, candidate);
        quote.Benefits.SetBenefitDetail(ProductCode, categoryId, candidate);
        await autosave.SaveAsync(token);
        return issues;
    }

    public static int? ParseAge(string? text)
    {
        if (Coerce.AsNum(text, asInt: false) is not double finite || !double.IsFinite(finite))
            return null;
        var value = Coerce.AsNum(text, asInt: true);
        return value is BigInteger number && number >= int.MinValue && number <= int.MaxValue
            ? (int)number : null;
    }

    public static decimal? ParseCover(string? text)
    {
        var value = Coerce.AsNum(text, asInt: false);
        return value is double number && double.IsFinite(number)
            && decimal.TryParse(number.ToString("R", CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : null;
    }

    private void EnsureAllocated(CategoryId categoryId, Quote quote)
    {
        if (!ReferenceEquals(quote, state.ActiveQuote)
            || state.Categories.Get(categoryId) is null || !quote.IsAllocated(ProductCode, categoryId))
            throw new InvalidOperationException("The selected category is not allocated in the active quote.");
    }

    private static ExtFcBenefit Detail(Quote quote, CategoryId categoryId) =>
        quote.Benefits.GetBenefitDetail(ProductCode, categoryId) switch
        {
            null => new ExtFcBenefit(),
            ExtFcBenefit detail => detail,
            _ => throw new InvalidOperationException("The selected benefit detail has an unexpected type.")
        };
}
