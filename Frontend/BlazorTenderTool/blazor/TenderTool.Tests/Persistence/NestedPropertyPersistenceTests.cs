#nullable enable

using System.Reflection;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Claims;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class NestedPropertyPersistenceTests
{
    [Fact]
    public void EveryNestedScalarHasAnObservableDocumentRoundTrip()
    {
        var persistence = new StatePersistence();
        foreach (var (select, nested) in Cases())
        {
            var sample = CreateState();
            var target = select(sample.ActiveQuote);
            foreach (var property in target.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.CanRead && property.SetMethod?.IsPublic == true))
            {
                if (nested.Contains(property.Name)) continue;
                var state = CreateState();
                var original = select(state.ActiveQuote);
                property.SetValue(original, ValueFor(property));
                var expected = property.GetValue(original);

                var restored = persistence.LoadStateFromDocument(persistence.SaveStateToDocument(state));
                var actual = property.GetValue(select(restored.ActiveQuote));

                Assert.True(Equals(expected, actual),
                    $"{target.GetType().Name}.{property.Name}: expected '{expected}', got '{actual}'.");

                var duplicate = state.DuplicateActiveQuote();
                var duplicateValue = property.GetValue(select(duplicate));
                Assert.True(Equals(expected, duplicateValue),
                    $"Copy omitted {target.GetType().Name}.{property.Name}.");
                state.SetActive(0);
                var port = state.AddQuotePorted(state.ActiveQuote, null);
                var portValue = property.GetValue(select(port));
                Assert.True(Equals(expected, portValue),
                    $"Port omitted {target.GetType().Name}.{property.Name}.");
            }
        }
    }

    private static (Func<Quote, object> Select, string[] Nested)[] Cases() =>
    [
        (quote => quote.Scheme.Details, []),
        (quote => quote.Scheme.Commission, []),
        (quote => quote.Scheme.Fees, []),
        (quote => quote.Scheme.Rating, []),
        (quote => quote.PremiumRefund, [nameof(PremiumRefund.Applies)]),
        (quote => quote.ClaimsHistories[0], [nameof(ClaimsProductHistory.Periods)]),
        (quote => quote.ClaimsHistories[0].Periods[0], []),
        (quote => Income(quote), [nameof(GipTipBenefit.Initial), nameof(GipTipBenefit.Extended), nameof(GipTipBenefit.Hcc)]),
        (quote => Income(quote).Initial, [nameof(PeriodDef.Layers)]),
        (quote => Income(quote).Extended, [nameof(PeriodDef.Layers)]),
        (quote => Income(quote).Initial.Layers[0], []),
        (quote => Income(quote).Extended.Layers[0], []),
        (quote => Income(quote).Hcc, []),
        (quote => Family(quote), [nameof(ExtFcBenefit.ParentBands), nameof(ExtFcBenefit.FamilyBands)]),
        (quote => Family(quote).ParentBands[0], []),
        (quote => Family(quote).FamilyBands[0], []),
        (quote => Orb(quote), [nameof(OrbProductDetail.AgeBands), nameof(OrbProductDetail.FlexCategories)]),
        (quote => Orb(quote).AgeBands[0], []),
        (quote => Orb(quote).FlexCategories[0], [])
    ];

    private static AppState CreateState()
    {
        var state = new AppState();
        state.ActiveQuote.SetScheme(new Scheme());
        state.ActiveQuote.ClaimsHistories.Add(new ClaimsProductHistory { Periods = [new ClaimsPeriod()] });
        var id = state.AddCategory("Synthetic")!.Id;
        state.ActiveQuote.Benefits.SetBenefitDetail("GIP", id, new GipTipBenefit());
        state.ActiveQuote.Benefits.SetBenefitDetail("Extended Family Cover", id, new ExtFcBenefit());
        state.ActiveQuote.Benefits.SetBenefitDetail("GLA", id, new OrbProductDetail
        {
            AgeBands = [new OrbAgeBand()]
        });
        return state;
    }

    private static GipTipBenefit Income(Quote quote) =>
        (GipTipBenefit)quote.Benefits.GetBenefitDetail("GIP", new CategoryId(CategoryId.FirstCode))!;

    private static ExtFcBenefit Family(Quote quote) =>
        (ExtFcBenefit)quote.Benefits.GetBenefitDetail("Extended Family Cover", new CategoryId(CategoryId.FirstCode))!;

    private static OrbProductDetail Orb(Quote quote) =>
        (OrbProductDetail)quote.Benefits.GetBenefitDetail("GLA", new CategoryId(CategoryId.FirstCode))!;

    private static object ValueFor(PropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type == typeof(string)) return $"Synthetic-{property.Name}";
        if (type == typeof(bool)) return true;
        if (type == typeof(int)) return 12;
        if (type == typeof(decimal)) return 1.125m;
        if (type == typeof(DateOnly)) return new DateOnly(2025, 6, 12);
        throw new InvalidOperationException(
            $"Decide how to test persistence of {property.DeclaringType!.Name}.{property.Name} ({type.Name}).");
    }
}
