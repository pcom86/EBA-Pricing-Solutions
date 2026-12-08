#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Infrastructure.Products;

public static class LocalProductRegistration
{
    public static IServiceCollection AddLocalProducts(
        this IServiceCollection services, LocalProductReferences references)
    {
        services.AddSingleton<ICategoryReferenceData>(references);
        services.AddSingleton<IFieldDefaults>(references);
        services.AddSingleton<CategoryMasterData>();
        services.AddSingleton<FieldDefaults>();
        services.AddSingleton<Product, Gla>();
        services.AddSingleton<Product, Lsdb>();
        services.AddSingleton<Product, Ci>();
        services.AddSingleton<Product, SpouseGla>();
        services.AddSingleton<Product, SpouseLsdb>();
        services.AddSingleton<Product, Fc>();
        services.AddSingleton<Product, Gip>();
        services.AddSingleton<Product, Tip>();
        services.AddSingleton<Product, TerminalIllness>();
        services.AddSingleton<Product, AccidentalDeath>();
        services.AddSingleton<Product, AccidentalDisability>();
        services.AddSingleton<Product, Dismemberment>();
        services.AddSingleton<Product, ScIncome>();
        services.AddSingleton<Product, Education>();
        services.AddSingleton<Product, ExtendedFamily>();
        services.AddSingleton<ProductRegistry>();
        return services;
    }
}
