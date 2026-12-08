#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Application.Benefits;

public sealed class BenefitFieldEditorFactory
{
    private readonly AppState _state;
    private readonly ProductRegistry _products;

    public BenefitFieldEditorFactory(AppState state, ProductRegistry products)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(products);
        _state = state;
        _products = products;
    }

    public BenefitFieldEditor CreateEducation() =>
        CreateForRegisteredProduct("Education");

    public BenefitFieldEditor CreateLsdb() =>
        CreateForRegisteredProduct("LSDB");

    public BenefitFieldEditor CreateCi() =>
        CreateForRegisteredProduct("CI");

    public BenefitFieldEditor CreateSpouseGla() =>
        CreateForRegisteredProduct("Spouse - GLA");

    public BenefitFieldEditor CreateScIncome() =>
        CreateForRegisteredProduct("Spouses & Children's Income Cover");

    public BenefitFieldEditor CreateGip() =>
        CreateForRegisteredProduct("GIP");

    public BenefitFieldEditor CreateTip() =>
        CreateForRegisteredProduct("TIP");

    public BenefitFieldEditor CreateGla() =>
        CreateForRegisteredProduct("GLA");

    public BenefitFieldEditor CreateFc() =>
        CreateForRegisteredProduct("FC");

    private BenefitFieldEditor CreateForRegisteredProduct(string productCode)
    {
        var product = _products.Get(productCode)
            ?? throw new InvalidOperationException(
                $"Product '{productCode}' is not registered.");
        return new BenefitFieldEditor(_state, _products, product);
    }
}
